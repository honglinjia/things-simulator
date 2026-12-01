using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Core.Services;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.UI.Services;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>左侧菜单项：自绘卡片，图标由 <c>ProtocolGlyph</c> 按协议变体绘制。</summary>
public sealed partial class MenuItem : ObservableObject
{
    public MenuItem(
        ProtocolVariant variant, string badgeColor, string protocol, string roleLabel,
        string roleColor, string title, string subtitle)
    {
        Variant = variant;
        BadgeColor = badgeColor;
        Protocol = protocol;
        RoleLabel = roleLabel;
        RoleColor = roleColor;
        Title = title;
        Subtitle = subtitle;
    }

    public ProtocolVariant Variant { get; }
    public string BadgeColor { get; }
    public string Protocol { get; }
    public string RoleLabel { get; }
    public string RoleColor { get; }
    public string Title { get; }
    public string Subtitle { get; }

    private bool _isOpen;
    public bool IsOpen
    {
        get => _isOpen;
        set => SetProperty(ref _isOpen, value);
    }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public sealed record MenuGroup(string Title, string Code, IReadOnlyList<MenuItem> Items);

/// <summary>主窗口：左侧协议菜单 + 右侧多标签页工作区。</summary>
public partial class MainWindowViewModel : ObservableObject
{
    private WorkspaceTabViewModel? _selectedTab;

    public MainWindowViewModel()
    {
        MenuGroups = new ObservableCollection<MenuGroup>
        {
            Group("IEC 60870-5", "101 / 102 / 103 / 104",
                "IEC 60870-5", "IEC 60870-5-102", "IEC 60870-5-103"),
            Group("DL/T", "719 / 667 / 645",
                "DL/T 719-2000", "DL/T 667-1999", "DL/T645-2007"),
            Group("Modbus", "TCP / RTU", "Modbus"),
            Group("裸串口", "RAW SERIAL", "裸串口")
        };

        _allMenuItems = MenuGroups.SelectMany(g => g.Items).ToList();

        // 默认打开主页，避免初始工作区空白
        var home = new HomeViewModel(v => Open(v));
        Tabs.Add(home);
        home.IsActive = true;
        _selectedTab = home;
    }

    /// <summary>把若干协议插件合并成一个左侧菜单分组，保持页面本身仍各自独立。</summary>
    private static MenuGroup Group(string title, string code, params string[] pluginNames)
    {
        var items = ProtocolCatalog.All
            .Where(p => pluginNames.Contains(p.Name, StringComparer.Ordinal))
            .SelectMany(p => p.Variants)
            .OrderBy(v => MenuOrder(v.Kind))
            .Select(CreateMenuItem)
            .ToList();
        return new MenuGroup(title, code, items);
    }

    /// <summary>菜单排序：IEC 按 101 → 102 → 103 → 104，其余按协议号升序。</summary>
    private static int MenuOrder(ProtocolKind kind) => kind switch
    {
        ProtocolKind.Iec60870_101 => 101,
        ProtocolKind.Iec60870_102 => 102,
        ProtocolKind.Iec60870_103 => 103,
        ProtocolKind.Iec60870_104 => 104,
        ProtocolKind.Dlt645_2007 => 645,
        ProtocolKind.Dlt667 => 667,
        ProtocolKind.Dlt719 => 719,
        _ => 1000
    };

    private static MenuItem CreateMenuItem(ProtocolVariant v)
    {
        bool isMaster = v.Role == StationRole.Master;
        string protocol = v.Kind switch
        {
            ProtocolKind.Iec60870_104 => "104",
            ProtocolKind.Iec60870_101 => "101",
            ProtocolKind.Iec60870_102 => "102",
            ProtocolKind.Iec60870_103 => "103",
            ProtocolKind.Dlt719 => "719",
            ProtocolKind.Dlt667 => "667",
            ProtocolKind.ModbusTcp => "MB-TCP",
            ProtocolKind.ModbusRtu => "MB-RTU",
            ProtocolKind.RawSerial => "UART",
            ProtocolKind.Dlt645_2007 => "645",
            _ => v.Kind.ToString()
        };
        return new MenuItem(
            v,
            isMaster ? "#22D3EE" : "#A78BFA",
            protocol,
            isMaster ? "主站" : "从站",
            isMaster ? "#22D3EE" : "#A78BFA",
            v.Title,
            v.Subtitle);
    }

