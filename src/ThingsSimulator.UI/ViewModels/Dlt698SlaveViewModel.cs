using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.Dlt;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>DL/T 698.45 采集终端对象从站页面。</summary>
public sealed class Dlt698SlaveViewModel : SlaveViewModelBase
{
    private string _transport = "TCP";
    private string _localAddress = "0.0.0.0";
    private int _port = 6980;
    private string _serialPort = "COM1";
    private int _baudRate = 9600;
    private int _dataBits = 8;
    private int _stopBits = 1;
    private string _parity = "None";
    private string _clientAddress = "01";
    private string _logicAddress = "02";
    private bool _simEnabled = true;
    private int _tickMs = 1000;
    private int _responseDelayMs = 0;

    public Dlt698SlaveViewModel(IProtocolSession session)
        : base(session, "DL/T 698.45 从站", "DL/T 698.45 · 采集终端对象模拟")
    {
        var cfg = (Dlt698Config)session.Config;
        _transport = cfg.Transport == TransportMode.Tcp ? "TCP" : "串口";
        _localAddress = cfg.LocalAddress; _port = cfg.Port;
        _serialPort = cfg.SerialPort; _baudRate = cfg.BaudRate; _dataBits = cfg.DataBits;
        _stopBits = cfg.StopBits; _parity = cfg.Parity;
        _clientAddress = cfg.ClientAddress; _logicAddress = cfg.LogicAddress;
        _simEnabled = cfg.SimEnabled; _tickMs = cfg.TickMs; _responseDelayMs = cfg.ResponseDelayMs;
    }

    public string Transport { get => _transport; set => SetProperty(ref _transport, value); }
    public IReadOnlyList<string> Transports { get; } = new[] { "TCP", "串口" };
    public string LocalAddress { get => _localAddress; set => SetProperty(ref _localAddress, value); }
    public int Port { get => _port; set => SetProperty(ref _port, value); }
    public string SerialPort { get => _serialPort; set => SetProperty(ref _serialPort, value); }
    public int BaudRate { get => _baudRate; set => SetProperty(ref _baudRate, value); }
    public int DataBits { get => _dataBits; set => SetProperty(ref _dataBits, value); }
    public int StopBits { get => _stopBits; set => SetProperty(ref _stopBits, value); }
    public string Parity { get => _parity; set => SetProperty(ref _parity, value); }
    public IReadOnlyList<string> Parities { get; } = new[] { "None", "Even", "Odd" };
    public string ClientAddress { get => _clientAddress; set => SetProperty(ref _clientAddress, value); }
    public string LogicAddress { get => _logicAddress; set => SetProperty(ref _logicAddress, value); }
    public bool SimEnabled { get => _simEnabled; set => SetProperty(ref _simEnabled, value); }
    public int TickMs { get => _tickMs; set => SetProperty(ref _tickMs, value); }
    public int ResponseDelayMs { get => _responseDelayMs; set => SetProperty(ref _responseDelayMs, value); }

    protected override void ApplyConfig()
    {
        base.ApplyConfig();
        var cfg = (Dlt698Config)Session.Config;
        cfg.Transport = Transport == "TCP" ? TransportMode.Tcp : TransportMode.Serial;
        cfg.LocalAddress = LocalAddress; cfg.Port = Port;
        cfg.SerialPort = SerialPort; cfg.BaudRate = BaudRate; cfg.DataBits = DataBits;
        cfg.StopBits = StopBits; cfg.Parity = Parity;
        cfg.ClientAddress = ClientAddress; cfg.LogicAddress = LogicAddress;
        cfg.SimEnabled = SimEnabled; cfg.TickMs = TickMs; cfg.ResponseDelayMs = ResponseDelayMs;
    }
}
