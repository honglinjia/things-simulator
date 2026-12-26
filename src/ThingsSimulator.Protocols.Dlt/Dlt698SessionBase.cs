using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.Dlt;

/// <summary>698 主/从站公共部分：对象点表、事件、帧日志与数值模拟。</summary>
public abstract class Dlt698SessionBase : IProtocolSession
{
    protected readonly object Gate = new();
    private readonly Dictionary<int, PointItem> _points = new();
    private readonly Dictionary<int, long> _simTick = new();
    private readonly Dictionary<int, double> _simPhase = new();
    private LinkState _state = LinkState.Offline;

    protected Dlt698SessionBase(SessionConfig config)
    {
        Config = config;
        SeedDefaultPoints();
    }

    public string Id => Config.Id;
    public SessionConfig Config { get; }
    public Dlt698Config Cfg => (Dlt698Config)Config;

    /// <summary>主站请求目标 / 从站本机逻辑地址。</summary>
    public string LogicAddress => Dlt698Framing.AddressText(Dlt698Framing.ParseAddress(Cfg.LogicAddress));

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
            bytes is null ? string.Empty : $"[{Dlt698Framing.Hex(bytes)}]"));

    // ---------------------------------------------------------------- 点位

    private void SeedDefaultPoints()
    {
        foreach (var obj in Dlt698Framing.KnownObjects)
        {
            bool isEnergy = obj.Unit is "kWh" or "kvarh";
            bool auto = obj.Oi is not (Dlt698Framing.ClockOi or Dlt698Framing.MeterAddressOi);
            var (min, max, amp) = obj.Oi switch
            {
                0x2000 => (210.0, 240.0, 1.5),       // 电压 210~240V
                0x2001 => (0.0, 10.0, 0.05),         // 电流 0~10A
                0x2004 => (2000.0, 5000.0, 50.0),    // 有功功率（W）
                0x200A => (0.90, 0.99, 0.005),       // 功率因数
                _ => (0.0, 100000.0, isEnergy ? 0.01 : 0.1)
            };
            AddLocalPoint(obj.Oi, $"{obj.Name} (OI {obj.OiText})", SeedValue(obj.Oi),
                isEnergy ? PointKind.IntegratedTotal : PointKind.Scaled,
                autoChange: auto, min: min, max: max, amplitude: amp);
        }
    }

    private static string SeedValue(int oi) => oi switch
    {
        0x0000 => "12345.67",
        0x0010 => "23456.78",
        0x0020 => "12.34",
        0x2000 => "220.5",
        0x2001 => "5.234",
        0x2004 => "3456.7",
        0x200A => "0.985",
        Dlt698Framing.ClockOi => "2026-12-26 10:00:00",
        Dlt698Framing.MeterAddressOi => "123456789012",
        _ => "0"
    };

    protected void AddLocalPoint(int oi, string name, string value, PointKind kind,
        bool autoChange = false, double min = 0, double max = 100, double amplitude = 1)
    {
        var point = new PointItem
        {
            IoA = oi,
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
        lock (Gate) _points[oi] = point;
        PointChanged?.Invoke(this, Clone(point));
    }

    protected void ApplyPoint(PointItem point)
    {
        lock (Gate) _points[point.IoA] = Clone(point);
        PointChanged?.Invoke(this, Clone(point));
    }

    protected PointItem? FindPoint(int oi)
    {
        lock (Gate) return _points.TryGetValue(oi, out var p) ? Clone(p) : null;
    }

    protected bool RemoveLocalPoint(int oi)
    {
        bool removed;
        lock (Gate)
        {
            removed = _points.Remove(oi);
            _simTick.Remove(oi);
            _simPhase.Remove(oi);
        }
        if (removed) PointRemoved?.Invoke(this, oi);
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

    protected void SetLocalValue(int oi, string value)
    {
        var p = FindPoint(oi);
        if (p is null) return;
        p.Value = value;
        p.Time = DateTime.Now;
        p.Source = "本地模拟";
        ApplyPoint(p);
    }

    protected void ApplyReadValue(int oi, string value)
    {
        var p = FindPoint(oi) ?? NewPoint(oi);
        p.Value = value;
        p.Good = true;
        p.Time = DateTime.Now;
        p.Source = "DL/T698 主站";
        ApplyPoint(p);
    }

    private static PointItem NewPoint(int oi) => new()
    {
        IoA = oi,
        Name = Dlt698Framing.NameOf(oi),
        Kind = PointKind.Scaled,
        Value = "0",
        Good = true,
        Source = "DL/T698 主站"
    };

    protected void RaiseCommand(int oi, string operation, string value)
    {
        CommandApplied?.Invoke(this, new CommandReceived(oi, operation, value, DateTime.Now));
        Notify($"收到{operation} OI={oi:X4} = {value}");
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
            int decimals = Dlt698Framing.FindObject(p.IoA)?.Decimals ?? 0;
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
