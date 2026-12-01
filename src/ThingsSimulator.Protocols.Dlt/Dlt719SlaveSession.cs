using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.IEC60870;

namespace ThingsSimulator.Protocols.Dlt;

/// <summary>DL/T 719-2000 电能累计量从站会话。</summary>
public sealed class Dlt719SlaveSession : DltFt12SessionBase, ISlaveSession
{
    private readonly Dlt719Config _cfg;
    private PeriodicTimer? _timer;
    private Task? _simTask;

    public Dlt719SlaveSession(SessionConfig config) : base(config) => _cfg = (Dlt719Config)config;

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
                // 累计量按配置的增量推进
                foreach (var p in Points.Where(x => x.Kind == PointKind.IntegratedTotal && x.AutoChange).ToList())
                {
                    double cur = double.TryParse(p.Value, System.Globalization.NumberStyles.Any,
                        System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;
                    var next = cur + p.Amplitude;
                    p.Value = Math.Round(next).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    p.Time = DateTime.Now;
                    p.Source = "自动模拟";
                    ApplyPoint(p);
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    protected override void OnClientConnected(IecFt12Link link)
    {
        // 上线后主动报初始化结束
        var ei = Dlt719Spec.Asdu.Create((byte)Dlt719Spec.Type.M_EI_NA_2, 5, _cfg.CommonAddress);
        ei.Objects.Add((0, [0x00]));
        link.SendAsdu(ei.Encode(), _cfg.LinkOwnAddress);
        Log(FrameDirection.Tx, "初始化结束 M_EI_NA_2", ei.Encode());
    }

    protected override void OnAsdu(byte[] asdu)
    {
        var parsed = Dlt719Spec.Asdu.Decode(asdu);
        if (parsed is null) return;
        Log(FrameDirection.Rx, Dlt719Spec.Describe(asdu));
        CommandReceived?.Invoke(this, new CommandReceived(0, Dlt719Spec.TypeName(parsed.Type), "", DateTime.Now));

        if (parsed.Type == (byte)Dlt719Spec.Type.C_CI_NA_2)
        {
            // 总召：把全部累计量按 4 字节 BCR + 品质 + CP40 上送
            foreach (var batch in Points.Where(p => p.Kind == PointKind.IntegratedTotal).Chunk(6))
            {
                var resp = Dlt719Spec.Asdu.Create((byte)Dlt719Spec.Type.M_IT_TA_2, 5, _cfg.CommonAddress);
                foreach (var p in batch)
                {
                    int v = int.TryParse(p.Value, System.Globalization.NumberStyles.Any,
                        System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;
                    resp.Objects.Add((p.IoA, Dlt719Spec.Asdu.BuildCounter(v, 0, false, false, !p.Good, p.Time)));
                }
                if (resp.Objects.Count == 0) continue;
                foreach (var link in Links)
                {
                    link.EnqueueClass1(resp.Encode());
                    link.SendAsdu(resp.Encode(), _cfg.LinkOwnAddress);
                }
                Log(FrameDirection.Tx, Dlt719Spec.Describe(resp.Encode()), resp.Encode());
            }
        }
        else if (parsed.Type == (byte)Dlt719Spec.Type.C_RD_NA_2 && parsed.Objects.Count > 0)
        {
            int ioa = parsed.Objects[0].Ioa;
            var point = FindPoint(ioa);
            if (point is null) return;
            int v = int.TryParse(point.Value, System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;
            var resp = Dlt719Spec.Asdu.Create((byte)Dlt719Spec.Type.M_IT_TA_2, 5, _cfg.CommonAddress);
            resp.Objects.Add((ioa, Dlt719Spec.Asdu.BuildCounter(v, 0, false, false, !point.Good, point.Time)));
            foreach (var link in Links) link.SendAsdu(resp.Encode(), _cfg.LinkOwnAddress);
            Log(FrameDirection.Tx, Dlt719Spec.Describe(resp.Encode()), resp.Encode());
        }
        else if (parsed.Type == (byte)Dlt719Spec.Type.C_TI_NA_2)
        {
            var resp = Dlt719Spec.Asdu.Create((byte)Dlt719Spec.Type.M_TI_TA_2, 8, _cfg.CommonAddress);
            resp.Objects.Add((0, Dlt719Spec.EncodeCp40(DateTime.Now)));
            foreach (var link in Links) link.SendAsdu(resp.Encode(), _cfg.LinkOwnAddress);
            Log(FrameDirection.Tx, "系统时间响应 M_TI_TA_2", resp.Encode());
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
