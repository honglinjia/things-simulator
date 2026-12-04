using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.Dlt;

/// <summary>DL/T 719-2000 电能累计量传输规约插件，主站/从站两个菜单变体。</summary>
public sealed class Dlt719Plugin : IProtocolPlugin
{
    public string Name => "DL/T 719-2000";

    public IReadOnlyList<ProtocolVariant> Variants { get; } = new[]
    {
        new ProtocolVariant(ProtocolKind.Dlt719, StationRole.Master, "DL/T 719-2000 主站", "电能累计量 · 召唤与抄读"),
        new ProtocolVariant(ProtocolKind.Dlt719, StationRole.Slave,  "DL/T 719-2000 从站", "电能表 · 累计量模拟")
    };

    public SessionConfig CreateDefaultConfig(ProtocolVariant variant)
    {
        bool slave = variant.Role == StationRole.Slave;
        return new Dlt719Config
        {
            Name = $"{variant.Title} {DateTime.Now:HH:mm:ss}",
            Protocol = variant.Kind,
            Role = variant.Role,
            Transport = TransportMode.Tcp,
            Host = slave ? "0.0.0.0" : "127.0.0.1",
            LocalAddress = slave ? "0.0.0.0" : "127.0.0.1",
            Port = 7190,
            LinkOwnAddress = slave ? 3 : 1,
            LinkPeerAddress = slave ? 1 : 3,
            CommonAddress = 1
        };
    }

    public IProtocolSession CreateSession(SessionConfig config) => config.Role switch
    {
        StationRole.Master => new Dlt719MasterSession(config),
        StationRole.Slave => new Dlt719SlaveSession(config),
        _ => throw new NotSupportedException($"不支持的角色：{config.Role}")
    };
}

/// <summary>DL/T 667-1999 继电保护设备信息接口插件，主站/从站两个菜单变体。</summary>
public sealed class Dlt667Plugin : IProtocolPlugin
{
    public string Name => "DL/T 667-1999";

    public IReadOnlyList<ProtocolVariant> Variants { get; } = new[]
    {
        new ProtocolVariant(ProtocolKind.Dlt667, StationRole.Master, "DL/T 667-1999 主站", "继电保护 · 总查询与控制"),
        new ProtocolVariant(ProtocolKind.Dlt667, StationRole.Slave,  "DL/T 667-1999 从站", "保护装置 · 遥信遥测模拟")
    };

    public SessionConfig CreateDefaultConfig(ProtocolVariant variant)
    {
        bool slave = variant.Role == StationRole.Slave;
        return new Dlt667Config
        {
            Name = $"{variant.Title} {DateTime.Now:HH:mm:ss}",
            Protocol = variant.Kind,
            Role = variant.Role,
            Transport = TransportMode.Tcp,
            Host = slave ? "0.0.0.0" : "127.0.0.1",
            LocalAddress = slave ? "0.0.0.0" : "127.0.0.1",
            Port = 6670,
            LinkOwnAddress = slave ? 3 : 1,
            LinkPeerAddress = slave ? 1 : 3,
            CommonAddress = 1,
            FunctionType = 0x20,
            DeviceId = "RELAY-667"
        };
    }

    public IProtocolSession CreateSession(SessionConfig config) => config.Role switch
    {
        StationRole.Master => new Dlt667MasterSession(config),
        StationRole.Slave => new Dlt667SlaveSession(config),
        _ => throw new NotSupportedException($"不支持的角色：{config.Role}")
    };
}
