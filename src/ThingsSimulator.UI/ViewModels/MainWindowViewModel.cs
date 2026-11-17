using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>左侧菜单项：自绘卡片，无外部图标控件依赖。</summary>
public sealed partial class MenuItem : ObservableObject
{
    public MenuItem(
        ProtocolVariant variant,
        string glyph, string badgeColor, string protocol, string roleLabel,
        string roleColor, string title, string subtitle)
    {
        Variant = variant;
        Glyph = glyph;
        BadgeColor = badgeColor;
        Protocol = protocol;
        RoleLabel = roleLabel;
        RoleColor = roleColor;
        Title = title;
        Subtitle = subtitle;
    }

    public ProtocolVariant Variant { get; }
    public string Glyph { get; }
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
        MenuGroups = new ObservableCollection<MenuGroup>(
            ProtocolCatalog.All.Select(plugin => new MenuGroup(
                plugin.Name,
                GroupCode(plugin.Name),
                plugin.Variants.Select(CreateMenuItem).ToList())));

        _allMenuItems = MenuGroups.SelectMany(g => g.Items).ToList();

        // 默认打开主页，避免初始工作区空白
        var home = new HomeViewModel(v => Open(v));
        Tabs.Add(home);
        home.IsActive = true;
        _selectedTab = home;
    }

    private static string GroupCode(string pluginName) => pluginName switch
    {
        "Modbus" => "TCP / RTU",
        "裸串口" => "RAW SERIAL",
        _ => "104 / 101"
    };

    private static MenuItem CreateMenuItem(ProtocolVariant v)
    {
        bool isMaster = v.Role == StationRole.Master;
        // 徽章：104=N，101=S，Modbus=M，裸串口=RS
        string glyph = v.Kind switch
        {
            ProtocolKind.Iec60870_104 => "N",
            ProtocolKind.Iec60870_101 => "S",
            ProtocolKind.ModbusTcp or ProtocolKind.ModbusRtu => "M",
            ProtocolKind.RawSerial => "RS",
            _ => "?"
        };
        string protocol = v.Kind switch
        {
            ProtocolKind.Iec60870_104 => "104",
            ProtocolKind.Iec60870_101 => "101",
            ProtocolKind.ModbusTcp => "MB-TCP",
            ProtocolKind.ModbusRtu => "MB-RTU",
            ProtocolKind.RawSerial => "UART",
            _ => v.Kind.ToString()
        };
        return new MenuItem(
            v,
            glyph,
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
