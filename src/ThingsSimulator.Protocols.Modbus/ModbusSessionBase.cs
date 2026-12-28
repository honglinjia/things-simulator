using NModbus;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.Modbus;

/// <summary>
/// Modbus 主/从站公共部分：点位四区映射、模拟、事件、日志。
/// 地址约定：PointItem.IoA 即 Modbus 数据地址（0-65535）。
/// 区映射由 Kind 决定：Boolean=线圈，Double=离散输入，
/// Normalized/Scaled/Float/Step=保持寄存器，IntegratedTotal=输入寄存器。
/// </summary>
public abstract class ModbusSessionBase : IProtocolSession
{
    protected readonly object Gate = new();
    private readonly Dictionary<int, PointItem> _points = new();
    private readonly Dictionary<int, long> _simTick = new();
    private readonly Dictionary<int, double> _simPhase = new();
    private readonly Random _rnd = new(20261116);
    private LinkState _state = LinkState.Offline;

    protected ModbusSessionBase(SessionConfig config)
    {
        Config = config;
        SeedDefaultPoints();
    }

    public string Id => Config.Id;
    public SessionConfig Config { get; }
    public ModbusConfig Cfg => (ModbusConfig)Config;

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

    /// <summary>主站写入触发（由从站引擎的数据区回调），供从站会话转成 CommandReceived。</summary>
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

    protected void Log(FrameDirection direction, string text, byte[]? bytes = null)
    {
        var hex = bytes is null ? string.Empty : $"[{ModbusFraming.Hex(bytes)}]";
        FrameLogged?.Invoke(this, new FrameLog(DateTime.Now, direction, text, hex));
    }

    // ---------------------------------------------------------------- 点位管理

    private void SeedDefaultPoints()
    {
        // 8 线圈(0-7) + 4 离散输入(100-103) + 4 保持寄存器(200-203) + 2 输入寄存器(300-301)
        for (int i = 0; i < 8; i++)
            AddLocalPoint(i, $"线圈 QF{i + 1}", i % 3 == 0 ? "合" : "分", PointKind.Boolean, true);
        for (int i = 0; i < 4; i++)
            AddLocalPoint(100 + i, $"离散输入 DI{i + 1}", i % 2 == 0 ? "合" : "分", PointKind.Double, true);
        for (int i = 0; i < 4; i++)
            AddLocalPoint(200 + i, $"保持寄存器 HR{i + 1}", (i * 100 + 25).ToString(), PointKind.Scaled, true);
        for (int i = 0; i < 2; i++)
            AddLocalPoint(300 + i, $"输入寄存器 IR{i + 1}", (i * 50 + 10).ToString(), PointKind.IntegratedTotal, true);
    }

    public static MbArea AreaOf(PointKind kind) => kind switch
    {
        PointKind.Boolean => MbArea.Coil,
        PointKind.Double => MbArea.DiscreteInput,
        PointKind.IntegratedTotal => MbArea.InputRegister,
        _ => MbArea.HoldingRegister
    };

