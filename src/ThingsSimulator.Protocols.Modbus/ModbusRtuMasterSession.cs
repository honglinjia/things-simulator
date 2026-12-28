using NModbus;
using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Protocols.Modbus;

/// <summary>
/// Modbus RTU 主站：NModbus RTU 传输（CRC16）承载在 TCP 虚拟串口或物理串口上。
/// 组帧/校验/重试由 NModbus 负责，报文通过 <see cref="FrameLoggingStream"/> 旁路显示。
/// </summary>
public sealed class ModbusRtuMasterSession : ModbusMasterSessionBase
{
    private RtuLink? _link;
    private FrameLoggingStream? _stream;
    private CancellationTokenSource? _reconnectCts;
    private Task? _reconnectTask;

    public ModbusRtuMasterSession(SessionConfig config) : base(config) { }

    protected override async Task OpenTransportAsync()
    {
        CloseTransport();
        _link = new RtuLink();
        try
        {
            if (Cfg.Transport == TransportMode.Tcp)
            {
                if (!await _link.ConnectAsync(Cfg))
                {
                    SetState(LinkState.Fault);
                    Notify($"Modbus RTU 主站连接失败 {Cfg.Host}:{Cfg.Port}");
                    CloseTransport();
                    return;
                }
                Notify($"Modbus RTU 主站(TCP 虚拟串口)已连接 {Cfg.Host}:{Cfg.Port}");
            }
            else
            {
                _link.OpenSerial(Cfg);
                Notify($"Modbus RTU 主站已打开串口 {Cfg.SerialPort} @ {Cfg.BaudRate}");
            }

            _stream = new FrameLoggingStream(_link.Stream, tcp: false, Log, "RTU 请求", "RTU 应答", _link.DiscardInput);
            Master = NModbusHost.Factory.CreateRtuMaster(_stream);
            ApplyMasterOptions();
            SetState(LinkState.Online);
        }
        catch (Exception ex)
        {
            SetState(LinkState.Fault);
            Notify($"Modbus RTU 主站启动失败：{ex.Message}");
            CloseTransport();
        }
    }

    protected override void OnTransportError(Exception ex)
    {
        if (!Cfg.AutoReconnect || !Running)
        {
            SetState(LinkState.Fault);
            return;
        }
        Notify($"Modbus RTU 链路断开，准备重连：{ex.Message}");
        CloseTransport();
        SetState(LinkState.Fault);
        if (_reconnectTask is { IsCompleted: false }) return;
        _reconnectCts?.Cancel();
        _reconnectCts?.Dispose();
        _reconnectCts = new CancellationTokenSource();
        _reconnectTask = ReconnectLoopAsync(_reconnectCts.Token);
    }

    private async Task ReconnectLoopAsync(CancellationToken token)
    {
        var delay = Math.Clamp(Cfg.ReconnectDelayMs, 200, 30000);
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(delay));
        while (!token.IsCancellationRequested && Running)
        {
            try { await timer.WaitForNextTickAsync(token); } catch (OperationCanceledException) { break; }
            if (!Running || Master is not null) break;
            await OpenTransportAsync();
            if (Master is null) continue;
            SetState(LinkState.Online);
            Notify("Modbus RTU 已重连");
            break;
        }
    }

    protected override void CloseTransport()
    {
        try { _stream?.Dispose(); } catch { /* ignore */ }
        _stream = null;
        _link?.Dispose();
        _link = null;
        if (!Running)
        {
            try { _reconnectCts?.Cancel(); } catch { /* ignore */ }
            _reconnectCts?.Dispose();
            _reconnectCts = null;
            _reconnectTask = null;
        }
    }
}
