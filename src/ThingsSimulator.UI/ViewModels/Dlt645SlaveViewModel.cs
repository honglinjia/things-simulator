using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>DL/T645-2007 从站标签页：电表地址、服务参数、点位模拟。</summary>
public sealed class Dlt645SlaveViewModel : SlaveViewModelBase
{
    private string _localAddress = "0.0.0.0";
    private int _port = 6450;
    private string _meterAddress = "000000000001";
    private string _broadcastAddress = "999999999999";
    private int _preambleCount = 4;
    private bool _simEnabled = true;
    private int _tickMs = 1000;
    private int _responseDelayMs = 0;
    private string _transport = "TCP";
    private string _serialPort = "COM1";
    private int _baudRate = 2400;
    private string _parity = "Even";
    private int _dataBits = 8;
    private int _stopBits = 1;

    public Dlt645SlaveViewModel(IProtocolSession session)
        : base(session, "DL/T645-2007 从站", "多功能电表模拟 · 规约应答 · 异常状态字")
    {
        var cfg = (Dlt645Config)session.Config;
        _localAddress = cfg.LocalAddress;
        _port = cfg.Port;
        _meterAddress = cfg.MeterAddress;
        _broadcastAddress = cfg.BroadcastAddress;
        _preambleCount = cfg.PreambleCount;
        _simEnabled = cfg.SimEnabled;
        _tickMs = cfg.TickMs;
        _responseDelayMs = cfg.ResponseDelayMs;
        _transport = cfg.Transport == TransportMode.Tcp ? "TCP" : "串口";
        _serialPort = cfg.SerialPort;
        _baudRate = cfg.BaudRate;
        _parity = cfg.Parity;
        _dataBits = cfg.DataBits;
        _stopBits = cfg.StopBits;
        NewIoA = 2010500;   // C 相有功功率：默认新增点位也用 8 位数据标识
        NewName = "C相有功功率";
    }

    public string LocalAddress { get => _localAddress; set => SetProperty(ref _localAddress, value); }
    public int Port { get => _port; set => SetProperty(ref _port, value); }
    public string MeterAddress { get => _meterAddress; set => SetProperty(ref _meterAddress, value); }
    public string BroadcastAddress { get => _broadcastAddress; set => SetProperty(ref _broadcastAddress, value); }
    public int PreambleCount { get => _preambleCount; set => SetProperty(ref _preambleCount, value); }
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
        var cfg = (Dlt645Config)Session.Config;
        cfg.LocalAddress = LocalAddress;
        cfg.Port = Port;
        cfg.MeterAddress = MeterAddress;
        cfg.BroadcastAddress = BroadcastAddress;
        cfg.PreambleCount = PreambleCount;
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
