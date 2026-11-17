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

    public ModbusRtuMasterSession(SessionConfig config) : base(config) { }

    protected override async Task OpenTransportAsync()
    {
        _link = new RtuLink();
        try
        {
            if (Cfg.Transport == TransportMode.Tcp)
            {
                if (!await _link.ConnectAsync(Cfg))
                {
                    SetState(LinkState.Fault);
                    Notify($"Modbus RTU 主站连接失败 {Cfg.Host}:{Cfg.Port}");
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
            SetState(LinkState.Online);
        }
        catch (Exception ex)
        {
            SetState(LinkState.Fault);
            Notify($"Modbus RTU 主站启动失败：{ex.Message}");
            CloseTransport();
        }
    }

    protected override void CloseTransport()
    {
        try { _stream?.Dispose(); } catch { /* ignore */ }
        _stream = null;
        _link?.Dispose();
        _link = null;
    }
}
