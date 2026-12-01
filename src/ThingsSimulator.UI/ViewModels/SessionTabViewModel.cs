using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>所有协议标签页的公共基类：会话生命周期、点位同步、报文日志。</summary>
public abstract partial class SessionTabViewModel : WorkspaceTabViewModel
{
    private readonly IProtocolSession _session;
    private LinkState _state;
    private PointItem? _selectedPoint;
    private TrendViewModel? _trend;
    private bool _isTrendView;

    protected SessionTabViewModel(IProtocolSession session, string title, string subtitle)
        : base(title, subtitle)
    {
        _session = session;
        _state = session.State;

        session.StateChanged += OnStateChanged;
        session.PointChanged += OnPointChanged;
        session.PointRemoved += OnPointRemoved;
        session.PointsCleared += OnPointsCleared;
        session.FrameLogged += OnFrameLogged;
        session.Notification += OnNotification;

        foreach (var point in session.Points) Points.Add(point);

        Frames.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasFrames));
        Events.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasEvents));
    }

    protected IProtocolSession Session => _session;
    protected Iec60870Config IecCfg => (Iec60870Config)_session.Config;

    public ObservableCollection<PointItem> Points { get; } = new();
    public ObservableCollection<FrameLog> Frames { get; } = new();
    public ObservableCollection<string> Events { get; } = new();

    /// <summary>报文区是否已有内容：无内容时界面展示占位提示，避免大片空黑区。</summary>
    public bool HasFrames => Frames.Count > 0;

    /// <summary>事件区是否已有内容。</summary>
    public bool HasEvents => Events.Count > 0;

    /// <summary>
    /// 实时曲线。首次访问才创建（只有主站页面绑定了它），
    /// 因此从站标签页不会有采样计时器在跑。
    /// </summary>
    public TrendViewModel Trend => _trend ??= new TrendViewModel(() => Points);

    /// <summary>页内视图：false = 运行监视，true = 实时曲线。</summary>
    public bool IsTrendView => _isTrendView;

    public bool IsLiveView => !_isTrendView;

    [RelayCommand]
    private void ShowLive() => SwitchView(false);

    [RelayCommand]
    private void ShowTrend() => SwitchView(true);

    private void SwitchView(bool trend)
    {
        if (_isTrendView == trend) return;
        _isTrendView = trend;
        OnPropertyChanged(nameof(IsTrendView));
        OnPropertyChanged(nameof(IsLiveView));
    }

    /// <summary>主站取青、从站取紫，标签栏与徽标统一用这个色。</summary>
    public override string TabAccent => _session.Config.Role == StationRole.Master ? "#22D3EE" : "#A78BFA";

    public override string TabAccentTint => _session.Config.Role == StationRole.Master ? "#1A3A4A" : "#241F45";

    public LinkState State
    {
        get => _state;
        private set
        {
            if (!SetProperty(ref _state, value)) return;
            OnPropertyChanged(nameof(CanStart));
            OnPropertyChanged(nameof(CanStop));
            StartCommand.NotifyCanExecuteChanged();
            StopCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>离线/故障时可启动；启动中与在线时不允许重复启动。</summary>
    public bool CanStart => State is LinkState.Offline or LinkState.Fault;

    /// <summary>启动中与在线时允许停止；离线/故障时停止无意义。</summary>
    public bool CanStop => State is LinkState.Starting or LinkState.Online;

    public PointItem? SelectedPoint
    {
        get => _selectedPoint;
        set => SetProperty(ref _selectedPoint, value);
    }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        ApplyConfig();
        try { await _session.StartAsync(); }
        catch (Exception ex) { StatusText = $"启动异常：{ex.Message}"; }
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private async Task StopAsync()
    {
        try { await _session.StopAsync(); StatusText = "已停止"; }
        catch (Exception ex) { StatusText = $"停止异常：{ex.Message}"; }
    }

    /// <summary>把界面上的配置写回会话配置（启动前调用）。</summary>
    protected virtual void ApplyConfig() { }

    protected void Report(string message) => StatusText = message;

    private void OnStateChanged(object? sender, LinkState state) =>
        Dispatcher.UIThread.Post(() => { State = state; StatusText = state.ToString(); });

    private void OnPointChanged(object? sender, PointItem point) =>
        Dispatcher.UIThread.Post(() =>
        {
            var index = -1;
            for (int i = 0; i < Points.Count; i++)
            {
                if (Points[i].IoA == point.IoA) { index = i; break; }
            }
            if (index >= 0) Points[index] = point;
            else Points.Add(point);
        });

    private void OnPointRemoved(object? sender, int ioa) =>
        Dispatcher.UIThread.Post(() =>
        {
            for (int i = 0; i < Points.Count; i++)
            {
                if (Points[i].IoA == ioa)
                {
                    if (ReferenceEquals(SelectedPoint, Points[i])) SelectedPoint = null;
                    Points.RemoveAt(i);
                    break;
                }
            }
        });

    private void OnPointsCleared(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            SelectedPoint = null;
            Points.Clear();
        });

    private void OnFrameLogged(object? sender, FrameLog log) =>
        Dispatcher.UIThread.Post(() =>
        {
            Frames.Insert(0, log);
            while (Frames.Count > 500) Frames.RemoveAt(Frames.Count - 1);
        });

    private void OnNotification(object? sender, string message) =>
        Dispatcher.UIThread.Post(() =>
        {
            StatusText = message;
            Events.Insert(0, $"[{DateTime.Now:HH:mm:ss}] {message}");
            while (Events.Count > 200) Events.RemoveAt(Events.Count - 1);
        });

    public override void Dispose()
    {
        _session.StateChanged -= OnStateChanged;
        _session.PointChanged -= OnPointChanged;
        _session.PointRemoved -= OnPointRemoved;
        _session.PointsCleared -= OnPointsCleared;
        _session.FrameLogged -= OnFrameLogged;
        _session.Notification -= OnNotification;
        _trend?.Dispose();
        _session.Dispose();
    }
}
