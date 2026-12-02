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

public sealed record MenuGroup(
    string Title, string Code, IReadOnlyList<MenuItem> Items, IReadOnlyList<ParserMenuItem> ParserItems);

/// <summary>主窗口：左侧协议菜单 + 右侧多标签页工作区。</summary>
public partial class MainWindowViewModel : ObservableObject
{
    private WorkspaceTabViewModel? _selectedTab;

    public MainWindowViewModel()
    {
        MenuGroups = new ObservableCollection<MenuGroup>
        {
            Group("IEC 60870-5", "101 / 102 / 103 / 104",
                [("iec101", "101 解析器"), ("iec102", "102 解析器"),
                 ("iec103", "103 解析器"), ("iec104", "104 解析器")],
                "IEC 60870-5", "IEC 60870-5-102", "IEC 60870-5-103"),
            Group("DL/T", "719 / 667 / 645",
                [("dlt645", "645 解析器"), ("dlt667", "667 解析器"), ("dlt719", "719 解析器")],
                "DL/T 719-2000", "DL/T 667-1999", "DL/T645-2007"),
            Group("Modbus", "TCP / RTU",
                [("modbustcp", "TCP 解析器"), ("modbusrtu", "RTU 解析器")],
                "Modbus"),
            Group("裸串口", "RAW SERIAL",
                [("rawserial", "裸串口解析器")],
                "裸串口")
        };

        _allMenuItems = MenuGroups.SelectMany(g => g.Items).ToList();
        _allParserItems = MenuGroups.SelectMany(g => g.ParserItems).ToList();

        // 默认打开主页，避免初始工作区空白
        var home = new HomeViewModel(v => Open(v));
        Tabs.Add(home);
        home.IsActive = true;
        _selectedTab = home;
    }

    /// <summary>把若干协议插件合并成一个左侧菜单分组，保持页面本身仍各自独立。</summary>
    private static MenuGroup Group(string title, string code,
        IReadOnlyList<(string Key, string Label)> parsers, params string[] pluginNames)
    {
        var items = ProtocolCatalog.All
            .Where(p => pluginNames.Contains(p.Name, StringComparer.Ordinal))
            .SelectMany(p => p.Variants)
            .OrderBy(v => MenuOrder(v.Kind))
            .Select(CreateMenuItem)
            .ToList();
        var parserItems = parsers.Select(p => CreateParserMenuItem(p.Key, p.Label)).ToList();
        return new MenuGroup(title, code, items, parserItems);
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

    private static string ProtocolCode(ProtocolKind kind) => kind switch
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

    /// <summary>
    /// 解析器工具项：复用协议卡片样式与自绘图标，副标题标注「报文解析」以区别于会话页。
    /// 按协议族取一个主站变体作为图标来源，保证图标形状与同族协议一致。
    /// </summary>
    private static ParserMenuItem CreateParserMenuItem(string key, string label)
    {
        var kind = key switch
        {
            "iec101" => ProtocolKind.Iec60870_101,
            "iec102" => ProtocolKind.Iec60870_102,
            "iec103" => ProtocolKind.Iec60870_103,
            "iec104" => ProtocolKind.Iec60870_104,
            "dlt645" => ProtocolKind.Dlt645_2007,
            "dlt667" => ProtocolKind.Dlt667,
            "dlt719" => ProtocolKind.Dlt719,
            "modbustcp" => ProtocolKind.ModbusTcp,
            "modbusrtu" => ProtocolKind.ModbusRtu,
            "rawserial" => ProtocolKind.RawSerial,
            _ => ProtocolKind.RawSerial
        };
        var all = ProtocolCatalog.AllVariants().ToList();
        var variant = all.FirstOrDefault(v => v.Kind == kind && v.Role == StationRole.Master)
                      ?? all.FirstOrDefault(v => v.Kind == kind);
        const string accent = "#F59E0B";
        return new ParserMenuItem(
            key, variant, accent, ProtocolCode(kind), "报文解析", accent,
            label, "粘贴报文，逐层查看字段");
    }

    private readonly List<MenuItem> _allMenuItems;
    private readonly List<ParserMenuItem> _allParserItems;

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

        foreach (var item in _allParserItems)
        {
            var tab = Tabs.FirstOrDefault(t => t is ParserViewModel p && p.ProtocolKey == item.Key);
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

    /// <summary>左侧菜单的解析器入口：每个协议单开一个标签页，重复点击直接激活。</summary>
    [RelayCommand]
    private void OpenParser(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return;

        var existing = Tabs.FirstOrDefault(t => t is ParserViewModel p && p.ProtocolKey == key);
        if (existing is not null)
        {
            SelectedTab = existing;
            return;
        }

        var tab = new ParserViewModel(key);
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
