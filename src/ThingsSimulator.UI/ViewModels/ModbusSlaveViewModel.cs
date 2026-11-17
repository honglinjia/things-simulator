using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>Modbus 从站标签页（TCP/RTU 共用）：配置、点位模拟、删除点表。</summary>
public sealed class ModbusSlaveViewModel : SlaveViewModelBase
{
    private string _host = "0.0.0.0";
    private string _localAddress = "0.0.0.0";
    private int _port = 502;
    private int _slaveId = 1;
    private bool _simEnabled = true;
    private int _tickMs = 500;
    private int _responseDelayMs = 0;
    private string _transport = "TCP";
    private string _serialPort = "COM1";
    private int _baudRate = 9600;
    private string _parity = "None";
    private int _dataBits = 8;
    private int _stopBits = 1;

    public ModbusSlaveViewModel(IProtocolSession session)
        : base(session,
               session.Config.Protocol == ProtocolKind.ModbusRtu ? "Modbus RTU 从站" : "Modbus TCP 从站",
               session.Config.Protocol == ProtocolKind.ModbusRtu
                   ? "NModbus RTU · 从站引擎 · 寄存器/线圈模拟"
                   : "NModbus MBAP · 从站引擎 · 寄存器/线圈模拟")
    {
        var cfg = (ModbusConfig)session.Config;
        _host = cfg.Host;
        _localAddress = cfg.LocalAddress;
        _port = cfg.Port;
        _slaveId = cfg.SlaveId;
        _simEnabled = cfg.SimEnabled;
        _tickMs = cfg.TickMs;
        _responseDelayMs = cfg.ResponseDelayMs;
        _transport = cfg.Transport == TransportMode.Tcp ? "TCP" : "串口";
        _serialPort = cfg.SerialPort;
        _baudRate = cfg.BaudRate;
        _parity = cfg.Parity;
        _dataBits = cfg.DataBits;
        _stopBits = cfg.StopBits;
    }

    public string Host { get => _host; set => SetProperty(ref _host, value); }
    public string LocalAddress { get => _localAddress; set => SetProperty(ref _localAddress, value); }
    public int Port { get => _port; set => SetProperty(ref _port, value); }
    public int SlaveId { get => _slaveId; set => SetProperty(ref _slaveId, value); }
    public bool SimEnabled { get => _simEnabled; set => SetProperty(ref _simEnabled, value); }
    public int TickMs { get => _tickMs; set => SetProperty(ref _tickMs, value); }
    public int ResponseDelayMs { get => _responseDelayMs; set => SetProperty(ref _responseDelayMs, value); }
    public string Transport { get => _transport; set => SetProperty(ref _transport, value); }
    public IReadOnlyList<string> Transports { get; } = new[] { "TCP", "串口" };
    public string SerialPort { get => _serialPort; set => SetProperty(ref _serialPort, value); }
    public int BaudRate { get => _baudRate; set => SetProperty(ref _baudRate, value); }
    public string Parity { get => _parity; set => SetProperty(ref _parity, value); }
    public IReadOnlyList<string> Parities { get; } = new[] { "None", "Even", "Odd" };
    public int DataBits { get => _dataBits; set => SetProperty(ref _dataBits, value); }
    public int StopBits { get => _stopBits; set => SetProperty(ref _stopBits, value); }

    protected override void ApplyConfig()
    {
        base.ApplyConfig();
        var cfg = (ModbusConfig)Session.Config;
        cfg.Host = Host;
        cfg.LocalAddress = LocalAddress;
        cfg.Port = Port;
        cfg.SlaveId = SlaveId;
        cfg.SimEnabled = SimEnabled;
        cfg.TickMs = TickMs;
        cfg.ResponseDelayMs = ResponseDelayMs;
        cfg.Transport = Transport == "TCP" ? TransportMode.Tcp : TransportMode.Serial;
        cfg.SerialPort = SerialPort;
        cfg.BaudRate = BaudRate;
        cfg.Parity = Parity;
        cfg.DataBits = DataBits;
        cfg.StopBits = StopBits;
    }
}
