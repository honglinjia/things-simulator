using CommunityToolkit.Mvvm.ComponentModel;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>
/// 标签栏中任意页面的公共基类：协议会话页与主页都继承它，
/// 使主窗口的 Tabs / SelectedTab 可以用统一类型承载。
/// </summary>
public abstract partial class WorkspaceTabViewModel : ObservableObject, IDisposable
{
    private string _statusText = "就绪";

    protected WorkspaceTabViewModel(string title, string subtitle)
    {
        Title = title;
        Subtitle = subtitle;
    }

    public string Title { get; }
    public string DisplayTitle => Title;
    public string Subtitle { get; }

    public virtual bool IsClosable => true;

    /// <summary>标签强调色：主站青、从站紫，主页取默认青。</summary>
    public virtual string TabAccent => "#22D3EE";
    public virtual string TabAccentTint => "#1A3A4A";

    /// <summary>
    /// 该标签对应的协议变体；主页等非协议页为 null。
    /// 菜单「是否已打开 / 是否选中」和标签单开去重都以它为准，避免依赖标题字符串。
    /// </summary>
    public ProtocolVariant? Variant { get; internal set; }

    public string StatusText
    {
        get => _statusText;
        protected set => SetProperty(ref _statusText, value);
    }

    /// <summary>主窗口的工程命令把结果提示写到当前标签页状态栏。</summary>
    public void SetStatus(string text) => StatusText = text;

    /// <summary>是否为当前激活标签（由主窗口在切换时维护，用于自绘标签栏的高亮）。</summary>
    private bool _isActive;
    public bool IsActive
    {
        get => _isActive;
        internal set => SetProperty(ref _isActive, value);
    }

    /// <summary>是否为协议会话页（主页为 false，标签栏据此显示不同的指示样式）。</summary>
    public virtual bool IsSession => true;

    public virtual void Dispose() { }
}
