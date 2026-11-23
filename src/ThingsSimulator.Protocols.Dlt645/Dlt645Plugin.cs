using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.Dlt645;

/// <summary>DL/T645-2007 插件：主站（轮询抄表）/ 从站（多功能电表模拟）两个变体。</summary>
public sealed class Dlt645Plugin : IProtocolPlugin
{
    public string Name => "DL/T645-2007";

    public IReadOnlyList<ProtocolVariant> Variants { get; } = new[]
    {
        new ProtocolVariant(ProtocolKind.Dlt645_2007, StationRole.Master,
            "DL/T645-2007 主站", "抄表主站 · 数据标识轮询 · 读写/校时"),
        new ProtocolVariant(ProtocolKind.Dlt645_2007, StationRole.Slave,
            "DL/T645-2007 从站", "多功能电表模拟 · 规约应答 · 异常状态字")
    };

    public SessionConfig CreateDefaultConfig(ProtocolVariant variant)
    {
        bool isSlave = variant.Role == StationRole.Slave;
        return new Dlt645Config
        {
            Name = $"{variant.Title} {DateTime.Now:HH:mm:ss}",
            Protocol = variant.Kind,
            Role = variant.Role,
            Transport = TransportMode.Tcp,
            Host = isSlave ? "0.0.0.0" : "127.0.0.1",
            LocalAddress = "0.0.0.0",
            Port = 6450,
            MeterAddress = "000000000001",
            BroadcastAddress = "999999999999",
            PreambleCount = 4,
            BaudRate = 2400,
            Parity = "Even",
            AutoPoll = !isSlave,
            PollIntervalMs = 2000,
            ResponseTimeoutMs = 1500,
            TickMs = 1000,
            SimEnabled = isSlave
        };
    }

    public IProtocolSession CreateSession(SessionConfig config) =>
        config.Role switch
        {
            StationRole.Master => new Dlt645MasterSession(config),
            StationRole.Slave => new Dlt645SlaveSession(config),
            _ => throw new NotSupportedException($"不支持的 645 角色：{config.Role}")
        };
}