    private readonly List<MenuItem> _allMenuItems;

    public ObservableCollection<MenuGroup> MenuGroups { get; }

    public ObservableCollection<WorkspaceTabViewModel> Tabs { get; } = new();

    public WorkspaceTabViewModel? SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (SetProperty(ref _selectedTab, value))
            {
                foreach (var tab in Tabs) tab.IsActive = ReferenceEquals(tab, value);
                SyncMenuStates();
                OnPropertyChanged(nameof(SelectedSubtitle));
                OnPropertyChanged(nameof(SelectedStatus));
            }
        }
    }

    /// <summary>当前标签的副标题，用于顶部标题栏的上下文提示。</summary>
    public string SelectedSubtitle => SelectedTab?.Subtitle ?? string.Empty;

    public string SelectedStatus => SelectedTab?.StatusText ?? "就绪";

    // ---------------------------------------------------------------- 工程

    private string _projectName = "未命名工程";
    private string? _projectPath;
    private string _projectStatus = "未保存";

    public string ProjectName
    {
        get => _projectName;
        private set
        {
            if (SetProperty(ref _projectName, value)) OnPropertyChanged(nameof(ProjectTitle));
        }
    }

    public string? ProjectPath
    {
        get => _projectPath;
        private set
        {
            if (SetProperty(ref _projectPath, value)) OnPropertyChanged(nameof(ProjectTitle));
        }
    }

    /// <summary>顶栏显示的工程名：未保存过的工程带「未保存」标记。</summary>
    public string ProjectTitle => ProjectPath is null ? $"{ProjectName} · 未保存" : ProjectName;

    public string ProjectStatus
    {
        get => _projectStatus;
        private set => SetProperty(ref _projectStatus, value);
    }

    private void SetProjectStatus(string message)
    {
        ProjectStatus = message;
        SelectedTab?.SetStatus(message);
    }

    /// <summary>收集当前所有会话页的配置与点表快照。</summary>
    private ProjectDocument CaptureDocument()
    {
        var doc = new ProjectDocument
        {
            Name = ProjectName,
            SourcePath = ProjectPath,
            SavedAt = DateTime.Now
        };
        foreach (var tab in Tabs.OfType<SessionTabViewModel>())
        {
            tab.ApplyUiConfig();
            tab.CaptureConfig();
            doc.Sessions.Add(new SessionDocument(tab.Config, tab.IsTrendView));
        }
        return doc;
    }

    private void RestoreDocument(ProjectDocument document)
    {
        foreach (var tab in Tabs.ToList())
        {
            Tabs.Remove(tab);
            tab.Dispose();
        }

        var restored = new List<SessionTabViewModel>();
        foreach (var entry in document.Sessions)
        {
            try
            {
                var plugin = ProtocolCatalog.Find(entry.Config.Protocol);
                var variant = plugin?.Variants.FirstOrDefault(v =>
                    v.Kind == entry.Config.Protocol && v.Role == entry.Config.Role);
                if (plugin is null || variant is null)
                    throw new NotSupportedException($"未注册协议：{entry.Config.Protocol}/{entry.Config.Role}");

                var session = plugin.CreateSession(entry.Config);
                var tab = ViewModelFactory.Create(variant, session);
                tab.RestoreView(entry.TrendView);
                Tabs.Add(tab);
                restored.Add(tab);
            }
            catch (Exception ex)
            {
                // 单个会话损坏不影响其余标签页恢复
                System.Diagnostics.Debug.WriteLine($"恢复会话失败：{ex.Message}");
            }
        }

        var home = new HomeViewModel(v => Open(v));
        Tabs.Insert(0, home);
        SelectedTab = (WorkspaceTabViewModel?)restored.FirstOrDefault() ?? home;
        SyncMenuStates();
    }

    [RelayCommand]
    private void NewProject()
    {
        try
        {
            SaveSnapshot();   // 新建前留一份自动恢复快照，避免误操作丢失
            RestoreDocument(ProjectDocument.CreateNew());
            ProjectPath = null;
            ProjectName = "未命名工程";
            SetProjectStatus("已新建空白工程");
        }
        catch (Exception ex) { SetProjectStatus($"新建失败：{ex.Message}"); }
    }

    [RelayCommand]
    private async Task OpenProject()
    {
        try
        {
            var path = await new FileDialogService().OpenProjectAsync();
            if (path is null) return;
            SaveSnapshot();
            var document = ProjectStore.Load(path);
            RestoreDocument(document);
            ProjectPath = path;
            ProjectName = document.Name;
            SetProjectStatus($"已打开 {Path.GetFileName(path)}（{document.Sessions.Count} 个会话）");
        }
        catch (Exception ex) { SetProjectStatus($"打开失败：{ex.Message}"); }
    }

    [RelayCommand]
    private async Task SaveProject()
    {
        if (ProjectPath is null) { await SaveAsProject(); return; }
        try
        {
            ProjectStore.Save(ProjectPath, CaptureDocument());
            SetProjectStatus($"已保存 {Path.GetFileName(ProjectPath)} · {DateTime.Now:HH:mm:ss}");
        }
        catch (Exception ex) { SetProjectStatus($"保存失败：{ex.Message}"); }
    }

    [RelayCommand]
    private async Task SaveAsProject()
    {
        try
        {
            var path = await new FileDialogService().SaveProjectAsync($"{ProjectName}.tsproj");
            if (path is null) return;
            ProjectStore.Save(path, CaptureDocument());
            ProjectPath = path;
            SetProjectStatus($"已另存为 {Path.GetFileName(path)}");
        }
        catch (Exception ex) { SetProjectStatus($"另存失败：{ex.Message}"); }
    }

    /// <summary>启动时恢复上次会话快照；无快照或快照损坏时保持默认主页。</summary>
    public void RestoreLastSession()
    {
        var document = ProjectStore.TryRestoreAutoSave();
        if (document is null || document.Sessions.Count == 0) return;
        try
        {
            RestoreDocument(document);
            ProjectName = document.Name;
            ProjectPath = document.SourcePath;
            SetProjectStatus("已恢复上次会话");
        }
        catch (Exception ex) { SetProjectStatus($"恢复失败：{ex.Message}"); }
    }

    /// <summary>窗口关闭时写入自动恢复快照。失败不阻断退出。</summary>
    public void SaveSnapshot()
    {
        try { ProjectStore.TryAutoSave(CaptureDocument()); }
        catch { /* 退出路径不弹错 */ }
    }

    /// <summary>自绘标签栏点击：激活指定标签。</summary>
    [RelayCommand]
    private void SelectTab(WorkspaceTabViewModel? tab)
    {
        if (tab is not null && Tabs.Contains(tab)) SelectedTab = tab;
    }

    private void SyncMenuStates()
    {
        foreach (var item in _allMenuItems)
        {
            var tab = Tabs.FirstOrDefault(t => t.Variant == item.Variant);
            item.IsOpen = tab is not null;
            item.IsSelected = tab is not null && tab == SelectedTab;
        }
    }

    /// <summary>主页快速入口使用：与左侧菜单共用同一套单开逻辑。</summary>
    [RelayCommand]
    private void OpenPage(ProtocolVariant? variant) => Open(variant);

    [RelayCommand]
    private void Open(ProtocolVariant? variant)
    {
        if (variant is null) return;

        // 一个菜单项只允许打开一个标签页：已打开则直接激活，不重复创建。
        var existing = Tabs.FirstOrDefault(t => t.Variant == variant);
        if (existing is not null)
        {
            SelectedTab = existing;
            return;
        }

        var plugin = ProtocolCatalog.All.FirstOrDefault(p => p.Variants.Contains(variant));
        if (plugin is null) return;

        var config = plugin.CreateDefaultConfig(variant);
        var session = plugin.CreateSession(config);
        var tab = ViewModelFactory.Create(variant, session);
        Tabs.Add(tab);
        SelectedTab = tab;
        SyncMenuStates();
    }

    [RelayCommand]
    private void CloseTab(WorkspaceTabViewModel? tab)
    {
        if (tab is null || !tab.IsClosable) return;
        int index = Tabs.IndexOf(tab);
        Tabs.Remove(tab);
        tab.Dispose();
        if (SelectedTab == tab)
            SelectedTab = Tabs.Count > 0 ? Tabs[Math.Min(index, Tabs.Count - 1)] : null;
        SyncMenuStates();
    }
}
