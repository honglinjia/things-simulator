using System.Net.Sockets;
using NModbus;
using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Protocols.Modbus;

/// <summary>
/// Modbus TCP 主站：NModbus IP 传输（MBAP）+ TcpClient，支持断线自动重连。
/// 报文通过 <see cref="FrameLoggingStream"/> 旁路到报文监视面板。
/// </summary>
public sealed class ModbusTcpMasterSession : ModbusMasterSessionBase
{
    private TcpClient? _client;
    private FrameLoggingStream? _stream;
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private CancellationTokenSource? _reconnectCts;
    private Task? _reconnectTask;

    public ModbusTcpMasterSession(SessionConfig config) : base(config) { }

    protected override async Task OpenTransportAsync()
    {
        if (await ConnectOnceAsync())
        {
            ApplyMasterOptions();
            SetState(LinkState.Online);
            Notify($"Modbus TCP 主站已连接 {Cfg.Host}:{Cfg.Port}（NModbus MBAP）");
            return;
        }
    }

    private async Task<bool> ConnectOnceAsync()
    {
        await _connectLock.WaitAsync();
        try
        {
            CloseClient();
            _client = new TcpClient { NoDelay = true };
            int connectTimeout = Math.Clamp(Cfg.ConnectTimeoutMs, 100, 60000);
            using var timeoutCts = new CancellationTokenSource(connectTimeout);
            try
            {
                await _client.ConnectAsync(Cfg.Host, Cfg.Port, timeoutCts.Token);
            }
            catch (OperationCanceledException)
            {
                Notify($"Modbus TCP 连接超时（{connectTimeout} ms）");
                CloseClient();
                return false;
            }
            var network = _client.GetStream();
            _stream = new FrameLoggingStream(network, tcp: true, Log, "MBAP 请求", "MBAP 应答", () => Drain(network));
            Master = NModbusHost.Factory.CreateIpMaster(_stream);
            return true;
        }
        catch (Exception ex)
        {
            Notify($"Modbus TCP 连接失败：{ex.Message}");
            CloseClient();
            return false;
        }
        finally { _connectLock.Release(); }
    }

    private void BeginReconnect()
    {
        if (!Cfg.AutoReconnect || !Running)
        {
            SetState(LinkState.Fault);
            return;
        }
        if (_reconnectTask is { IsCompleted: false }) return;
        _reconnectCts?.Cancel();
        _reconnectCts?.Dispose();
        _reconnectCts = new CancellationTokenSource();
        _reconnectTask = ReconnectLoopAsync(_reconnectCts.Token);
        SetState(LinkState.Starting);
    }

    private async Task ReconnectLoopAsync(CancellationToken token)
    {
        var delay = Math.Clamp(Cfg.ReconnectDelayMs, 200, 30000);
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(delay));
        while (!token.IsCancellationRequested && Running)
        {
            try { await timer.WaitForNextTickAsync(token); } catch (OperationCanceledException) { break; }
            if (!Running || Master is not null) break;
            if (!await ConnectOnceAsync()) continue;
            ApplyMasterOptions();
            SetState(LinkState.Online);
            Notify($"Modbus TCP 已重连 {Cfg.Host}:{Cfg.Port}");
            break;
        }
    }

    protected override void OnTransportError(Exception ex)
    {
        if (!Cfg.AutoReconnect || !Running)
        {
            SetState(LinkState.Fault);
            return;
        }
        Notify($"Modbus TCP 链路断开，准备重连：{ex.Message}");
        CloseClient();
        SetState(LinkState.Fault);
        BeginReconnect();
    }

    private static void Drain(NetworkStream stream)
    {
        var buffer = new byte[256];
        while (stream.DataAvailable)
            if (stream.Read(buffer, 0, buffer.Length) <= 0) break;
    }

    private void CloseClient()
    {
        try { Master?.Dispose(); } catch { /* ignore */ }
        Master = null;
        try { _stream?.Dispose(); } catch { /* ignore */ }
        _stream = null;
        try { _client?.Dispose(); } catch { /* ignore */ }
        _client = null;
    }

    protected override void CloseTransport()
    {
        try { _reconnectCts?.Cancel(); } catch { /* ignore */ }
        _reconnectCts?.Dispose();
        _reconnectCts = null;
        _reconnectTask = null;
        CloseClient();
    }
}
