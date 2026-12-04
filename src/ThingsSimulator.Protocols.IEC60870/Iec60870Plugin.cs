using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.IEC60870;

/// <summary>
/// IEC 60870-5-104 协议插件（TCP / RFC 1006），提供主站 / 从站两个页面变体。
/// 与 101 分开注册，主页协议卡、协议族统计和菜单均按各自协议独立展示。
/// </summary>
public sealed class Iec104Plugin : IProtocolPlugin
{
    public string Name => "IEC 60870-5-104";

    public IReadOnlyList<ProtocolVariant> Variants { get; } = new[]
    {
        new ProtocolVariant(ProtocolKind.Iec60870_104, StationRole.Master, "IEC 60870-5-104 主站", "TCP 客户端 · 监视与控制"),
        new ProtocolVariant(ProtocolKind.Iec60870_104, StationRole.Slave,  "IEC 60870-5-104 从站", "TCP 服务端 · 点位模拟")
    };

    public SessionConfig CreateDefaultConfig(ProtocolVariant variant) => IecPluginSupport.CreateDefaultConfig(variant);

    public IProtocolSession CreateSession(SessionConfig config) => IecPluginSupport.CreateSession(config);
}

/// <summary>
/// IEC 60870-5-101 协议插件（串口 / TCP 虚拟串口，FT1.2），提供主站 / 从站两个页面变体。
/// </summary>
public sealed class Iec101Plugin : IProtocolPlugin
{
    public string Name => "IEC 60870-5-101";

    public IReadOnlyList<ProtocolVariant> Variants { get; } = new[]
    {
        new ProtocolVariant(ProtocolKind.Iec60870_101, StationRole.Master, "IEC 60870-5-101 主站", "串口 · 轮询与命令"),
        new ProtocolVariant(ProtocolKind.Iec60870_101, StationRole.Slave,  "IEC 60870-5-101 从站", "串口 · 点位模拟")
    };

    public SessionConfig CreateDefaultConfig(ProtocolVariant variant) => IecPluginSupport.CreateDefaultConfig(variant);

    public IProtocolSession CreateSession(SessionConfig config) => IecPluginSupport.CreateSession(config);
}

/// <summary>101 / 104 共用默认配置与会话创建逻辑，避免两个插件重复实现。</summary>
internal static class IecPluginSupport
{
    internal static SessionConfig CreateDefaultConfig(ProtocolVariant variant)
    {
        var isSerial = variant.Kind == ProtocolKind.Iec60870_101;
        var isSlave = variant.Role == StationRole.Slave;
        return new Iec60870Config
        {
            Name = $"{variant.Title} {DateTime.Now:HH:mm:ss}",
            Protocol = variant.Kind,
            Role = variant.Role,
            Transport = isSerial ? TransportMode.Serial : TransportMode.Tcp,
            Host = isSlave ? "0.0.0.0" : "127.0.0.1",
            LocalAddress = isSlave ? "0.0.0.0" : "127.0.0.1",
            Port = 2404,
            // 101 链路地址对齐 Iec104Simulator：主站本站 1/对端 3，从站本站 3/对端 1
            LinkOwnAddress = isSlave ? 3 : 1,
            LinkPeerAddress = isSlave ? 1 : 3,
            LinkAddress = isSlave ? 3 : 1
        };
    }

    internal static IProtocolSession CreateSession(SessionConfig config)
    {
        var cfg = (Iec60870Config)config;
        return (cfg.Protocol, cfg.Role) switch
        {
            (ProtocolKind.Iec60870_104, StationRole.Master) => new Iec104MasterSession(config),
            (ProtocolKind.Iec60870_104, StationRole.Slave) => new Iec104SlaveSession(config),
            (ProtocolKind.Iec60870_101, StationRole.Master) => new Iec101MasterSession(config),
            (ProtocolKind.Iec60870_101, StationRole.Slave) => new Iec101SlaveSession(config),
            _ => throw new NotSupportedException($"不支持的协议组合：{cfg.Protocol}/{cfg.Role}")
        };
    }
}
