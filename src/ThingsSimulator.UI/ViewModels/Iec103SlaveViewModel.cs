using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.IEC60870;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>IEC 60870-5-103 继电保护接口从站页面。</summary>
public sealed class Iec103SlaveViewModel : SlaveViewModelBase
{
    private int _port = 10300;
    private string _deviceId = "RELAY-103";
    private int _functionType = 0x20;
    private double _simStep = 1.5;

    public Iec103SlaveViewModel(IProtocolSession session)
        : base(session, "IEC 60870-5-103 从站", "IEC 60870-5-103 · 保护装置遥信遥测模拟")
    {
        var cfg = (Iec103Config)session.Config;
        _port = cfg.Port;
        _deviceId = cfg.DeviceId;
        _functionType = cfg.FunctionType;
        _simStep = cfg.SimStep;
    }

    public int Port { get => _port; set => SetProperty(ref _port, value); }
    public string DeviceId { get => _deviceId; set => SetProperty(ref _deviceId, value); }
    public int FunctionType { get => _functionType; set => SetProperty(ref _functionType, value); }
    public double SimStep { get => _simStep; set => SetProperty(ref _simStep, value); }
    public string FunName => Iec103Spec.FunName((byte)Math.Clamp(FunctionType, 0, 255));

    protected override void ApplyConfig()
    {
        base.ApplyConfig();
        var cfg = (Iec103Config)Session.Config;
        cfg.Port = Port;
        cfg.DeviceId = DeviceId;
        cfg.FunctionType = (byte)Math.Clamp(FunctionType, 0, 255);
        cfg.SimStep = SimStep;
    }
}
