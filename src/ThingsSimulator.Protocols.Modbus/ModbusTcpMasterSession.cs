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

    public ModbusTcpMasterSession(SessionConfig config) : base(config) { }

    protected override async Task OpenTransportAsync()
    {
        if (await ConnectOnceAsync())
        {
            SetState(LinkState.Online);
            Notify($"Modbus TCP 主站已连接 {Cfg.Host}:{Cfg.Port}（NModbus MBAP）");
            return;
        }

        if (!Cfg.AutoReconnect)
        {
            SetState(LinkState.Fault);
            return;
        }

        SetState(LinkState.Starting);
        _reconnectCts = new CancellationTokenSource();
        _ = ReconnectLoopAsync(_reconnectCts.Token);
    }

    private async Task<bool> ConnectOnceAsync()
    {
        await _connectLock.WaitAsync();
        try
        {
            CloseClient();
            _client = new TcpClient { NoDelay = true };
            await _client.ConnectAsync(Cfg.Host, Cfg.Port);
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

    private async Task ReconnectLoopAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(3000));
        while (!token.IsCancellationRequested && Running && Master is null)
        {
            try { await timer.WaitForNextTickAsync(token); } catch (OperationCanceledException) { break; }
            if (Master is not null) break;
            if (!await ConnectOnceAsync()) continue;
            ApplyOptions();
            SetState(LinkState.Online);
            Notify($"Modbus TCP 已重连 {Cfg.Host}:{Cfg.Port}");
            break;
        }
    }

    private void ApplyOptions()
    {
        if (Master is null) return;
        Master.Transport.Retries = 1;
        Master.Transport.ReadTimeout = 3000;
        Master.Transport.WriteTimeout = 3000;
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
        _reconnectCts = null;
        CloseClient();
    }
}
