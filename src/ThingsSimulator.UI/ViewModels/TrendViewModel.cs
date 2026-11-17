using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ThingsSimulator.Core.Models;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>曲线窗口长度的可选项。</summary>
public sealed record WindowOption(string Label, int Seconds);

/// <summary>
/// 单条曲线：一个点位的环形缓冲历史。容量固定，写满后覆盖最旧样本，
/// 因此内存占用与运行时长无关。
/// </summary>
public sealed partial class PointTrendSeries : ObservableObject
{
    /// <summary>每个点位保留的样本数上限（500ms 采样约 20 分钟）。</summary>
    public const int Capacity = 2400;

    private readonly double[] _values = new double[Capacity];
    private readonly long[] _times = new long[Capacity];
    private int _head;
    private int _count;

    public PointTrendSeries(int id, string name, string kindText, string colorHex, IBrush brush, bool isStep)
    {
        Id = id;
        Name = name;
        KindText = kindText;
        ColorHex = colorHex;
        Brush = brush;
        IsStep = isStep;
    }

    public int Id { get; }
    public string Name { get; }
    public string KindText { get; }
    public string ColorHex { get; }
    public IBrush Brush { get; }

    /// <summary>开关量按阶梯线绘制，模拟量按折线绘制。</summary>
    public bool IsStep { get; }

    /// <summary>本帧是否有点位数据（点位被删除后仍保留历史，只是标记为离线）。</summary>
    [ObservableProperty] private bool _isPresent = true;

    /// <summary>离线曲线在图例里淡显。</summary>
    public double RowOpacity => IsPresent ? 1 : 0.42;

    partial void OnIsPresentChanged(bool value) => OnPropertyChanged(nameof(RowOpacity));

    [ObservableProperty] private bool _isVisible = true;

    [ObservableProperty] private string _latestText = "—";

    [ObservableProperty] private double _latest;

    public int Count => _count;

    public void Push(long ticks, double value)
    {
        _values[_head] = value;
        _times[_head] = ticks;
        _head = (_head + 1) % Capacity;
        if (_count < Capacity) _count++;
        Latest = value;
    }

    /// <summary>按时间升序取第 index 个样本（0 = 最旧）。</summary>
    public (long Ticks, double Value) At(int index)
    {
        var i = (_head - _count + index + Capacity) % Capacity;
        return (_times[i], _values[i]);
    }

    public void Reset()
    {
        _head = 0;
        _count = 0;
        LatestText = "—";
    }
}

/// <summary>
/// 实时点表曲线：按固定节拍采样点位快照，写入各点位的环形缓冲，
/// 并与自绘控件 <c>TrendChart</c> 通过 <see cref="Changed"/> 事件联动。
/// </summary>
public sealed partial class TrendViewModel : ObservableObject, IDisposable
{
    private readonly Func<IReadOnlyList<PointItem>> _source;
    private readonly Dictionary<int, PointTrendSeries> _map = new();
    private readonly DispatcherTimer _timer;
    private readonly HashSet<int> _seen = new();
    private bool _disposed;
    private int _frames;

    /// <summary>曲线条数上限：防止对端发来大量随机 IOA 时图例无限膨胀。</summary>
    private const int MaxSeries = 200;

