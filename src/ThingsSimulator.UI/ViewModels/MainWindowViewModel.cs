using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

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

/// <summary>左侧菜单项：协议解析器工具，不创建通信会话。字段与菜单项一致以复用同一套卡片样式。</summary>
public sealed partial class ParserMenuItem : ObservableObject
{
    public ParserMenuItem(string key, ProtocolVariant? variant, string badgeColor, string protocol,
        string roleLabel, string roleColor, string title, string subtitle)
    {
        Key = key;
        Variant = variant;
        BadgeColor = badgeColor;
        Protocol = protocol;
        RoleLabel = roleLabel;
        RoleColor = roleColor;
        Title = title;
        Subtitle = subtitle;
    }

    public string Key { get; }
    public ProtocolVariant? Variant { get; }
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
                "IEC 60870-5-101", "IEC 60870-5-102", "IEC 60870-5-103", "IEC 60870-5-104"),
            Group("DL/T", "645 / 667 / 698 / 719",
                "DL/T 719-2000", "DL/T 667-1999", "DL/T 698.45", "DL/T645-2007"),
            Group("Modbus", "TCP / RTU", "Modbus"),
            Group("裸串口", "RAW SERIAL", "裸串口")
        };

        // 报文解析器作为独立工具菜单：一个入口，页面内可切换协议
        ParserEntry = new ParserMenuItem("iec101", null, "#F59E0B", "TOOL", "报文解析", "#F59E0B",
            "报文解析器", "粘贴报文，逐层查看字段");
        SequenceEntry = new ParserMenuItem("iec104", null, "#22D3EE", "TOOL", "协议时序图", "#22D3EE",
            "时序图", "主站/从站分阶段问答");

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
        ProtocolKind.Dlt698_45 => 698,
        ProtocolKind.Dlt719 => 719,
        _ => 1000
    };

    private static string ProtocolCode(ProtocolKind kind) => kind switch
    {
        ProtocolKind.Iec60870_104 => "104",
        ProtocolKind.Iec60870_101 => "101",
        ProtocolKind.Iec60870_102 => "102",
        ProtocolKind.Iec60870_103 => "103",
        ProtocolKind.Dlt719 => "719",
        ProtocolKind.Dlt667 => "667",
        ProtocolKind.Dlt698_45 => "698",
        ProtocolKind.ModbusTcp => "MB-TCP",
        ProtocolKind.ModbusRtu => "MB-RTU",
        ProtocolKind.RawSerial => "UART",
        ProtocolKind.Dlt645_2007 => "645",
        _ => kind.ToString()
    };

    private static MenuItem CreateMenuItem(ProtocolVariant v)
    {
        bool isMaster = v.Role == StationRole.Master;
        return new MenuItem(
            v,
            isMaster ? "#22D3EE" : "#A78BFA",
            ProtocolCode(v.Kind),
            isMaster ? "主站" : "从站",
            isMaster ? "#22D3EE" : "#A78BFA",
            v.Title,
            v.Subtitle);
    }

    private readonly List<MenuItem> _allMenuItems;

    public ObservableCollection<MenuGroup> MenuGroups { get; }

    /// <summary>独立的报文解析器工具入口，页面内可切换协议。</summary>
    public ParserMenuItem ParserEntry { get; }

    /// <summary>独立的协议时序图工具入口，页面内可切换协议。</summary>
    public ParserMenuItem SequenceEntry { get; }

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

        var parserTab = Tabs.FirstOrDefault(t => t is ParserViewModel);
        ParserEntry.IsOpen = parserTab is not null;
        ParserEntry.IsSelected = parserTab is not null && parserTab == SelectedTab;

        var sequenceTab = Tabs.FirstOrDefault(t => t is SequenceViewModel);
        SequenceEntry.IsOpen = sequenceTab is not null;
        SequenceEntry.IsSelected = sequenceTab is not null && sequenceTab == SelectedTab;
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

    /// <summary>左侧独立的解析器入口：全局只开一个标签，重复点击直接激活；页面内可切换协议。</summary>
    [RelayCommand]
    private void OpenParser()
    {
        var existing = Tabs.FirstOrDefault(t => t is ParserViewModel);
        if (existing is not null)
        {
            SelectedTab = existing;
            SyncMenuStates();
            return;
        }

        var tab = new ParserViewModel("iec101");
        Tabs.Add(tab);
        SelectedTab = tab;
        SyncMenuStates();
    }

    /// <summary>左侧独立的时序图入口：全局只开一个标签，重复点击直接激活；默认展示 104 完整流程。</summary>
    [RelayCommand]
    private void OpenSequence()
    {
        var existing = Tabs.FirstOrDefault(t => t is SequenceViewModel);
        if (existing is not null)
        {
            SelectedTab = existing;
            SyncMenuStates();
            return;
        }

        var tab = new SequenceViewModel("iec104");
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
