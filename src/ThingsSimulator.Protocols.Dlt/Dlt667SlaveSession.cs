using System.Globalization;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.IEC60870;

namespace ThingsSimulator.Protocols.Dlt;

/// <summary>DL/T 667-1999 继电保护接口从站会话。</summary>
public sealed class Dlt667SlaveSession : DltFt12SessionBase, ISlaveSession
{
    private readonly Dlt667Config _cfg;
    private PeriodicTimer? _timer;
    private Task? _simTask;

    public Dlt667SlaveSession(SessionConfig config) : base(config) => _cfg = (Dlt667Config)config;

    protected override int AddressLength => 1;
    protected override int OwnAddress => _cfg.LinkOwnAddress;
    protected override int PeerAddress => _cfg.LinkPeerAddress;
    protected override bool SingleCharAck => true;
    protected override int Port => _cfg.Port;
    protected override string Host => _cfg.LocalAddress;
    protected override string LocalAddress => _cfg.LocalAddress;
    protected override TransportMode Transport => _cfg.Transport;
    protected override bool IsSerial => _cfg.Transport == TransportMode.Serial;
    protected override string SerialPortName => _cfg.SerialPort;
    protected override int SerialBaudRate => _cfg.BaudRate;
    protected override int SerialDataBits => _cfg.DataBits;
    protected override int SerialStopBits => _cfg.StopBits;
    protected override string SerialParity => _cfg.Parity;

    public event EventHandler<CommandReceived>? CommandReceived;

