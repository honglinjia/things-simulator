using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>IEC 60870-5-104 从站独立页面。</summary>
public sealed class Iec104SlaveViewModel : SlaveViewModelBase
{
    private string _localAddress;
    private int _port;
    private int _t0;
    private int _t1;
    private int _t2;
    private int _t3;
    private int _k;
    private int _w;
    private int _sizeOfCa;
    private int _sizeOfIoa;
    private int _maxAsduLength;
    private int _sourceAddress;
    private int _maxQueueSize;
    private bool _multiClient;
    private bool _sendEndOfInit;
    private bool _simEnabled;
    private int _tickMs;
    private bool _sendSpontaneous;
    private bool _timeTagged;

    public Iec104SlaveViewModel(IProtocolSession session) : base(session, "IEC 60870-5-104 从站", "IEC 60870-5-104 · TCP 服务端")
    {
        _localAddress = IecCfg.LocalAddress;
        _port = IecCfg.Port;
        _t0 = IecCfg.T0; _t1 = IecCfg.T1; _t2 = IecCfg.T2; _t3 = IecCfg.T3;
        _k = IecCfg.K; _w = IecCfg.W;
        _sizeOfCa = IecCfg.SizeOfCa; _sizeOfIoa = IecCfg.SizeOfIoa;
        _maxAsduLength = IecCfg.MaxAsduLength; _sourceAddress = IecCfg.SourceAddress;
        _maxQueueSize = IecCfg.MaxQueueSize; _multiClient = IecCfg.MultiClient;
        _sendEndOfInit = IecCfg.SendEndOfInit;
        _simEnabled = IecCfg.SimEnabled; _tickMs = IecCfg.TickMs;
        _sendSpontaneous = IecCfg.SendSpontaneous; _timeTagged = IecCfg.TimeTagged;
    }

    public string LocalAddress { get => _localAddress; set => SetProperty(ref _localAddress, value); }
    public int Port { get => _port; set => SetProperty(ref _port, value); }
    public int T0 { get => _t0; set => SetProperty(ref _t0, value); }
    public int T1 { get => _t1; set => SetProperty(ref _t1, value); }
    public int T2 { get => _t2; set => SetProperty(ref _t2, value); }
    public int T3 { get => _t3; set => SetProperty(ref _t3, value); }
    public int K { get => _k; set => SetProperty(ref _k, value); }
    public int W { get => _w; set => SetProperty(ref _w, value); }
    public int SizeOfCa { get => _sizeOfCa; set => SetProperty(ref _sizeOfCa, value); }
    public int SizeOfIoa { get => _sizeOfIoa; set => SetProperty(ref _sizeOfIoa, value); }
    public int MaxAsduLength { get => _maxAsduLength; set => SetProperty(ref _maxAsduLength, value); }
    public int SourceAddress { get => _sourceAddress; set => SetProperty(ref _sourceAddress, value); }
    public int MaxQueueSize { get => _maxQueueSize; set => SetProperty(ref _maxQueueSize, value); }
    public bool MultiClient { get => _multiClient; set => SetProperty(ref _multiClient, value); }
    public bool SendEndOfInit { get => _sendEndOfInit; set => SetProperty(ref _sendEndOfInit, value); }
    public bool SimEnabled { get => _simEnabled; set => SetProperty(ref _simEnabled, value); }
    public int TickMs { get => _tickMs; set => SetProperty(ref _tickMs, value); }
    public bool SendSpontaneous { get => _sendSpontaneous; set => SetProperty(ref _sendSpontaneous, value); }
    public bool TimeTagged { get => _timeTagged; set => SetProperty(ref _timeTagged, value); }

    protected override void ApplyConfig()
    {
        base.ApplyConfig();
        IecCfg.LocalAddress = LocalAddress;
        IecCfg.Port = Port;
        IecCfg.T0 = T0; IecCfg.T1 = T1; IecCfg.T2 = T2; IecCfg.T3 = T3;
        IecCfg.K = K; IecCfg.W = W;
        IecCfg.SizeOfCa = SizeOfCa; IecCfg.SizeOfIoa = SizeOfIoa;
        IecCfg.MaxAsduLength = MaxAsduLength; IecCfg.SourceAddress = SourceAddress;
        IecCfg.MaxQueueSize = MaxQueueSize; IecCfg.MultiClient = MultiClient;
        IecCfg.SendEndOfInit = SendEndOfInit;
        IecCfg.SimEnabled = SimEnabled; IecCfg.TickMs = TickMs;
        IecCfg.SendSpontaneous = SendSpontaneous; IecCfg.TimeTagged = TimeTagged;
    }
}
