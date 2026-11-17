using CommunityToolkit.Mvvm.Input;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>主站标签页公共逻辑：连接参数、点位选择、命令下发。</summary>
public abstract partial class MasterViewModelBase : SessionTabViewModel
{
    private string _host = "127.0.0.1";
    private int _port = 2404;
    private int _commonAddress = 1;
    private int _qoi = 20;
    private int _ioa = 1001;
    private bool _commandOn = true;
    private int _doubleState = 2;

    protected MasterViewModelBase(IProtocolSession session, string title, string subtitle) : base(session, title, subtitle)
    {
        // 仅 IEC 60870 配置具备以下字段；非 IEC 会话使用各自 Config，安全跳过
        if (session.Config is Iec60870Config cfg)
        {
            _host = cfg.Host;
            _port = cfg.Port;
            _commonAddress = cfg.CommonAddress;
            _qoi = cfg.Qoi;
        }
    }

    protected IMasterSession Master => (IMasterSession)Session;

    public string Host { get => _host; set => SetProperty(ref _host, value); }
    public int Port { get => _port; set => SetProperty(ref _port, value); }
    public int CommonAddress { get => _commonAddress; set => SetProperty(ref _commonAddress, value); }
    public int Qoi { get => _qoi; set => SetProperty(ref _qoi, value); }
    public int IoA { get => _ioa; set => SetProperty(ref _ioa, value); }
    public bool CommandOn { get => _commandOn; set => SetProperty(ref _commandOn, value); }
    public int DoubleState { get => _doubleState; set => SetProperty(ref _doubleState, value); }

    [RelayCommand]
    private async Task Interrogate()
    {
        try { await Master.SendInterrogationAsync((byte)Qoi); }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private async Task Read()
    {
        try { await Master.SendReadAsync(IoA); }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private async Task SingleCommand()
    {
        try { await Master.SendSingleCommandAsync(IoA, CommandOn, false); }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private async Task DoubleCommand()
    {
        try { await Master.SendDoubleCommandAsync(IoA, DoubleState, false); }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private async Task ClockSync()
    {
        try { await Master.SendClockSyncAsync(); }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private void Pick(PointItem? point)
    {
        if (point is not null) IoA = point.IoA;
    }

    protected override void ApplyConfig()
    {
        if (Session.Config is Iec60870Config cfg)
        {
            cfg.Host = Host;
            cfg.Port = Port;
            cfg.CommonAddress = CommonAddress;
            cfg.Qoi = Qoi;
        }
    }
}