    public override Task StartAsync()
    {
        if (State != LinkState.Offline) return Task.CompletedTask;
        State = LinkState.Starting;
        StartAsSlave();
        if (_cfg.SimEnabled)
        {
            _timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Max(200, _cfg.TickMs)));
            _simTask = Task.Run(SimLoopAsync);
        }
        return Task.CompletedTask;
    }

    public override async Task StopAsync()
    {
        _timer?.Dispose(); _timer = null;
        if (_simTask is not null) { try { await _simTask; } catch { } _simTask = null; }
        CloseAllLinks();
    }

    private async Task SimLoopAsync()
    {
        try
        {
            while (_timer is not null && await _timer.WaitForNextTickAsync())
            {
                foreach (var p in Points.Where(x => x.AutoChange).ToList())
                {
                    double cur = double.TryParse(p.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var d) ? d : 0;
                    string next = p.Kind switch
                    {
                        PointKind.Boolean => cur >= 0.5 ? "分" : "合",
                        PointKind.IntegratedTotal => Math.Round(cur + p.Amplitude).ToString(CultureInfo.InvariantCulture),
                        _ => (cur + (_cfg.SimStep * (Math.Sin(DateTime.Now.Ticks / 1e9) > 0 ? 1 : -1)))
                            .ToString("F2", CultureInfo.InvariantCulture)
                    };
                    p.Value = next; p.Time = DateTime.Now; p.Source = "自动模拟";
                    ApplyPoint(p);
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    protected override void OnClientConnected(IecFt12Link link)
    {
        // 667 从站上送装置标识
        var id = Dlt667Spec.Asdu.Create((byte)Dlt667Spec.Type.M_IRC_NA_3, 5, (byte)_cfg.CommonAddress,
            0xFE, 0x00, System.Text.Encoding.ASCII.GetBytes(_cfg.DeviceId.PadRight(8).Take(8).ToArray()));
        link.SendAsdu(id.Encode(), _cfg.LinkOwnAddress);
        Log(FrameDirection.Tx, "装置标识 M_IRC_NA_3", id.Encode());
    }

    protected override void OnAsdu(byte[] asdu)
    {
        var a = Dlt667Spec.Asdu.Decode(asdu);
        if (a is null) return;
        Log(FrameDirection.Rx, Dlt667Spec.Describe(asdu));

        if (a.Type == (byte)Dlt667Spec.Type.C_IGI_NA_3)
        {
            _cfg.ScanNumber = a.Data.Length > 0 ? a.Data[0] : (byte)0;
            // 总召：逐点上送，遥信用带时标报文，遥测用测量值 I/II
            foreach (var p in Points)
            {
                byte[] data = p.Kind switch
                {
                    PointKind.Boolean => Dlt667Spec.BuildTtm(p.Value == "合" || p.Value == "1", p.Time),
                    PointKind.Float => Dlt667Spec.BuildMeIeee(
                        float.TryParse(p.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var f) ? f : 0),
                    _ => Dlt667Spec.BuildMei(
                        double.TryParse(p.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var d) ? d : 0)
                };
                byte type = p.Kind switch
                {
                    PointKind.Boolean => (byte)Dlt667Spec.Type.M_TTM_TA_3,
                    PointKind.Float => (byte)Dlt667Spec.Type.M_MEII_NA_3,
                    _ => (byte)Dlt667Spec.Type.M_MEI_NA_3
                };
                var resp = Dlt667Spec.Asdu.Create(type, 9, (byte)_cfg.CommonAddress,
                    Dlt667Spec.FunOf(p.IoA), Dlt667Spec.InfOf(p.IoA), data);
                foreach (var link in Links)
                {
                    link.EnqueueClass1(resp.Encode());
                    link.SendAsdu(resp.Encode(), _cfg.LinkOwnAddress);
                }
                Log(FrameDirection.Tx, Dlt667Spec.Describe(resp.Encode()), resp.Encode());
            }
            var end = Dlt667Spec.Asdu.Create((byte)Dlt667Spec.Type.M_TGI_NA_3, 10,
                (byte)_cfg.CommonAddress, 0xFF, 0x00, [_cfg.ScanNumber]);
            foreach (var link in Links) link.SendAsdu(end.Encode(), _cfg.LinkOwnAddress);
            Log(FrameDirection.Tx, "总查询结束 M_TGI_NA_3", end.Encode());
        }
        else if (a.Type == (byte)Dlt667Spec.Type.C_SYN_TA_3)
        {
            var now = DateTime.Now;
            var resp = Dlt667Spec.Asdu.Create((byte)Dlt667Spec.Type.M_SYN_TA_3, 8,
                (byte)_cfg.CommonAddress, 0xFE, 0x00, IecTime.Encode(now));
            foreach (var link in Links) link.SendAsdu(resp.Encode(), _cfg.LinkOwnAddress);
            Notify($"667 对时完成 {now:HH:mm:ss}");
        }
        else if (a.Type is (byte)Dlt667Spec.Type.C_GRC_NA_3 or (byte)Dlt667Spec.Type.C_GC_NA_3)
        {
            var cmd = Dlt667Spec.ParseCommand(a.Data);
            int ioa = Dlt667Spec.MakeIoa(a.Fun, a.Inf);
            string value = cmd is null ? "" : cmd.Value.Value.ToString(CultureInfo.InvariantCulture);
            CommandReceived?.Invoke(this, new CommandReceived(ioa, "通用命令", value, DateTime.Now));
            var pt = FindPoint(ioa);
            if (pt is not null && cmd is not null)
            {
                pt.Value = cmd.Value.Cmd == 1 ? "合" : cmd.Value.Cmd == 0 ? "分" : value;
                pt.Time = DateTime.Now; pt.Source = "667 命令";
                ApplyPoint(pt);
            }
            var ack = Dlt667Spec.Asdu.Create(0x0C, (byte)(cmd is null ? 21 : 20), (byte)_cfg.CommonAddress,
                a.Fun, a.Inf, a.Data);
            foreach (var link in Links) link.SendAsdu(ack.Encode(), _cfg.LinkOwnAddress);
            Log(FrameDirection.Tx, $"命令{(cmd is null ? "否定" : "肯定")}确认", ack.Encode());
        }
    }

    // ---------------------------------------------------------------- ISlaveSession

    public void SetPointValue(int ioa, string value) => SetLocalValue(ioa, value);
    public void TogglePoint(int ioa)
    {
        var p = FindPoint(ioa);
        if (p is null) return;
        SetLocalValue(ioa, p.Value == "合" || p.Value == "1" ? "分" : "合");
    }
    public void AddPoint(int ioa, string name, string value, PointKind kind) =>
        ApplyPoint(new PointItem { IoA = ioa, Name = name, Value = value, Kind = kind, Source = "手动添加" });
    public void RemovePoint(int ioa) => RemoveLocalPoint(ioa);
    public void ClearPoints() => ClearLocalPoints();
}
