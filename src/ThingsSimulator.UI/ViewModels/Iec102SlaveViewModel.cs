using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.IEC60870;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>IEC 60870-5-102 电能累计量从站页面。</summary>
public sealed class Iec102SlaveViewModel : SlaveViewModelBase
{
    private int _port = 10200;
    private string _period = "60分钟";
    private int _tickMs = 1000;

    public Iec102SlaveViewModel(IProtocolSession session)
        : base(session, "IEC 60870-5-102 从站", "IEC 60870-5-102 · 电能表累计量模拟")
    {
        var cfg = (Iec102Config)session.Config;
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
        var cfg = (Iec102Config)Session.Config;
        cfg.Port = Port;
        cfg.AccountingPeriod = AccountingPeriod;
        cfg.TickMs = TickMs;
    }
}
