using ThingsSimulator.Core.Models;
using ThingsSimulator.Core.Services;
using ThingsSimulator.Protocols.Abstractions;
using lib60870.CS101;

namespace ThingsSimulator.Protocols.IEC60870;

/// <summary>60870 主/从站会话的公共部分：点位、状态、事件、日志。</summary>
public abstract class IecSessionBase : IProtocolSession, IPointTableSession
{
    private readonly object _gate = new();
    private readonly Dictionary<int, PointItem> _points = new();
    private LinkState _state = LinkState.Offline;

    protected IecSessionBase(SessionConfig config)
    {
        Config = config;
        var iec = (Iec60870Config)config;
        AppParams = new ApplicationLayerParameters
        {
            SizeOfCA = iec.SizeOfCa,
            SizeOfIOA = iec.SizeOfIoa,
            SizeOfCOT = 1,
            MaxAsduLength = iec.MaxAsduLength,
            OA = (byte)iec.SourceAddress
        };
        SeedDemoPoints();
    }

    protected ApplicationLayerParameters AppParams { get; }
    protected Iec60870Config Cfg => (Iec60870Config)Config;

    public string Id => Config.Id;
    public SessionConfig Config { get; }

    public LinkState State
    {
        get => _state;
        protected set
        {
            if (_state == value) return;
            _state = value;
            StateChanged?.Invoke(this, value);
        }
    }

    public IReadOnlyList<PointItem> Points
    {
        get { lock (_gate) { return _points.Values.OrderBy(x => x.IoA).Select(Clone).ToList(); } }
    }

    public event EventHandler<LinkState>? StateChanged;
    public event EventHandler<PointItem>? PointChanged;
    public event EventHandler<int>? PointRemoved;
    public event EventHandler? PointsCleared;
    public event EventHandler<FrameLog>? FrameLogged;
    public event EventHandler<string>? Notification;

    public abstract Task StartAsync();
    public abstract Task StopAsync();

    public void Dispose()
    {
        try { StopAsync().GetAwaiter().GetResult(); }
        catch { /* 退出时忽略清理异常 */ }
        GC.SuppressFinalize(this);
    }

    protected void SetState(LinkState state) => State = state;

    protected void Notify(string message) => Notification?.Invoke(this, message);

    protected void Log(FrameDirection direction, string text, byte[]? bytes = null)
    {
        var hex = bytes is null ? string.Empty : Convert.ToHexString(bytes);
        FrameLogged?.Invoke(this, new FrameLog(DateTime.Now, direction, text, hex));
    }

    protected void ApplyPoint(PointItem point)
    {
        lock (_gate) { _points[point.IoA] = Clone(point); }
        PointChanged?.Invoke(this, Clone(point));
    }

    protected void ApplyPoints(IEnumerable<PointItem> points)
    {
        foreach (var point in points) ApplyPoint(point);
    }

    protected PointItem? FindPoint(int ioa)
    {
        lock (_gate) { return _points.TryGetValue(ioa, out var point) ? Clone(point) : null; }
    }

    protected void AddLocalPoint(int ioa, string name, string value, PointKind kind)
    {
        var point = FindPoint(ioa) ?? new PointItem();
        point.IoA = ioa;
        point.Name = string.IsNullOrWhiteSpace(name) ? $"点位 {ioa}" : name;
        point.Value = value;
        point.Kind = kind;
        point.Good = true;
        point.Time = DateTime.Now;
        point.Source = "本地模拟";
        ApplyPoint(point);
    }

    protected void SetLocalValue(int ioa, string value)
    {
        var point = FindPoint(ioa);
        if (point is null) return;
        point.Value = value;
        point.Time = DateTime.Now;
        ApplyPoint(point);
    }

    /// <summary>删除单个点位，并清理其模拟状态。</summary>
    protected bool RemoveLocalPoint(int ioa)
    {
        bool removed;
        lock (_gate)
        {
            removed = _points.Remove(ioa);
            _simPhase.Remove(ioa);
            _simTick.Remove(ioa);
        }
        if (removed) PointRemoved?.Invoke(this, ioa);
        return removed;
    }