    protected void AddLocalPoint(int addr, string name, string value, PointKind kind, bool autoChange = false)
    {
        var point = new PointItem
        {
            IoA = addr,
            Name = name,
            Value = value,
            Kind = kind,
            Good = true,
            Time = DateTime.Now,
            Source = "本地模拟",
            AutoChange = autoChange,
            Mode = ChangeMode.Toggle,
            PeriodMs = 2000 + (addr % 5) * 600,
            Min = 0,
            Max = 500
        };
        lock (Gate) _points[addr] = point;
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

    protected PointItem? FindPoint(int addr)
    {
        lock (Gate) return _points.TryGetValue(addr, out var p) ? Clone(p) : null;
    }

    protected bool RemoveLocalPoint(int addr)
    {
        bool removed;
        lock (Gate)
        {
            removed = _points.Remove(addr);
            _simTick.Remove(addr);
            _simPhase.Remove(addr);
        }
        if (removed) PointRemoved?.Invoke(this, addr);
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

    protected void SetLocalValue(int addr, string value)
    {
        var p = FindPoint(addr);
        if (p is null) return;
        p.Value = value;
        p.Time = DateTime.Now;
        ApplyPoint(p);
    }

    protected static bool IsOnValue(string value) =>
        value.Trim() is "1" or "ON" or "on" or "On" or "合" or "TRUE" or "true";

    // ---------------------------------------------------------------- 四区读写（NModbus 从站数据区回调）

    /// <summary>读点位：未定义地址默认按 0/false 返回；开启 UndefinedAddressException 时回标准异常 02。</summary>
    internal bool[] ReadAreaBits(MbArea area, int start, int quantity)
    {
        lock (Gate)
        {
            var result = new bool[quantity];
            for (int i = 0; i < quantity; i++)
            {
                if (_points.TryGetValue(start + i, out var p) && AreaOf(p.Kind) == area)
                    result[i] = IsOnValue(p.Value);
                else if (Cfg.UndefinedAddressException)
                    throw new InvalidModbusRequestException(0x02);
            }
            return result;
        }
    }

    /// <summary>
    /// 读寄存器：按数据类型的寄存器跨度分组，把点位工程值编码为原始寄存器返回。
    /// 未定义地址默认按 0 返回；开启 UndefinedAddressException 时回标准异常 02。
    /// </summary>
    internal ushort[] ReadAreaRegisters(MbArea area, int start, int quantity)
    {
        int words = ModbusCodec.WordsPerElement(Cfg.DataType);
        var result = new ushort[quantity];
        lock (Gate)
        {
            for (int i = 0; i + words <= quantity; i += words)
            {
                int addr = start + i;
                if (_points.TryGetValue(addr, out var p) && AreaOf(p.Kind) == area)
                {
                    double engineering = ModbusCodec.TryParseEngineering(p.Value, out var v) ? v : 0;
                    var regs = ModbusCodec.Encode(Cfg.DataType, Cfg.ByteOrder, engineering, Cfg.Scale, Cfg.Offset);
                    regs.CopyTo(result, i);
                }
                else if (Cfg.UndefinedAddressException)
                    throw new InvalidModbusRequestException(0x02);
            }
            // 非对齐读取导致尾部不足一个完整元素：按非法数据地址处理
            if (quantity % words != 0 && Cfg.UndefinedAddressException)
                throw new InvalidModbusRequestException(0x02);
        }
        return result;
    }

    internal void WriteAreaBits(MbArea area, int start, bool[] values)
    {
        var items = values.Select((v, i) => (start + i, v ? "合" : "分"));
        var updated = WriteArea(area, items);
        if (updated.Count > 0)
            RaiseCommand(start, updated.Count == 1 ? "写单线圈" : "写多线圈",
                string.Join(",", values.Select(v => v ? "合" : "分")));
    }

    internal void WriteAreaRegisters(MbArea area, int start, ushort[] values)
    {
        int words = ModbusCodec.WordsPerElement(Cfg.DataType);
        if (values.Length % words != 0)
            throw new InvalidModbusRequestException(0x03);

        var items = new List<(int addr, string value)>(values.Length / words);
        for (int i = 0; i < values.Length; i += words)
        {
            double raw = ModbusCodec.DecodeRaw(Cfg.DataType, Cfg.ByteOrder, values, i);
            double engineering = ModbusCodec.ToEngineering(raw, Cfg.Scale, Cfg.Offset);
            items.Add((start + i, ModbusCodec.FormatEngineering(engineering, Cfg)));
        }

        var updated = WriteArea(area, items);
        if (updated.Count > 0)
            RaiseCommand(start, updated.Count == 1 ? "写单寄存器" : "写多寄存器",
                string.Join(",", updated.Select(p => p.Value)));
    }

    /// <summary>按区域写入点位；地址不存在或类型不匹配时抛 02 非法数据地址，由 NModbus 生成异常应答。</summary>
    private List<PointItem> WriteArea(MbArea area, IEnumerable<(int addr, string value)> items)
    {
        var updated = new List<PointItem>();
        lock (Gate)
        {
            foreach (var (addr, value) in items)
            {
                if (!_points.TryGetValue(addr, out var point) || AreaOf(point.Kind) != area)
                    throw new InvalidModbusRequestException(0x02);

                var clone = Clone(point);
                clone.Value = value;
                clone.Time = DateTime.Now;
                clone.Source = "Modbus 主站";
                _points[addr] = clone;
                updated.Add(clone);
            }
        }

        foreach (var p in updated) PointChanged?.Invoke(this, Clone(p));
        return updated;
    }

    protected void RaiseCommand(int address, string operation, string value)
    {
        CommandApplied?.Invoke(this, new CommandReceived(address, operation, value, DateTime.Now));
        Notify($"收到{operation} 地址={address} = {value}");
    }

    // ---------------------------------------------------------------- 模拟

    protected IReadOnlyList<PointItem> SimulateTick()
    {
        var changed = new List<PointItem>();
        if (!Cfg.SimEnabled) return changed;
        foreach (var p in Points.Where(x => x.AutoChange).ToList())
        {
            _simTick.TryGetValue(p.IoA, out var tick);
            tick++;
            _simTick[p.IoA] = tick;
            var span = Math.Max(1, (int)Math.Round(p.PeriodMs / (double)Math.Max(1, Cfg.TickMs)));
            if (tick % span != 0) continue;

            _simPhase.TryGetValue(p.IoA, out var phase);
            string newValue;
            if (AreaOf(p.Kind) is MbArea.Coil or MbArea.DiscreteInput)
                newValue = IsOnValue(p.Value) ? "分" : "合";
            else
            {
                phase += 1;
                if (phase > 20) phase = 0;
                var v = p.Min + (p.Max - p.Min) * (0.5 + 0.5 * Math.Sin(phase / 3.0));
                newValue = ((int)v).ToString();
            }
            _simPhase[p.IoA] = phase;
            var updated = Clone(p);
            updated.Value = newValue;
            updated.Time = DateTime.Now;
            ApplyPoint(updated);
            changed.Add(updated);
        }
        return changed;
    }

    // ---------------------------------------------------------------- 工具

    protected static PointItem Clone(PointItem p) => new()
    {
        IoA = p.IoA, Name = p.Name, Kind = p.Kind, Value = p.Value, Good = p.Good,
        Time = p.Time, Source = p.Source, Group = p.Group, AutoChange = p.AutoChange,
        Mode = p.Mode, PeriodMs = p.PeriodMs, Min = p.Min, Max = p.Max, Amplitude = p.Amplitude
    };
}
