using CommunityToolkit.Mvvm.Input;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>从站标签页公共逻辑：点位模拟、命令接收、主动上送。</summary>
public abstract partial class SlaveViewModelBase : SessionTabViewModel
{
    private int _commonAddress = 1;
    private int _newIoA = 5001;
    private string _newName = "新点位";
    private string _newValue = "0";
    private PointKind _newKind = PointKind.Boolean;
    private string _editValue = "0";

    protected SlaveViewModelBase(IProtocolSession session, string title, string subtitle) : base(session, title, subtitle)
    {
        // CommonAddress 仅 IEC 60870 具备；Modbus/裸串口从站使用各自 Config，须安全跳过
        if (session.Config is Iec60870Config cfg) _commonAddress = cfg.CommonAddress;
    }

    protected ISlaveSession Slave => (ISlaveSession)Session;

    public int CommonAddress { get => _commonAddress; set => SetProperty(ref _commonAddress, value); }
    public int NewIoA { get => _newIoA; set => SetProperty(ref _newIoA, value); }
    public string NewName { get => _newName; set => SetProperty(ref _newName, value); }
    public string NewValue { get => _newValue; set => SetProperty(ref _newValue, value); }
    public PointKind NewKind { get => _newKind; set => SetProperty(ref _newKind, value); }
    public string EditValue { get => _editValue; set => SetProperty(ref _editValue, value); }

    public IEnumerable<PointKind> PointKinds => Enum.GetValues<PointKind>();

    [RelayCommand]
    private void Toggle(PointItem? point)
    {
        if (point is null) return;
        try { Slave.TogglePoint(point.IoA); }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private void ApplyEdit()
    {
        if (SelectedPoint is null) { Report("请先选择一个点位"); return; }
        try
        {
            Slave.SetPointValue(SelectedPoint.IoA, EditValue);
            Report($"已设置 IOA={SelectedPoint.IoA} = {EditValue}");
        }
        catch (Exception ex) { Report(ex.Message); }
    }

    protected virtual int ResolveNewIoA() => NewIoA;
    protected virtual PointKind ResolveNewKind() => NewKind;

    protected virtual void SyncNewIoAAfterAdd(int addedIoA)
    {
        NewIoA = addedIoA;
        while (Points.Any(p => p.IoA == NewIoA)) NewIoA++;
    }

    [RelayCommand]
    private void AddPoint()
    {
        try
        {
            int ioa = ResolveNewIoA();
            Slave.AddPoint(ioa, NewName, NewValue, ResolveNewKind());
            Report($"已添加点位 IOA={ioa}");
            SyncNewIoAAfterAdd(ioa);
        }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private void DeletePoint()
    {
        if (SelectedPoint is null) { Report("请先选择一个点位"); return; }
        var ioa = SelectedPoint.IoA;
        try
        {
            Slave.RemovePoint(ioa);
            Report($"已删除点位 IOA={ioa}");
        }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private void ClearPoints()
    {
        try
        {
            Slave.ClearPoints();
            Report("已清空点表");
        }
        catch (Exception ex) { Report(ex.Message); }
    }

    protected override void ApplyConfig()
    {
        if (Session.Config is Iec60870Config cfg) cfg.CommonAddress = CommonAddress;
    }
}
