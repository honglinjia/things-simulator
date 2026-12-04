using CommunityToolkit.Mvvm.Input;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.IEC60870;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>IEC 60870-5-102 电能累计量主站页面。</summary>
public partial class Iec102MasterViewModel : SessionTabViewModel
{
    private string _host = "127.0.0.1";
    private int _port = 10200;
    private int _linkAddress = 1;
    private int _commonAddress = 1;
    private string _period = "60分钟";
    private int _pollIntervalMs = 2000;
    private bool _autoPoll = true;
    private int _ioa = 1;

    public Iec102MasterViewModel(IProtocolSession session)
        : base(session, "IEC 60870-5-102 主站", "IEC 60870-5-102 · 电能累计量召唤与抄读")
    {
        var cfg = (Iec102Config)session.Config;
        _host = cfg.Host; _port = cfg.Port; _linkAddress = cfg.LinkPeerAddress;
        _commonAddress = cfg.CommonAddress; _period = cfg.AccountingPeriod;
        _pollIntervalMs = cfg.PollIntervalMs; _autoPoll = cfg.AutoPoll;
        if (Points.Count > 0) _ioa = Points[0].IoA;
    }

    private IMasterSession Master => (IMasterSession)Session;

    public string Host { get => _host; set => SetProperty(ref _host, value); }
    public int Port { get => _port; set => SetProperty(ref _port, value); }
    public int LinkAddress { get => _linkAddress; set => SetProperty(ref _linkAddress, value); }
    public int CommonAddress { get => _commonAddress; set => SetProperty(ref _commonAddress, value); }
    public string AccountingPeriod { get => _period; set => SetProperty(ref _period, value); }
    public IReadOnlyList<string> Periods { get; } = new[] { "15分钟", "30分钟", "60分钟", "日" };
    public int PollIntervalMs { get => _pollIntervalMs; set => SetProperty(ref _pollIntervalMs, value); }
    public bool AutoPoll { get => _autoPoll; set => SetProperty(ref _autoPoll, value); }
    public int IoA { get => _ioa; set => SetProperty(ref _ioa, value); }

    [RelayCommand]
    private async Task Interrogate()
    {
        try { await Master.SendCounterInterrogationAsync(); }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private async Task Read()
    {
        try { await Master.SendReadAsync(IoA); }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private async Task ClockSync()
    {
        try { await Master.SendClockSyncAsync(); }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private void Pick(PointItem? point) { if (point is not null) IoA = point.IoA; }

    protected override void ApplyConfig()
    {
        base.ApplyConfig();
        var cfg = (Iec102Config)Session.Config;
        cfg.Host = Host; cfg.Port = Port; cfg.LinkPeerAddress = LinkAddress;
        cfg.CommonAddress = CommonAddress; cfg.AccountingPeriod = AccountingPeriod;
        cfg.PollIntervalMs = PollIntervalMs; cfg.AutoPoll = AutoPoll;
    }
}
