using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.Dlt645;

/// <summary>
/// 645 主/从站公共部分：点表（IoA 即数据标识）、事件、帧日志、数值模拟。
/// </summary>
public abstract class Dlt645SessionBase : IProtocolSession, IPointTableSession
{
    protected readonly object Gate = new();
    private readonly Dictionary<int, PointItem> _points = new();
    private readonly Dictionary<int, long> _simTick = new();
    private readonly Dictionary<int, double> _simPhase = new();
    private LinkState _state = LinkState.Offline;

    protected Dlt645SessionBase(SessionConfig config)
    {
        Config = config;
        SeedDefaultPoints();
    }

    public string Id => Config.Id;
    public SessionConfig Config { get; }
    public Dlt645Config Cfg => (Dlt645Config)Config;

    /// <summary>主站读取的目标表地址；从站用它作为本机地址。</summary>
    public string MeterAddress
    {
        get
        {
            var digits = new string((Cfg.MeterAddress ?? string.Empty).Where(char.IsDigit).Take(12).ToArray());
            return digits.PadLeft(12, '0');
        }
    }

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
        get { lock (Gate) return _points.Values.OrderBy(x => x.IoA).Select(Clone).ToList(); }
    }

    public event EventHandler<LinkState>? StateChanged;
    public event EventHandler<PointItem>? PointChanged;
    public event EventHandler<int>? PointRemoved;
    public event EventHandler? PointsCleared;
    public event EventHandler<FrameLog>? FrameLogged;
    public event EventHandler<string>? Notification;

    protected event EventHandler<CommandReceived>? CommandApplied;

    public abstract Task StartAsync();
    public abstract Task StopAsync();

    public void Dispose()
    {
        try { StopAsync().GetAwaiter().GetResult(); } catch { /* ignore */ }
        GC.SuppressFinalize(this);
    }

    protected void SetState(LinkState state) => State = state;
    protected void Notify(string message) => Notification?.Invoke(this, message);

    protected void Log(FrameDirection direction, string text, byte[]? bytes = null) =>
        FrameLogged?.Invoke(this, new FrameLog(DateTime.Now, direction, text,
            bytes is null ? string.Empty : $"[{Dlt645Framing.Hex(bytes)}]"));

    // ---------------------------------------------------------------- 点位

    private void SeedDefaultPoints()
    {
        var saved = Config.Points?.Select(Clone).ToList();
        if (saved is { Count: > 0 })
        {
            ApplyPoints(saved);
            return;
        }

        foreach (var def in Dlt645Framing.KnownDataIds)
        {
            if (def.IoA == 80000) continue; // 时间由从站实时生成，不作为固定点位
            bool isEnergy = def.Unit is "kWh" or "kvarh";
            AddLocalPoint(def.IoA, $"{def.Name} ({def.DiText})", SeedValue(def.IoA),
                isEnergy ? PointKind.IntegratedTotal : PointKind.Scaled,
                autoChange: !isEnergy || def.IoA == 0 || def.IoA == 10000,
                min: isEnergy ? 0 : def.IoA / 10000 % 10 == 1 ? 210 : 0,
                max: isEnergy ? 999999 : def.IoA / 10000 % 10 == 1 ? 240 : 100,
                amplitude: isEnergy ? 0.01 : def.Decimals switch { 1 => 1.5, 3 => 0.05, _ => 0.2 });
        }
    }

    private static string SeedValue(int ioa) => ioa switch
    {
        0 => "12345.67",
        10000 => "23456.78",
        20000 => "12.34",
        40000 => "678.90",
        50000 => "45.67",
        2010100 => "220.5",
        2020100 => "219.8",
        2030100 => "221.2",
        2010200 => "5.234",
        2020200 => "4.987",
        2030200 => "5.102",
        2010300 => "3.4",
        2010400 => "0.985",
        _ => "0"
    };

    protected void AddLocalPoint(int ioa, string name, string value, PointKind kind,
        bool autoChange = false, double min = 0, double max = 100, double amplitude = 1)
    {
        var point = new PointItem
        {
            IoA = ioa,
            Name = name,
            Value = value,
            Kind = kind,
            Good = true,
            Time = DateTime.Now,
            Source = "本地模拟",
            AutoChange = autoChange,
            Mode = kind == PointKind.IntegratedTotal ? ChangeMode.Increment : ChangeMode.Sine,
            PeriodMs = 3000,
            Min = min,
            Max = max,
            Amplitude = amplitude
        };
        lock (Gate) _points[ioa] = point;
        PointChanged?.Invoke(this, Clone(point));
    }

    protected void ApplyPoint(PointItem point)
    {
        lock (Gate) _points[point.IoA] = Clone(point);
        PointChanged?.Invoke(this, Clone(point));
    }

    protected void ApplyPoints(IEnumerable<PointItem> points)
    {
        foreach (var p in points) ApplyPoint(p);
    }

    protected PointItem? FindPoint(int ioa)
    {
        lock (Gate) return _points.TryGetValue(ioa, out var p) ? Clone(p) : null;
    }

    protected bool RemoveLocalPoint(int ioa)
    {
        bool removed;
        lock (Gate)
        {
            removed = _points.Remove(ioa);
            _simTick.Remove(ioa);
            _simPhase.Remove(ioa);
        }
        if (removed) PointRemoved?.Invoke(this, ioa);
        return removed;
    }

    protected void ClearLocalPoints()
    {
        lock (Gate)
        {
            _points.Clear();
            _simTick.Clear();
            _simPhase.Clear();
        }
        PointsCleared?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>工程恢复 / CSV 导入：整表替换，同时清空模拟相位。</summary>
    public void ReplacePoints(IReadOnlyList<PointItem> points)
    {
        ClearLocalPoints();
        ApplyPoints(points.Select(Clone));
    }

    protected void SetLocalValue(int ioa, string value)
    {
        var p = FindPoint(ioa);
        if (p is null) return;
        p.Value = value;
        p.Time = DateTime.Now;
        p.Source = "本地模拟";
        ApplyPoint(p);
    }

    protected void ApplyReadValue(int ioa, string value)
    {
        var p = FindPoint(ioa) ?? NewPoint(ioa, Dlt645Framing.NameOf(ioa));
        p.Value = value;
        p.Good = true;
        p.Time = DateTime.Now;
        p.Source = "DL/T645 主站";
        ApplyPoint(p);
    }

    private static PointItem NewPoint(int ioa, string name) => new()
    {
        IoA = ioa,
        Name = name,
        Kind = PointKind.Scaled,
        Value = "0",
        Good = true,
        Source = "DL/T645 主站"
    };

    protected void RaiseCommand(int ioa, string operation, string value)
    {
        CommandApplied?.Invoke(this, new CommandReceived(ioa, operation, value, DateTime.Now));
        Notify($"收到{operation} DI={ioa:D8} = {value}");
    }

    // ---------------------------------------------------------------- 模拟

    protected void SimulateTick()
    {
        if (!Cfg.SimEnabled) return;
        foreach (var p in Points.Where(x => x.AutoChange).ToList())
        {
            _simTick.TryGetValue(p.IoA, out var tick);
            tick++;
            _simTick[p.IoA] = tick;
            var span = Math.Max(1, (int)Math.Round(p.PeriodMs / (double)Math.Max(1, Cfg.TickMs)));
            if (tick % span != 0) continue;

            _simPhase.TryGetValue(p.IoA, out var phase);
            int decimals = Dlt645Framing.FindDataId(p.IoA)?.Decimals ?? 0;
            double current = double.TryParse(p.Value, out var v) ? v : p.Min;
            double next;
            if (p.Mode == ChangeMode.Increment)
            {
                next = current + Math.Max(0.001, p.Amplitude);
                if (next > p.Max) next = p.Min;
            }
            else if (p.Mode == ChangeMode.Sine)
            {
                phase += 0.35;
                if (phase > 20) phase = 0;
                next = p.Min + (p.Max - p.Min) * (0.5 + 0.5 * Math.Sin(phase));
            }
            else next = current;

            _simPhase[p.IoA] = phase;
            var updated = Clone(p);
            updated.Value = next.ToString("F" + decimals, System.Globalization.CultureInfo.InvariantCulture);
            updated.Time = DateTime.Now;
            ApplyPoint(updated);
        }
    }

    protected static PointItem Clone(PointItem p) => new()
    {
        IoA = p.IoA, Name = p.Name, Kind = p.Kind, Value = p.Value, Good = p.Good,
        Time = p.Time, Source = p.Source, Group = p.Group, AutoChange = p.AutoChange,
        Mode = p.Mode, PeriodMs = p.PeriodMs, Min = p.Min, Max = p.Max, Amplitude = p.Amplitude
    };
}
