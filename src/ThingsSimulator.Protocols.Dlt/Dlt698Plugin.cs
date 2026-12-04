using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.Dlt;

/// <summary>DL/T 698.45-2017 面向对象数据交换插件，主站/从站两个菜单变体。</summary>
public sealed class Dlt698Plugin : IProtocolPlugin
{
    public string Name => "DL/T 698.45";

    public IReadOnlyList<ProtocolVariant> Variants { get; } = new[]
    {
        new ProtocolVariant(ProtocolKind.Dlt698_45, StationRole.Master, "DL/T 698.45 主站", "面向对象 · 抄读与设置"),
        new ProtocolVariant(ProtocolKind.Dlt698_45, StationRole.Slave,  "DL/T 698.45 从站", "采集终端 · OAD 对象模拟")
    };

    public SessionConfig CreateDefaultConfig(ProtocolVariant variant)
    {
        bool slave = variant.Role == StationRole.Slave;
        return new Dlt698Config
        {
            Name = $"{variant.Title} {DateTime.Now:HH:mm:ss}",
            Protocol = variant.Kind,
            Role = variant.Role,
            Transport = TransportMode.Tcp,
            Host = slave ? "0.0.0.0" : "127.0.0.1",
            LocalAddress = slave ? "0.0.0.0" : "127.0.0.1",
            Port = 6980,
            ClientAddress = "01",
            LogicAddress = slave ? "02" : "02"
        };
    }

    public IProtocolSession CreateSession(SessionConfig config) => config.Role switch
    {
        StationRole.Master => new Dlt698MasterSession(config),
        StationRole.Slave => new Dlt698SlaveSession(config),
        _ => throw new NotSupportedException($"不支持的角色：{config.Role}")
    };
}
