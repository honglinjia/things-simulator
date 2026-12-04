using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>IEC 60870-5-101 主站独立页面。</summary>
public sealed class Iec101MasterViewModel : MasterViewModelBase
{
    private string _serialPort;
    private int _baudRate;
    private int _dataBits;
    private int _stopBits;
    private string _parity;
    private int _linkAddress;
    private bool _balancedMode;
    private int _linkOwnAddress;
    private int _linkPeerAddress;
    private int _linkAddressLength;
    private bool _useSingleCharAck;
    private int _timeoutForAck;
    private int _class1QueueSize;
    private int _class2QueueSize;
    private bool _autoInterrogation;
    private int _interrogationPeriodSec;
    private string _linkMode;

    public Iec101MasterViewModel(IProtocolSession session) : base(session, "IEC 60870-5-101 主站", "IEC 60870-5-101 · 串口 / TCP 虚拟串口")
    {
        _linkMode = IecCfg.Transport == TransportMode.Tcp ? "TCP 虚拟串口" : "物理串口";
        _serialPort = IecCfg.SerialPort;
        _baudRate = IecCfg.BaudRate;
        _dataBits = IecCfg.DataBits;
        _stopBits = IecCfg.StopBits;
        _parity = IecCfg.Parity;
        _linkAddress = IecCfg.LinkAddress;
        _balancedMode = IecCfg.BalancedMode;
        _linkOwnAddress = IecCfg.LinkOwnAddress;
        _linkPeerAddress = IecCfg.LinkPeerAddress;
        _linkAddressLength = IecCfg.LinkAddressLength;
        _useSingleCharAck = IecCfg.UseSingleCharAck;
        _timeoutForAck = IecCfg.TimeoutForAck;
        _class1QueueSize = IecCfg.Class1QueueSize;
        _class2QueueSize = IecCfg.Class2QueueSize;
        _autoInterrogation = IecCfg.AutoInterrogation;
        _interrogationPeriodSec = IecCfg.InterrogationPeriodSec;
    }

    public string LinkMode { get => _linkMode; set => SetProperty(ref _linkMode, value); }
    public IEnumerable<string> LinkModes => new[] { "TCP 虚拟串口", "物理串口" };
    public string SerialPort { get => _serialPort; set => SetProperty(ref _serialPort, value); }
    public int BaudRate { get => _baudRate; set => SetProperty(ref _baudRate, value); }
    public int DataBits { get => _dataBits; set => SetProperty(ref _dataBits, value); }
    public int StopBits { get => _stopBits; set => SetProperty(ref _stopBits, value); }
    public string Parity { get => _parity; set => SetProperty(ref _parity, value); }
    public int LinkAddress { get => _linkAddress; set => SetProperty(ref _linkAddress, value); }
    public bool BalancedMode { get => _balancedMode; set => SetProperty(ref _balancedMode, value); }
    public int LinkOwnAddress { get => _linkOwnAddress; set => SetProperty(ref _linkOwnAddress, value); }
    public int LinkPeerAddress { get => _linkPeerAddress; set => SetProperty(ref _linkPeerAddress, value); }
    public int LinkAddressLength { get => _linkAddressLength; set => SetProperty(ref _linkAddressLength, value); }
    public bool UseSingleCharAck { get => _useSingleCharAck; set => SetProperty(ref _useSingleCharAck, value); }
    public int TimeoutForAck { get => _timeoutForAck; set => SetProperty(ref _timeoutForAck, value); }
    public int Class1QueueSize { get => _class1QueueSize; set => SetProperty(ref _class1QueueSize, value); }
    public int Class2QueueSize { get => _class2QueueSize; set => SetProperty(ref _class2QueueSize, value); }
    public bool AutoInterrogation { get => _autoInterrogation; set => SetProperty(ref _autoInterrogation, value); }
    public int InterrogationPeriodSec { get => _interrogationPeriodSec; set => SetProperty(ref _interrogationPeriodSec, value); }

    public IEnumerable<string> Parities => new[] { "None", "Even", "Odd", "Mark", "Space" };
    public IEnumerable<int> BaudRates => new[] { 1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200 };

    protected override void ApplyConfig()
    {
        base.ApplyConfig();
        IecCfg.Transport = LinkMode == "物理串口" ? TransportMode.Serial : TransportMode.Tcp;
        IecCfg.SerialPort = SerialPort;
        IecCfg.BaudRate = BaudRate;
        IecCfg.DataBits = DataBits;
        IecCfg.StopBits = StopBits;
        IecCfg.Parity = Parity;
        IecCfg.LinkAddress = LinkAddress;
        IecCfg.BalancedMode = BalancedMode;
        IecCfg.LinkOwnAddress = LinkOwnAddress;
        IecCfg.LinkPeerAddress = LinkPeerAddress;
        IecCfg.LinkAddressLength = LinkAddressLength;
        IecCfg.UseSingleCharAck = UseSingleCharAck;
        IecCfg.TimeoutForAck = TimeoutForAck;
        IecCfg.Class1QueueSize = Class1QueueSize;
        IecCfg.Class2QueueSize = Class2QueueSize;
        IecCfg.AutoInterrogation = AutoInterrogation;
        IecCfg.InterrogationPeriodSec = InterrogationPeriodSec;
    }
}
