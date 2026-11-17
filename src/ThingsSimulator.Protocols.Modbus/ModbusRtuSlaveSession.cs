using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Protocols.Modbus;

/// <summary>
/// Modbus RTU 从站：TCP 虚拟串口或物理串口收发 RTU 帧（地址+PDU+CRC16），
/// 由静默判帧切出请求后交给 NModbus 从站引擎应答。
/// </summary>
public sealed class ModbusRtuSlaveSession : ModbusSlaveSessionBase
{
    private RtuLink? _link;
    private CancellationTokenSource? _cts;
    private Task? _runTask;
    private Task? _simTask;
    private bool _running;

    public ModbusRtuSlaveSession(SessionConfig config) : base(config) { }

    public override async Task StartAsync()
    {
        StopCore();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _link = new RtuLink();
        try
        {
            if (Cfg.Transport == TransportMode.Tcp)
            {
                _link.OpenServer(Cfg);
                Notify($"Modbus RTU 从站(TCP 虚拟串口)已监听 {Cfg.LocalAddress}:{Cfg.Port}，站号 {Cfg.SlaveId}");
                _running = true;
                SetState(LinkState.Online);
                _runTask = ServerLoopAsync(token);
            }
            else
            {
                _link.OpenSerial(Cfg);
                Notify($"Modbus RTU 从站已打开串口 {Cfg.SerialPort} @ {Cfg.BaudRate}，站号 {Cfg.SlaveId}");
                _running = true;
                SetState(LinkState.Online);
                _runTask = ClientLoopAsync(_link.Stream, token);
            }
            _simTask = SimLoopAsync(token);
        }
        catch (Exception ex)
        {
            _running = false;
            SetState(LinkState.Fault);
            Notify($"Modbus RTU 从站启动失败：{ex.Message}");
        }
        await Task.CompletedTask;
    }

    private async Task ServerLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested && _running)
        {
            var client = await _link!.AcceptAsync(token);
            if (client is null) break;
            Notify("RTU 从站：主站已连接");
            await ClientLoopAsync(_link.Stream, token);
            Notify("RTU 从站：主站已断开，等待重连");
        }
    }

    private async Task ClientLoopAsync(Stream stream, CancellationToken token)
    {
        while (!token.IsCancellationRequested && _running)
        {
            var frame = await RtuLink.ReadFrameAsync(stream, token);
            if (frame is null) break;

            Log(FrameDirection.Rx, $"RTU 请求 站号={frame[0]}", frame);
            if (!ModbusFraming.TryParseRtu(frame, out var unitId, out var pdu))
            {
                Notify("RTU 帧 CRC 校验失败，已丢弃");
                continue;
            }

            var responsePdu = ProcessRequest(unitId, pdu);
            if (responsePdu is null) continue;

            var response = ModbusFraming.WrapRtu(unitId, responsePdu);
            if (Cfg.ResponseDelayMs > 0) await Task.Delay(Cfg.ResponseDelayMs, token);
            await stream.WriteAsync(response, token);
            Log(FrameDirection.Tx,
                $"RTU 应答 {((responsePdu[0] & 0x80) != 0 ? "异常" : "正常")} FC=0x{responsePdu[0]:X2}", response);
        }
    }

    private void StopCore()
    {
        _running = false;
        try { _cts?.Cancel(); } catch { /* ignore */ }
        _cts?.Dispose();
        _cts = null;
        _link?.Dispose();
        _link = null;
        _runTask = null;
        _simTask = null;
        SetState(LinkState.Offline);
    }

    public override Task StopAsync()
    {
        StopCore();
        return Task.CompletedTask;
    }
}