    public TrendViewModel(Func<IReadOnlyList<PointItem>> source, int intervalMs = 500)
    {
        _source = source;
        _selectedWindow = WindowOptions[1];

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(intervalMs) };
        _timer.Tick += (_, _) => Sample();
        _timer.Start();
    }

    public ObservableCollection<PointTrendSeries> Series { get; } = new();

    public IReadOnlyList<WindowOption> WindowOptions { get; } = new[]
    {
        new WindowOption("1 分钟", 60),
        new WindowOption("2 分钟", 120),
        new WindowOption("5 分钟", 300),
        new WindowOption("10 分钟", 600)
    };

    [ObservableProperty] private WindowOption _selectedWindow;

    /// <summary>归一化：每条曲线各自映射到 [最小,最大]，便于同时观察多条量纲不同的曲线。</summary>
    [ObservableProperty] private bool _normalized = true;

    /// <summary>
    /// 锯齿（阶梯）绘制：每个采样值保持到下一个采样点，再以垂直跳变衔接。
    /// 点表值本来就是「保持型」的，阶跃比直线插值更贴近真实采集形态。
    /// </summary>
    [ObservableProperty] private bool _sawtooth = true;

    [ObservableProperty] private bool _isPaused;

    [ObservableProperty] private PointTrendSeries? _selectedSeries;

    [ObservableProperty] private string _summaryText = "等待采样";

    [ObservableProperty] private bool _hasSeries;

    public int WindowSeconds => SelectedWindow.Seconds;

    public string PauseText => IsPaused ? "继续" : "暂停";

    public string NormalizedHint => Normalized ? "每条曲线按自身量程铺满" : "所有曲线共用一条数值轴";

    public string SawtoothHint => Sawtooth
        ? "每个采样值保持到下一采样点，再垂直跳变（阶梯 / 锯齿）"
        : "采样点之间用直线连接";

    /// <summary>采样一次或视图参数变化时触发，驱动曲线重绘。</summary>
    public event EventHandler? Changed;

    private void Sample()
    {
        if (_disposed || IsPaused) return;

        IReadOnlyList<PointItem> points;
        try { points = _source(); }
        catch (Exception) { return; }

        long now = Environment.TickCount64;
        _seen.Clear();

        for (int i = 0; i < points.Count; i++)
        {
            var point = points[i];
            _seen.Add(point.IoA);

            if (!_map.TryGetValue(point.IoA, out var series))
            {
                if (_map.Count >= MaxSeries) continue;
                series = CreateSeries(point);
                _map[point.IoA] = series;
                Series.Add(series);
                HasSeries = true;
            }

            series.IsPresent = true;
            series.Push(now, ToNumber(point));
            series.LatestText = point.Value;
        }

        foreach (var series in Series) series.IsPresent = _seen.Contains(series.Id);

        _frames++;
        UpdateSummary();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private PointTrendSeries CreateSeries(PointItem point)
    {
        var (hex, brush) = MakeColor(_map.Count);
        var step = point.Kind is PointKind.Boolean or PointKind.Double;
        return new PointTrendSeries(point.IoA, point.Name, point.Kind.Display(), hex, brush, step);
    }

    private void UpdateSummary()
    {
        var visible = 0;
        foreach (var s in Series) if (s.IsVisible) visible++;
        SummaryText = $"{Series.Count} 点 · {visible} 条可见 · {WindowSeconds}s 窗口 · {_frames} 帧";
    }

    private void RaiseChanged()
    {
        UpdateSummary();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // ==================== 命令 ====================

    [RelayCommand]
    private void TogglePause()
    {
        IsPaused = !IsPaused;
        OnPropertyChanged(nameof(PauseText));
    }

    [RelayCommand]
    private void Clear()
    {
        foreach (var s in Series) s.Reset();
        _frames = 0;
        RaiseChanged();
    }

    [RelayCommand]
    private void ShowAll()
    {
        foreach (var s in Series) s.IsVisible = true;
        RaiseChanged();
    }

    [RelayCommand]
    private void HideAll()
    {
        foreach (var s in Series) s.IsVisible = false;
        RaiseChanged();
    }

    /// <summary>只看某一条：双击图例项时调用。</summary>
    [RelayCommand]
    private void Isolate(PointTrendSeries? series)
    {
        if (series is null) return;

        var alreadyIsolated = series.IsVisible && Series.Count(s => s.IsVisible) == 1;
        foreach (var s in Series) s.IsVisible = !alreadyIsolated && ReferenceEquals(s, series);
        SelectedSeries = alreadyIsolated ? null : series;
        RaiseChanged();
    }

    partial void OnNormalizedChanged(bool value)
    {
        OnPropertyChanged(nameof(NormalizedHint));
        RaiseChanged();
    }

    partial void OnSawtoothChanged(bool value)
    {
        OnPropertyChanged(nameof(SawtoothHint));
        RaiseChanged();
    }

    partial void OnSelectedWindowChanged(WindowOption value) => RaiseChanged();

    partial void OnSelectedSeriesChanged(PointTrendSeries? value) => RaiseChanged();

    // ==================== 数值换算 ====================

    /// <summary>把点位显示值换算成曲线纵坐标。</summary>
    public static double ToNumber(PointItem point)
    {
        switch (point.Kind)
        {
            case PointKind.Boolean:
                return point.Value switch { "合" => 1, "分" => 0, "1" => 1, "0" => 0, _ => Parse(point.Value) };
            case PointKind.Double:
                return point.Value switch { "合" => 1, "分" => 0, "中间" => 0.5, "不定" => 0.5, _ => Parse(point.Value) };
            default:
                return Parse(point.Value);
        }
    }

    private static double Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;

        var span = text.AsSpan().Trim();
        if (span.Length > 2 && span[0] == '0' && (span[1] == 'x' || span[1] == 'X'))
            return long.TryParse(span[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex) ? hex : 0;

        return double.TryParse(span, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0;
    }

    // ==================== 配色 ====================

    private static readonly string[] Palette =
    {
        "#22D3EE", "#A78BFA", "#34D399", "#FBBF24", "#F472B6", "#60A5FA",
        "#FB923C", "#4ADE80", "#E879F9", "#38BDF8", "#FACC15", "#2DD4BF"
    };

    /// <summary>前 12 条用手工调过的色板，之后按黄金角生成，保证相邻曲线色相差异明显。</summary>
    private static (string Hex, IBrush Brush) MakeColor(int index)
    {
        string hex;
        if (index < Palette.Length)
        {
            hex = Palette[index];
        }
        else
        {
            var hue = index * 137.508 % 360.0;
            var (r, g, b) = HslToRgb(hue, 0.62, 0.60);
            hex = $"#{r:X2}{g:X2}{b:X2}";
        }

        return (hex, new SolidColorBrush(Color.Parse(hex)));
    }

    private static (byte R, byte G, byte B) HslToRgb(double hue, double saturation, double lightness)
    {
        var c = (1 - Math.Abs(2 * lightness - 1)) * saturation;
        var h = hue / 60.0;
        var x = c * (1 - Math.Abs(h % 2 - 1));
        var (r1, g1, b1) = h switch
        {
            < 1 => (c, x, 0.0),
            < 2 => (x, c, 0.0),
            < 3 => (0.0, c, x),
            < 4 => (0.0, x, c),
            < 5 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };
        var m = lightness - c / 2;
        return ((byte)Math.Round((r1 + m) * 255), (byte)Math.Round((g1 + m) * 255), (byte)Math.Round((b1 + m) * 255));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        Changed = null;
    }
}
