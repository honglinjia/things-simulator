using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Threading;
using ThingsSimulator.UI.Services;
using ThingsSimulator.UI.ViewModels;

namespace ThingsSimulator.UI.Views;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _clock;
    private readonly TextBlock? _clockText;

    public MainWindow()
    {
        InitializeComponent();

        // 顶栏走时：给「本地实时」一个可感知的时间锚点，也方便对照报文时间列
        _clockText = this.FindControl<TextBlock>("ClockText");
        UpdateClock();
        _clock = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => UpdateClock());
        _clock.Start();

        Opened += (_, _) =>
        {
            UpdateClock();
            ApplyDarkWindowFrame();
            FileDialogService.Attach(this);
        };
        Closed += (_, _) =>
        {
            _clock.Stop();
            (DataContext as MainWindowViewModel)?.SaveSnapshot();
            FileDialogService.Detach(this);
        };
    }

    private void UpdateClock()
    {
        if (_clockText is not null) _clockText.Text = DateTime.Now.ToString("HH:mm:ss");
    }

    /// <summary>让系统标题栏与深色界面同色：非 Windows 或旧系统调用失败时静默跳过。</summary>
    private void ApplyDarkWindowFrame()
    {
        if (!OperatingSystem.IsWindows()) return;

        try
        {
            var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (handle == IntPtr.Zero) return;

            const int DwmwaUseImmersiveDarkMode = 20;
            const int DwmwaCaptionColor = 35;
            const int DwmwaTextColor = 36;

            int enabled = 1;
            DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int));

            // COLORREF 为 0x00BBGGRR：与主题 #08121F / #E9F2FE 对齐
            int caption = 0x001F1208;
            DwmSetWindowAttribute(handle, DwmwaCaptionColor, ref caption, sizeof(int));

            int text = 0x00FEF2E9;
            DwmSetWindowAttribute(handle, DwmwaTextColor, ref text, sizeof(int));
        }
        catch
        {
            // 忽略：仅影响原生标题栏配色，不影响应用可用性
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
