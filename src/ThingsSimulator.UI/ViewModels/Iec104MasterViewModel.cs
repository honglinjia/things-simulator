using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>IEC 60870-5-104 主站独立页面。</summary>
public sealed class Iec104MasterViewModel : MasterViewModelBase
{
    private int _t0;
    private int _t1;
    private int _t2;
    private int _t3;
    private int _k;
    private int _w;
    private int _sizeOfCa;
    private int _sizeOfIoa;
    private int _maxAsduLength;
    private bool _autoStartDt;
    private bool _autoInterrogation;
    private int _interrogationDelayMs;
    private int _interrogationPeriodSec;
    private bool _autoReconnect;
    private int _reconnectDelayMs;

    public Iec104MasterViewModel(IProtocolSession session) : base(session, "IEC 60870-5-104 主站", "IEC 60870-5-104 · TCP 客户端")
    {
        _t0 = IecCfg.T0;
        _t1 = IecCfg.T1;
        _t2 = IecCfg.T2;
        _t3 = IecCfg.T3;
        _k = IecCfg.K;
        _w = IecCfg.W;
        _sizeOfCa = IecCfg.SizeOfCa;
        _sizeOfIoa = IecCfg.SizeOfIoa;
        _maxAsduLength = IecCfg.MaxAsduLength;
        _autoStartDt = IecCfg.AutoStartDt;
        _autoInterrogation = IecCfg.AutoInterrogation;
        _interrogationDelayMs = IecCfg.InterrogationDelayMs;
        _interrogationPeriodSec = IecCfg.InterrogationPeriodSec;
        _autoReconnect = IecCfg.AutoReconnect;
        _reconnectDelayMs = IecCfg.ReconnectDelayMs;
    }

    public int T0 { get => _t0; set => SetProperty(ref _t0, value); }
    public int T1 { get => _t1; set => SetProperty(ref _t1, value); }
    public int T2 { get => _t2; set => SetProperty(ref _t2, value); }
    public int T3 { get => _t3; set => SetProperty(ref _t3, value); }
    public int K { get => _k; set => SetProperty(ref _k, value); }
    public int W { get => _w; set => SetProperty(ref _w, value); }
    public int SizeOfCa { get => _sizeOfCa; set => SetProperty(ref _sizeOfCa, value); }
    public int SizeOfIoa { get => _sizeOfIoa; set => SetProperty(ref _sizeOfIoa, value); }
    public int MaxAsduLength { get => _maxAsduLength; set => SetProperty(ref _maxAsduLength, value); }
    public bool AutoStartDt { get => _autoStartDt; set => SetProperty(ref _autoStartDt, value); }
    public bool AutoInterrogation { get => _autoInterrogation; set => SetProperty(ref _autoInterrogation, value); }
    public int InterrogationDelayMs { get => _interrogationDelayMs; set => SetProperty(ref _interrogationDelayMs, value); }
    public int InterrogationPeriodSec { get => _interrogationPeriodSec; set => SetProperty(ref _interrogationPeriodSec, value); }
    public bool AutoReconnect { get => _autoReconnect; set => SetProperty(ref _autoReconnect, value); }
    public int ReconnectDelayMs { get => _reconnectDelayMs; set => SetProperty(ref _reconnectDelayMs, value); }

    protected override void ApplyConfig()
    {
        base.ApplyConfig();
        IecCfg.T0 = T0;
        IecCfg.T1 = T1;
        IecCfg.T2 = T2;
        IecCfg.T3 = T3;
        IecCfg.K = K;
        IecCfg.W = W;
        IecCfg.SizeOfCa = SizeOfCa;
        IecCfg.SizeOfIoa = SizeOfIoa;
        IecCfg.MaxAsduLength = MaxAsduLength;
        IecCfg.AutoStartDt = AutoStartDt;
        IecCfg.AutoInterrogation = AutoInterrogation;
        IecCfg.InterrogationDelayMs = InterrogationDelayMs;
        IecCfg.InterrogationPeriodSec = InterrogationPeriodSec;
        IecCfg.AutoReconnect = AutoReconnect;
        IecCfg.ReconnectDelayMs = ReconnectDelayMs;
    }
}
