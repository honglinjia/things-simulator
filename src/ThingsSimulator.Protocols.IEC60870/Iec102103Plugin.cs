using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.IEC60870;

/// <summary>IEC 60870-5-102 电能累计量规约插件，提供主站/从站两个菜单变体。</summary>
public sealed class Iec102Plugin : IProtocolPlugin
{
    public string Name => "IEC 60870-5-102";

    public IReadOnlyList<ProtocolVariant> Variants { get; } = new[]
    {
        new ProtocolVariant(ProtocolKind.Iec60870_102, StationRole.Master, "IEC 60870-5-102 主站", "电能累计量 · 召唤与抄读"),
        new ProtocolVariant(ProtocolKind.Iec60870_102, StationRole.Slave,  "IEC 60870-5-102 从站", "电能表 · 累计量模拟")
    };

    public SessionConfig CreateDefaultConfig(ProtocolVariant variant)
    {
        bool slave = variant.Role == StationRole.Slave;
        return new Iec102Config
        {
            Name = $"{variant.Title} {DateTime.Now:HH:mm:ss}",
            Protocol = variant.Kind,
            Role = variant.Role,
            Transport = TransportMode.Tcp,
            Host = slave ? "0.0.0.0" : "127.0.0.1",
            LocalAddress = slave ? "0.0.0.0" : "127.0.0.1",
            Port = 10200,
            LinkOwnAddress = slave ? 3 : 1,
            LinkPeerAddress = slave ? 1 : 3,
            CommonAddress = 1
        };
    }

    public IProtocolSession CreateSession(SessionConfig config) => config.Role switch
    {
        StationRole.Master => new Iec102MasterSession(config),
        StationRole.Slave => new Iec102SlaveSession(config),
        _ => throw new NotSupportedException($"不支持的角色：{config.Role}")
    };
}

/// <summary>IEC 60870-5-103 继电保护接口插件，提供主站/从站两个菜单变体。</summary>
public sealed class Iec103Plugin : IProtocolPlugin
{
    public string Name => "IEC 60870-5-103";

    public IReadOnlyList<ProtocolVariant> Variants { get; } = new[]
    {
        new ProtocolVariant(ProtocolKind.Iec60870_103, StationRole.Master, "IEC 60870-5-103 主站", "继电保护 · 总查询与控制"),
        new ProtocolVariant(ProtocolKind.Iec60870_103, StationRole.Slave,  "IEC 60870-5-103 从站", "保护装置 · 遥信遥测模拟")
    };

    public SessionConfig CreateDefaultConfig(ProtocolVariant variant)
    {
        bool slave = variant.Role == StationRole.Slave;
        return new Iec103Config
        {
            Name = $"{variant.Title} {DateTime.Now:HH:mm:ss}",
            Protocol = variant.Kind,
            Role = variant.Role,
            Transport = TransportMode.Tcp,
            Host = slave ? "0.0.0.0" : "127.0.0.1",
            LocalAddress = slave ? "0.0.0.0" : "127.0.0.1",
            Port = 10300,
            LinkOwnAddress = slave ? 3 : 1,
            LinkPeerAddress = slave ? 1 : 3,
            CommonAddress = 1,
            FunctionType = 0x20,
            DeviceId = "RELAY-103"
        };
    }

    public IProtocolSession CreateSession(SessionConfig config) => config.Role switch
    {
        StationRole.Master => new Iec103MasterSession(config),
        StationRole.Slave => new Iec103SlaveSession(config),
        _ => throw new NotSupportedException($"不支持的角色：{config.Role}")
    };
}
