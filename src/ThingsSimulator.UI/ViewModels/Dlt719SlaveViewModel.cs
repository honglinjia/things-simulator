using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.Dlt;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>DL/T 719-2000 电能累计量从站页面。</summary>
public sealed class Dlt719SlaveViewModel : SlaveViewModelBase
{
    private int _port = 7190;
    private string _period = "60分钟";
    private int _tickMs = 1000;

    public Dlt719SlaveViewModel(IProtocolSession session)
        : base(session, "DL/T 719-2000 从站", "DL/T 719-2000 · 电能表累计量模拟")
    {
        var cfg = (Dlt719Config)session.Config;
        _port = cfg.Port;
        _period = cfg.AccountingPeriod;
        _tickMs = cfg.TickMs;
    }

    public int Port { get => _port; set => SetProperty(ref _port, value); }
    public string AccountingPeriod { get => _period; set => SetProperty(ref _period, value); }
    public IReadOnlyList<string> Periods { get; } = new[] { "15分钟", "30分钟", "60分钟", "日" };
    public int TickMs { get => _tickMs; set => SetProperty(ref _tickMs, value); }

    protected override void ApplyConfig()
    {
        base.ApplyConfig();
        var cfg = (Dlt719Config)Session.Config;
        cfg.Port = Port;
        cfg.AccountingPeriod = AccountingPeriod;
        cfg.TickMs = TickMs;
    }
}
