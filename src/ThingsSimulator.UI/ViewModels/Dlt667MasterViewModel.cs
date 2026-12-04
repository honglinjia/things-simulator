using CommunityToolkit.Mvvm.Input;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.Dlt;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>DL/T 667-1999 继电保护接口主站页面。</summary>
public partial class Dlt667MasterViewModel : SessionTabViewModel
{
    private string _host = "127.0.0.1";
    private int _port = 6670;
    private int _linkAddress = 1;
    private int _commonAddress = 1;
    private int _pollIntervalMs = 2000;
    private bool _autoPoll = true;
    private int _ioa = 8192;
    private bool _commandOn = true;

    public Dlt667MasterViewModel(IProtocolSession session)
        : base(session, "DL/T 667-1999 主站", "DL/T 667-1999 · 继电保护总查询与控制")
    {
        var cfg = (Dlt667Config)session.Config;
        _host = cfg.Host; _port = cfg.Port; _linkAddress = cfg.LinkPeerAddress;
        _commonAddress = cfg.CommonAddress; _pollIntervalMs = cfg.PollIntervalMs; _autoPoll = cfg.AutoPoll;
        _ioa = Dlt667Spec.MakeIoa(cfg.FunctionType, 0x01);
    }

    private IMasterSession Master => (IMasterSession)Session;

    public string Host { get => _host; set => SetProperty(ref _host, value); }
    public int Port { get => _port; set => SetProperty(ref _port, value); }
    public int LinkAddress { get => _linkAddress; set => SetProperty(ref _linkAddress, value); }
    public int CommonAddress { get => _commonAddress; set => SetProperty(ref _commonAddress, value); }
    public int PollIntervalMs { get => _pollIntervalMs; set => SetProperty(ref _pollIntervalMs, value); }
    public bool AutoPoll { get => _autoPoll; set => SetProperty(ref _autoPoll, value); }
    public int IoA { get => _ioa; set => SetProperty(ref _ioa, value); }
    public bool CommandOn { get => _commandOn; set => SetProperty(ref _commandOn, value); }
    public string FunText => $"FUN={Dlt667Spec.FunOf(IoA):X2} · INF={Dlt667Spec.InfOf(IoA)}";

    [RelayCommand]
    private async Task Interrogate()
    {
        try { await Master.SendInterrogationAsync(20); }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private async Task ClockSync()
    {
        try { await Master.SendClockSyncAsync(); }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private async Task Read()
    {
        try { await Master.SendReadAsync(IoA); }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private async Task Command()
    {
        try { await Master.SendSingleCommandAsync(IoA, CommandOn, false); }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private void Pick(PointItem? point) { if (point is not null) IoA = point.IoA; }

    protected override void ApplyConfig()
    {
        base.ApplyConfig();
        var cfg = (Dlt667Config)Session.Config;
        cfg.Host = Host; cfg.Port = Port; cfg.LinkPeerAddress = LinkAddress;
        cfg.CommonAddress = CommonAddress; cfg.PollIntervalMs = PollIntervalMs; cfg.AutoPoll = AutoPoll;
    }
}
