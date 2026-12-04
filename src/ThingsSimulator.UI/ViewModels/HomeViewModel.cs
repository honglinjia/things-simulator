using CommunityToolkit.Mvvm.Input;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Core.Services;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>主页统计卡数据。</summary>
public sealed record HomeStat(string Value, string Label, string Color, string Code);

/// <summary>主页协议卡中的一个可打开页面入口。</summary>
public sealed class HomeLaunchItem
{
    public HomeLaunchItem(ProtocolVariant variant, string color, string roleLabel)
    {
        Variant = variant;
        Color = color;
        RoleLabel = roleLabel;
    }

    public ProtocolVariant Variant { get; }
    public string Color { get; }
    public string RoleLabel { get; }
    public string Title => Variant.Title;
    public string Subtitle => Variant.Subtitle;
}

/// <summary>主页协议概览卡。</summary>
public sealed class HomeProtocolCard
{
    public HomeProtocolCard(string name, string code, ProtocolVariant variant, string color, string description)
    {
        Name = name;
        Code = code;
        Variant = variant;
        Color = color;
        Description = description;
    }

    public string Name { get; }
    public string Code { get; }

    /// <summary>该协议族的代表变体，供图标控件取图形（颜色仍用 Color）。</summary>
    public ProtocolVariant Variant { get; }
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
            new HomeStat(ProtocolCatalog.All.Count.ToString(), "协议族", "#22D3EE", "FAMILIES"),
            new HomeStat(ProtocolCatalog.AllVariants().Count().ToString(), "独立页面", "#A78BFA", "PAGES"),
            new HomeStat(PointTableFactory.CreateDefault().Count.ToString(), "内置点位", "#34D399", "POINTS"),
            new HomeStat("2", "主从模式", "#FBBF24", "ROLES")
        };

        ProtocolCards = ProtocolCatalog.All.Select(BuildCard).ToList();

        // 快速入口按「一列一协议、上行主站 / 下行从站」排布：同一协议的主从始终同居一列，
        // 不会因为换行被拆散。顺序仍沿用 ProtocolCatalog 的协议顺序。
        var all = ProtocolCatalog.AllVariants()
            .Select(v => new HomeLaunchItem(v, v.Role == StationRole.Master ? "#22D3EE" : "#A78BFA", RoleHint(v)))
            .ToList();

        QuickStartMasters = all.Where(i => i.Variant.Role == StationRole.Master).ToList();
        QuickStartSlaves = all.Where(i => i.Variant.Role == StationRole.Slave).ToList();
        QuickStarts = QuickStartMasters.Concat(QuickStartSlaves).ToList();
    }

    /// <summary>链路拓扑图里的两个示意节点（取 104 的主/从各一个）。</summary>
    public ProtocolVariant LinkMasterVariant => Find(ProtocolKind.Iec60870_104, StationRole.Master);

    public ProtocolVariant LinkSlaveVariant => Find(ProtocolKind.Iec60870_104, StationRole.Slave);

    private static ProtocolVariant Find(ProtocolKind kind, StationRole role) =>
        ProtocolCatalog.AllVariants().First(v => v.Kind == kind && v.Role == role);

    /// <summary>快速入口的第二行说明：用传输/工作方式替代重复的「主站/从站」。</summary>
    private static string RoleHint(ProtocolVariant v) => (v.Kind, v.Role) switch
    {
        (ProtocolKind.Iec60870_104, StationRole.Master) => "TCP · 主动连接",
        (ProtocolKind.Iec60870_104, StationRole.Slave) => "TCP · 监听应答",
        (ProtocolKind.Iec60870_101, StationRole.Master) => "串口/TCP · 主叫",
        (ProtocolKind.Iec60870_101, StationRole.Slave) => "串口/TCP · 被叫",
        (ProtocolKind.Iec60870_102, StationRole.Master) => "FT1.2 · 电度总召",
        (ProtocolKind.Iec60870_102, StationRole.Slave) => "FT1.2 · 累计量应答",
        (ProtocolKind.Iec60870_103, StationRole.Master) => "FUN/INF · 总查询",
        (ProtocolKind.Iec60870_103, StationRole.Slave) => "FUN/INF · 保护模拟",
        (ProtocolKind.Dlt719, StationRole.Master) => "719 FT1.2 · 电度总召",
        (ProtocolKind.Dlt719, StationRole.Slave) => "719 FT1.2 · 累计量应答",
        (ProtocolKind.Dlt667, StationRole.Master) => "667 FUN/INF · 保护总召",
        (ProtocolKind.Dlt667, StationRole.Slave) => "667 FUN/INF · 保护模拟",
        (ProtocolKind.Dlt698_45, StationRole.Master) => "OAD · 对象抄读",
        (ProtocolKind.Dlt698_45, StationRole.Slave) => "OAD · 对象应答",
        (ProtocolKind.ModbusTcp, StationRole.Master) => "MBAP · 周期轮询",
        (ProtocolKind.ModbusTcp, StationRole.Slave) => "MBAP · 标准应答",
        (ProtocolKind.ModbusRtu, StationRole.Master) => "CRC16 · 主动读",
        (ProtocolKind.ModbusRtu, StationRole.Slave) => "CRC16 · 从站应答",
        (ProtocolKind.RawSerial, StationRole.Master) => "文本帧 · 发送",
        (ProtocolKind.RawSerial, StationRole.Slave) => "文本帧 · 回显",
        (ProtocolKind.Dlt645_2007, StationRole.Master) => "68 帧 · 轮询抄表",
        (ProtocolKind.Dlt645_2007, StationRole.Slave) => "68 帧 · 电表应答",
        _ => v.Role == StationRole.Master ? "主站" : "从站"
    };

    private static string CardCode(string name) => name switch
    {
        "Modbus" => "TCP / RTU",
        "裸串口" => "RAW SERIAL",
        "DL/T645-2007" => "DL/T645",
        "DL/T 719-2000" => "DL/T 719",
        "DL/T 667-1999" => "DL/T 667",
        "DL/T 698.45" => "DL/T 698",
        "IEC 60870-5-101" => "IEC 101",
        "IEC 60870-5-102" => "IEC 102",
        "IEC 60870-5-103" => "IEC 103",
        "IEC 60870-5-104" => "IEC 104",
        _ => "IEC 60870-5"
    };

    private static string CardColor(string name) => name switch
    {
        "Modbus" => "#A78BFA",
        "裸串口" => "#34D399",
        "DL/T645-2007" => "#F59E0B",
        "DL/T 719-2000" => "#A3E635",
        "DL/T 667-1999" => "#E879F9",
        "DL/T 698.45" => "#F472B6",
        "IEC 60870-5-101" => "#60A5FA",
        "IEC 60870-5-102" => "#38BDF8",
        "IEC 60870-5-103" => "#FB7185",
        "IEC 60870-5-104" => "#22D3EE",
        _ => "#22D3EE"
    };

    private static string CardDescription(string name) => name switch
    {
        "Modbus" => "工业现场总线，TCP / RTU 双传输，标准功能码读写线圈与保持寄存器",
        "裸串口" => "自定义文本帧收发，支持回显与自动应答，用于串口链路联调",
        "DL/T645-2007" => "多功能电表通信规约，数据标识读写、广播校时与异常状态字模拟",
        "DL/T 719-2000" => "电力电能累计量传输规约，独立 FT1.2 会话与页面，会计累计量召唤和抄读",
        "DL/T 667-1999" => "继电保护设备信息接口，独立 FUN/INF 编址与页面，总查询、时标报文和通用命令",
        "DL/T 698.45" => "面向对象用电采集规约，OAD 对象标识、数据读写、对时与事件上报",
        "IEC 60870-5-101" => "电力远动串口规约，FT1.2 链路，含总召唤、设点与电度等完整命令集",
        "IEC 60870-5-102" => "IEC 电能累计量传输规约，FT1.2 链路，会计/运行累计量召唤与抄读",
        "IEC 60870-5-103" => "IEC 继电保护设备信息接口，FUN/INF 编址，总查询、带时标报文与通用命令",
        "IEC 60870-5-104" => "电力远动网络规约，TCP / APCI / ASDU，含总召唤、设点与电度等完整命令集",
        _ => "工业通信规约模拟器"
    };

    private static HomeProtocolCard BuildCard(IProtocolPlugin plugin)
    {
        var card = new HomeProtocolCard(
            plugin.Name,
            CardCode(plugin.Name),
            plugin.Variants[0],
            CardColor(plugin.Name),
            CardDescription(plugin.Name));

        foreach (var v in plugin.Variants)
        {
            bool isMaster = v.Role == StationRole.Master;
            string color = isMaster ? "#22D3EE" : "#A78BFA";
            card.Pages.Add(new HomeLaunchItem(v, color, isMaster ? "主站" : "从站"));
        }
        return card;
    }

    public override bool IsClosable => false;
    public override bool IsSession => false;

    public IReadOnlyList<HomeStat> Stats { get; }
    public IReadOnlyList<HomeProtocolCard> ProtocolCards { get; }
    public IReadOnlyList<HomeLaunchItem> QuickStarts { get; }

    /// <summary>快速入口上行：各协议主站，与 <see cref="QuickStartSlaves"/> 逐列对齐。</summary>
    public IReadOnlyList<HomeLaunchItem> QuickStartMasters { get; }

    /// <summary>快速入口下行：各协议从站。</summary>
    public IReadOnlyList<HomeLaunchItem> QuickStartSlaves { get; }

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
