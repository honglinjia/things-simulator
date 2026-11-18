using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using ScottPlot;
using ThingsSimulator.UI.ViewModels;

namespace ThingsSimulator.UI.Views;

/// <summary>
/// 实时曲线页：用 ScottPlot（<see cref="ScottPlot.Avalonia.AvaPlot"/>）绘制点表全部点位。
/// 视图模型只负责采样，绘图与坐标轴全部交给 ScottPlot。
/// </summary>
public partial class TrendView : UserControl
{
    private static readonly Color FigureColor = Color.FromHex("#060E1A");
    private static readonly Color AxisColor = Color.FromHex("#3E5B7A");
    private static readonly Color GridColor = Color.FromHex("#16293D");
    private static readonly Color TickColor = Color.FromHex("#8098B6");

    /// <summary>模拟量走三次样条，采样点之间自然过渡；开关量仍用阶梯（离散量不该插值）。</summary>
    private static readonly ScottPlot.PathStrategies.CubicSpline SmoothPath = new() { Tension = 0.5 };

    private TrendViewModel? _vm;
    private bool _themed;

    public TrendView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as TrendViewModel);
    }

    private void Attach(TrendViewModel? vm)
    {
        if (_vm is not null) _vm.Changed -= OnTrendChanged;
        _vm = vm;
        if (_vm is not null) _vm.Changed += OnTrendChanged;

        ApplyTheme();
        Redraw();
    }

    private void OnTrendChanged(object? sender, EventArgs e) => Redraw();

    /// <summary>把深色主题套到 ScottPlot 上（只需一次）。</summary>
    private void ApplyTheme()
    {
        if (_themed) return;
        _themed = true;

        var plot = Plot.Plot;
        plot.SetStyle(new PlotStyle
        {
            FigureBackgroundColor = FigureColor,
            DataBackgroundColor = FigureColor,
            AxisColor = AxisColor,
            GridMajorLineColor = GridColor,
            LegendBackgroundColor = FigureColor,
            LegendFontColor = TickColor,
            LegendOutlineColor = AxisColor
        });

        plot.Grid.XAxisStyle.MajorLineStyle.Color = GridColor;
        plot.Grid.YAxisStyle.MajorLineStyle.Color = GridColor;
        plot.DataBorder.Color = AxisColor;
        plot.Legend.IsVisible = false;
        // 固定左边距，保证数值位数变化时坐标轴文字不被裁掉
        plot.Layout.Fixed(new PixelPadding(72, 18, 36, 12));
    }

    private void Redraw()
    {
        var vm = _vm;
        if (vm is null) return;

        var plot = Plot.Plot;
        plot.Clear();

        long now = Environment.TickCount64;
        long windowMs = Math.Max(10, vm.WindowSeconds) * 1000L;
        long from = now - windowMs;

        var visible = new List<PointTrendSeries>();
        foreach (var series in vm.Series)
            if (series.IsVisible && series.Count > 1) visible.Add(series);

        // 历史不足时按实际采集时长铺满，避免一打开只在右侧有一小段
        var oldest = long.MaxValue;
        foreach (var series in visible)
        {
            var first = series.At(0).Ticks;
            if (first < oldest) oldest = first;
        }

        if (oldest != long.MaxValue && oldest > from) from = oldest;

        double spanSec = Math.Max(1.0, (now - from) / 1000.0);
        double xOffset = now / 1000.0;

        double yMin = double.MaxValue, yMax = double.MinValue;
        foreach (var series in visible)
        {
            var (min, max) = RangeInWindow(series, from);
            if (vm.Normalized) { min = 0; max = 100; }
            if (min < yMin) yMin = min;
            if (max > yMax) yMax = max;
        }

        bool normalized = vm.Normalized;
        foreach (var series in visible)
        {
            var (min, max) = RangeInWindow(series, from);
            var xs = new List<double>(series.Count * 2);
            var ys = new List<double>(series.Count * 2);

            double previousY = 0;
            bool started = false;

            for (int i = 0; i < series.Count; i++)
            {
                var (ticks, value) = series.At(i);
                if (ticks < from) continue;

                var x = ticks / 1000.0 - xOffset;
                var y = normalized ? Normalize(value, min, max) : value;

                if (!started)
                {
                    xs.Add(x);
                    ys.Add(y);
                    started = true;
                }
                else if (series.IsStep)
                {
                    // ScottPlot 没有现成阶梯线，补一个拐点即可（水平保持段 + 垂直跳变）
                    xs.Add(x);
                    ys.Add(previousY);
                    xs.Add(x);
                    ys.Add(y);
                }
                else
                {
                    xs.Add(x);
                    ys.Add(y);
                }

                previousY = y;
            }

            if (xs.Count < 2) continue;

            // 末点补到「现在」，曲线一直顶到右边缘，而不是提前半格停住
            if (xs[^1] < 0)
            {
                xs.Add(0);
                ys.Add(previousY);
            }

            var color = Color.FromHex(series.ColorHex);
            var scatter = plot.Add.ScatterLine(xs.ToArray(), ys.ToArray(), color);
            scatter.LineWidth = ReferenceEquals(vm.SelectedSeries, series) ? 2.6f : 1.3f;
            scatter.MarkerSize = 0;
            scatter.LegendText = series.Name;
            if (!series.IsStep) scatter.PathStrategy = SmoothPath;
            if (!series.IsStep) scatter.PathStrategy = SmoothPath;

            if (ReferenceEquals(vm.SelectedSeries, series)) plot.MoveToTop(scatter);
        }

        if (normalized || yMin > yMax || double.IsNaN(yMin) || double.IsNaN(yMax))
        {
            SetPercentTicks(plot);
            // 样条在峰谷会轻微过冲，上下各留 3% 余量，避免曲线被顶边切平
            plot.Axes.SetLimits(-spanSec, 0, -3, 103);
        }
        else
        {
            // 平滑曲线会在峰谷过冲，先留 4% 余量，再把上下限对齐到"整齐"刻度
            var pad = (yMax - yMin) * 0.04;
            yMin -= pad;
            yMax += pad;
            var step = NiceStep((yMax - yMin) / 4);
            var bottom = Math.Floor(yMin / step) * step;
            var top = Math.Ceiling(yMax / step) * step;
            if (top - bottom < step) top = bottom + step;
            SetValueTicks(plot, bottom, top, step);
            plot.Axes.SetLimits(-spanSec, 0, bottom, top);
        }

        SetTimeTicks(plot, spanSec);
        Plot.Refresh();
    }

    /// <summary>横轴可用的「整」时间步长（秒），保证刻度落在整分整秒上而不是 10:27:03。</summary>
    private static readonly double[] TimeStepCandidates =
        [1, 2, 5, 10, 15, 20, 30, 60, 120, 150, 300, 600, 900, 1800, 3600];

    /// <summary>横轴按真实时刻标注：x=0 是「现在」，刻度对齐到整步长，标签为 HH:mm:ss。</summary>
    private void SetTimeTicks(Plot plot, double spanSec)
    {
        // 目标 6 格左右，取够用的最小整步长
        double raw = spanSec / 6.0;
        double stepSec = TimeStepCandidates[^1];
        foreach (var candidate in TimeStepCandidates)
        {
            if (candidate < raw) continue;
            stepSec = candidate;
            break;
        }

        long nowMs = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        long spanMs = (long)Math.Round(spanSec * 1000);
        long stepMs = Math.Max(1, (long)Math.Round(stepSec * 1000));

        var xs = new List<double>();
        var labels = new List<string>();

        // 先找到窗口里最老的那个整步长刻度，再按时间正序（left→right）铺到「最近整步长」
        long newest = nowMs / stepMs * stepMs;
        long oldest = newest;
        while (oldest - stepMs >= nowMs - spanMs) oldest -= stepMs;

        for (long t = oldest; t <= newest; t += stepMs)
        {
            xs.Add((t - nowMs) / 1000.0);
            labels.Add(DateTimeOffset.FromUnixTimeMilliseconds(t).LocalDateTime.ToString("HH:mm:ss",
                CultureInfo.InvariantCulture));
        }

        plot.Axes.Bottom.SetTicks(xs.ToArray(), labels.ToArray());
        plot.Axes.Bottom.TickLabelStyle.ForeColor = TickColor;
        plot.Axes.Left.TickLabelStyle.ForeColor = TickColor;
        plot.Axes.Bottom.TickLabelStyle.FontSize = 11;
        plot.Axes.Left.TickLabelStyle.FontSize = 11;
    }

    private static void SetPercentTicks(Plot plot)
    {
        plot.Axes.Left.SetTicks(
            new double[] { 0, 25, 50, 75, 100 },
            new[] { "0%", "25%", "50%", "75%", "100%" });
    }

    /// <summary>绝对值模式的纵轴：按整齐步长生成刻度。</summary>
    private static void SetValueTicks(Plot plot, double bottom, double top, double step)
    {
        var xs = new List<double>();
        var labels = new List<string>();
        for (var v = bottom; v <= top + step * 0.001 && xs.Count < 12; v += step)
        {
            xs.Add(v);
            labels.Add(FormatAxis(v));
        }

        plot.Axes.Left.SetTicks(xs.ToArray(), labels.ToArray());
    }

    private static double NiceStep(double raw)
    {
        if (raw <= 0 || double.IsNaN(raw) || double.IsInfinity(raw)) return 1;
        var exponent = Math.Floor(Math.Log10(raw));
        var fraction = raw / Math.Pow(10, exponent);
        var nice = fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 5 ? 5 : 10;
        return nice * Math.Pow(10, exponent);
    }

    private static string FormatAxis(double value)
    {
        var abs = Math.Abs(value);
        if (abs >= 100000) return value.ToString("0.0E+0", CultureInfo.InvariantCulture);
        if (abs >= 1000) return value.ToString("#,0", CultureInfo.InvariantCulture);
        if (abs >= 10) return value.ToString("0.#", CultureInfo.InvariantCulture);
        if (abs >= 0.1) return value.ToString("0.##", CultureInfo.InvariantCulture);
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }

    private static double Normalize(double value, double min, double max)
    {
        var span = max - min;
        if (span < 1e-9) return 50;
        return (value - min) / span * 100;
    }

    private static (double Min, double Max) RangeInWindow(PointTrendSeries series, long from)
    {
        double min = double.MaxValue, max = double.MinValue;
        for (int i = 0; i < series.Count; i++)
        {
            var (ticks, value) = series.At(i);
            if (ticks < from) continue;
            if (value < min) min = value;
            if (value > max) max = value;
        }

        return min > max ? (0, 1) : (min, max);
    }

    private void Legend_DoubleTapped(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TrendViewModel vm && vm.SelectedSeries is not null)
            vm.IsolateCommand.Execute(vm.SelectedSeries);
    }
}
