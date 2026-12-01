using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.Dlt;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>DL/T 667-1999 继电保护接口从站页面。</summary>
public sealed class Dlt667SlaveViewModel : SlaveViewModelBase
{
    private string _deviceId = "RELAY-667";
    private int _functionType = 0x20;
    private double _simStep = 1.5;

    public Dlt667SlaveViewModel(IProtocolSession session)
        : base(session, "667 从站", "DL/T 667-1999 · 保护装置遥信遥测模拟")
    {
        var cfg = (Dlt667Config)session.Config;
        _deviceId = cfg.DeviceId;
        _functionType = cfg.FunctionType;
        _simStep = cfg.SimStep;
    }

    public string DeviceId { get => _deviceId; set => SetProperty(ref _deviceId, value); }
    public int FunctionType { get => _functionType; set => SetProperty(ref _functionType, value); }
    public double SimStep { get => _simStep; set => SetProperty(ref _simStep, value); }
    public string FunName => Dlt667Spec.FunName((byte)Math.Clamp(FunctionType, 0, 255));

    protected override void ApplyConfig()
    {
        base.ApplyConfig();
        var cfg = (Dlt667Config)Session.Config;
        cfg.DeviceId = DeviceId;
        cfg.FunctionType = (byte)Math.Clamp(FunctionType, 0, 255);
        cfg.SimStep = SimStep;
    }
}
