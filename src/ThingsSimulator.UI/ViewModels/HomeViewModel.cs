using CommunityToolkit.Mvvm.Input;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Core.Services;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>主页统计卡数据。</summary>
public sealed record HomeStat(string Value, string Label, string Color);

/// <summary>主页协议卡中的一个可打开页面入口。</summary>
public sealed class HomeLaunchItem
{
    public HomeLaunchItem(ProtocolVariant variant, string glyph, string color, string roleLabel)
    {
        Variant = variant;
        Glyph = glyph;
        Color = color;
        RoleLabel = roleLabel;
    }

    public ProtocolVariant Variant { get; }
    public string Glyph { get; }
    public string Color { get; }
    public string RoleLabel { get; }
    public string Title => Variant.Title;
    public string Subtitle => Variant.Subtitle;
}

/// <summary>主页协议概览卡。</summary>
public sealed class HomeProtocolCard
{
    public HomeProtocolCard(string name, string code, string glyph, string color, string description)
    {
        Name = name;
        Code = code;
        Glyph = glyph;
        Color = color;
        Description = description;
    }

    public string Name { get; }
    public string Code { get; }
    public string Glyph { get; }
    public string Color { get; }
    public string Description { get; }
    public List<HomeLaunchItem> Pages { get; } = new();
}

/// <summary>
/// 主页：协议概览、运行统计与快速入口。所有数据取自 ProtocolCatalog / PointTableFactory，
/// 与左侧菜单保持同源；点击入口通过注入回调打开对应协议标签页。
/// </summary>
public partial class HomeViewModel : WorkspaceTabViewModel
{
    private readonly Action<ProtocolVariant> _open;

    public HomeViewModel(Action<ProtocolVariant> open) : base("主页", "协议模拟器概览")
    {
        _open = open;

        Stats = new[]
        {
            new HomeStat(ProtocolCatalog.All.Count.ToString(), "协议族", "#22D3EE"),
            new HomeStat(ProtocolCatalog.AllVariants().Count().ToString(), "独立页面", "#A78BFA"),
            new HomeStat(PointTableFactory.CreateDefault().Count.ToString(), "内置点位", "#34D399"),
            new HomeStat("2", "主从模式", "#FBBF24")
        };

        ProtocolCards = ProtocolCatalog.All.Select(BuildCard).ToList();
        QuickStarts = ProtocolCatalog.AllVariants().Select(v =>
        {
            bool isMaster = v.Role == StationRole.Master;
            string color = isMaster ? "#22D3EE" : "#A78BFA";
            string glyph = v.Kind switch
            {
                ProtocolKind.Iec60870_104 => "N",
                ProtocolKind.Iec60870_101 => "S",
                ProtocolKind.ModbusTcp or ProtocolKind.ModbusRtu => "M",
                ProtocolKind.RawSerial => "RS",
                _ => "?"
            };
            return new HomeLaunchItem(v, glyph, color, RoleHint(v));
        }).ToList();
    }

    /// <summary>快速入口的第二行说明：用传输/工作方式替代重复的「主站/从站」。</summary>
    private static string RoleHint(ProtocolVariant v) => (v.Kind, v.Role) switch
    {
        (ProtocolKind.Iec60870_104, StationRole.Master) => "TCP · 主动连接",
        (ProtocolKind.Iec60870_104, StationRole.Slave) => "TCP · 监听应答",
        (ProtocolKind.Iec60870_101, StationRole.Master) => "串口/TCP · 主叫",
        (ProtocolKind.Iec60870_101, StationRole.Slave) => "串口/TCP · 被叫",
        (ProtocolKind.ModbusTcp, StationRole.Master) => "MBAP · 周期轮询",
        (ProtocolKind.ModbusTcp, StationRole.Slave) => "MBAP · 标准应答",
        (ProtocolKind.ModbusRtu, StationRole.Master) => "CRC16 · 主动读",
        (ProtocolKind.ModbusRtu, StationRole.Slave) => "CRC16 · 从站应答",
        (ProtocolKind.RawSerial, StationRole.Master) => "文本帧 · 发送",
        (ProtocolKind.RawSerial, StationRole.Slave) => "文本帧 · 回显",
        _ => v.Role == StationRole.Master ? "主站" : "从站"
    };

    private static string CardCode(string name) => name switch
    {
        "Modbus" => "TCP / RTU",
        "裸串口" => "RAW SERIAL",
        _ => "IEC 60870-5"
    };

    private static string CardGlyph(string name) => name switch
    {
        "Modbus" => "M",
        "裸串口" => "RS",
        _ => "N"
    };

    private static string CardColor(string name) => name switch
    {
        "Modbus" => "#A78BFA",
        "裸串口" => "#34D399",
        _ => "#22D3EE"
    };

    private static string CardDescription(string name) => name switch
    {
        "Modbus" => "工业现场总线，TCP / RTU 双传输，标准功能码读写线圈与保持寄存器",
        "裸串口" => "自定义文本帧收发，支持回显与自动应答，用于串口链路联调",
        _ => "电力远动规约，104 网络 / 101 串口，含总召、设点与电度等完整命令集"
    };

    private static HomeProtocolCard BuildCard(IProtocolPlugin plugin)
    {
        var card = new HomeProtocolCard(
            plugin.Name,
            CardCode(plugin.Name),
            CardGlyph(plugin.Name),
            CardColor(plugin.Name),
            CardDescription(plugin.Name));

        foreach (var v in plugin.Variants)
        {
            bool isMaster = v.Role == StationRole.Master;
            string color = isMaster ? "#22D3EE" : "#A78BFA";
            string glyph = v.Kind switch
            {
                ProtocolKind.Iec60870_104 => "N",
                ProtocolKind.Iec60870_101 => "S",
                ProtocolKind.ModbusTcp or ProtocolKind.ModbusRtu => "M",
                ProtocolKind.RawSerial => "RS",
                _ => "?"
            };
            card.Pages.Add(new HomeLaunchItem(v, glyph, color, isMaster ? "主站" : "从站"));        }
        return card;
    }

    public override bool IsClosable => false;
    public override bool IsSession => false;

    public IReadOnlyList<HomeStat> Stats { get; }
    public IReadOnlyList<HomeProtocolCard> ProtocolCards { get; }
    public IReadOnlyList<HomeLaunchItem> QuickStarts { get; }

    /// <summary>Hero 主按钮目标：104 主站。</summary>
    public HomeLaunchItem PrimaryCta => QuickStarts[0];

    /// <summary>Hero 次按钮目标：Modbus TCP 主站。</summary>
    public HomeLaunchItem SecondaryCta =>
        QuickStarts.First(q => q.Variant.Kind == ProtocolKind.ModbusTcp && q.Variant.Role == StationRole.Master);

    [RelayCommand]
    private void OpenPage(ProtocolVariant? variant)
    {
        if (variant is not null) _open(variant);
    }
}