    /// <summary>清空全部点位及模拟状态。</summary>
    protected void ClearLocalPoints()
    {
        lock (_gate)
        {
            _points.Clear();
            _simPhase.Clear();
            _simTick.Clear();
        }
        PointsCleared?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>按类型分组构造总召唤响应 ASDU（每帧最多 8 个点，避免超长）。</summary>
    protected IEnumerable<ASDU> BuildPointAsdus(CauseOfTransmission cot)
    {
        var map = new[]
        {
            (TypeID.M_SP_NA_1, PointKind.Boolean),
            (TypeID.M_DP_NA_1, PointKind.Double),
            (TypeID.M_ME_NA_1, PointKind.Normalized),
            (TypeID.M_ME_NB_1, PointKind.Scaled),
            (TypeID.M_ME_NC_1, PointKind.Float),
            (TypeID.M_ST_NA_1, PointKind.Step),
            (TypeID.M_IT_NA_1, PointKind.IntegratedTotal)
        };
        foreach (var (type, kind) in map)
        {
            var items = Points.Where(p => p.Kind == kind).ToList();
            foreach (var batch in items.Chunk(8))
            {
                var asdu = new ASDU(AppParams, cot, false, false, 0, Cfg.CommonAddress, false);
                foreach (var item in batch)
                {
                    var io = IecAsduCodec.BuildInformationObject(item, type);
                    if (io is not null) asdu.AddInformationObject(io);
                }
                if (asdu.NumberOfElements > 0) yield return asdu;
            }
        }
    }

    protected ASDU? BuildSinglePointAsdu(int ioa, CauseOfTransmission cot)
    {
        var point = FindPoint(ioa);
        if (point is null) return null;
        var io = IecAsduCodec.BuildInformationObject(point, MapType(point.Kind));
        if (io is null) return null;
        var asdu = new ASDU(AppParams, cot, false, false, 0, Cfg.CommonAddress, false);
        asdu.AddInformationObject(io);
        return asdu;
    }

    protected static TypeID MapType(PointKind kind) => kind switch
    {
        PointKind.Float => TypeID.M_ME_NC_1,
        PointKind.Scaled => TypeID.M_ME_NB_1,
        PointKind.Normalized => TypeID.M_ME_NA_1,
        PointKind.Step => TypeID.M_ST_NA_1,
        PointKind.Double => TypeID.M_DP_NA_1,
        PointKind.Bitstring => TypeID.M_BO_NA_1,
        PointKind.IntegratedTotal => TypeID.M_IT_NA_1,
        _ => TypeID.M_SP_NA_1
    };

    private void SeedDemoPoints()
    {
        var saved = Config.Points?.Select(Clone).ToList();
        if (saved is { Count: > 0 }) ApplyPoints(saved);
        else ApplyPoints(PointTableFactory.CreateDefault());
    }

    /// <summary>工程恢复 / CSV 导入：整表替换，同时清空模拟状态避免旧相位串到新点。</summary>
    public void ReplacePoints(IReadOnlyList<PointItem> points)
    {
        ClearLocalPoints();
        ApplyPoints(points.Select(Clone));
    }

    // ---------------------------------------------------------------- 点位自动模拟

    private readonly Dictionary<int, double> _simPhase = new();
    private readonly Dictionary<int, long> _simTick = new();
    private readonly Random _simRnd = new(PointTableFactory.Seed ^ 0x5F3759DF);

    /// <summary>
    /// 按 Iec104Simulator 的模拟规则更新所有 AutoChange 点位：
    /// Toggle 翻转、Sine 正弦、RandomWalk 随机游走、Increment 递增。
    /// 返回本次发生变化的点位，供从站主动上送。
    /// </summary>
    protected IReadOnlyList<PointItem> SimulateTick()
    {
        var changed = new List<PointItem>();
        if (!Cfg.SimEnabled) return changed;
        foreach (var p in Points.Where(x => x.AutoChange).ToList())
        {
            _simTick.TryGetValue(p.IoA, out var tick);
            tick++;
            _simTick[p.IoA] = tick;
            // 按各自 PeriodMs 与统一的 TickMs 决定本次是否推进。
            var span = Math.Max(1, (int)Math.Round(p.PeriodMs / (double)Math.Max(1, Cfg.TickMs)));
            if (tick % span != 0) continue;

            _simPhase.TryGetValue(p.IoA, out var phase);
            var value = NextSimValue(p, phase, out var newPhase);
            _simPhase[p.IoA] = newPhase;

            var updated = Clone(p);
            updated.Value = FormatValue(value, p.Kind);
            updated.Time = DateTime.Now;
            updated.Source = "自动模拟";
            ApplyPoint(updated);
            changed.Add(updated);
        }
        return changed;
    }

    private double NextSimValue(PointItem p, double phase, out double newPhase)
    {
        double current = double.TryParse(p.Value, System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;
        newPhase = phase;
        switch (p.Mode)
        {
            case ChangeMode.Toggle:
                return Math.Abs(current) < 0.5 ? 1 : 0;
            case ChangeMode.Sine:
                newPhase = phase + 0.35;
                var mid = (p.Min + p.Max) / 2.0;
                return mid + p.Amplitude * Math.Sin(newPhase);
            case ChangeMode.RandomWalk:
                return Math.Clamp(current + (_simRnd.NextDouble() * 2 - 1) * p.Amplitude, p.Min, p.Max);
            case ChangeMode.Increment:
                return current + p.Amplitude;
            default:
                return current;
        }
    }

    private static string FormatValue(double value, PointKind kind) => kind switch
    {
        PointKind.Boolean => value >= 0.5 ? "合" : "分",
        PointKind.Double => value >= 1.5 ? "合" : value >= 0.5 ? "分" : "中间",
        PointKind.Normalized => value.ToString("F4", System.Globalization.CultureInfo.InvariantCulture),
        PointKind.Scaled or PointKind.IntegratedTotal => Math.Round(value).ToString(System.Globalization.CultureInfo.InvariantCulture),
        PointKind.Float => value.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
        _ => value.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)
    };

    private static PointItem Clone(PointItem p) => new()
    {
        IoA = p.IoA,
        Name = p.Name,
        Kind = p.Kind,
        Value = p.Value,
        Good = p.Good,
        Time = p.Time,
        Source = p.Source,
        Group = p.Group,
        AutoChange = p.AutoChange,
        Mode = p.Mode,
        PeriodMs = p.PeriodMs,
        Min = p.Min,
        Max = p.Max,
        Amplitude = p.Amplitude
    };
}
