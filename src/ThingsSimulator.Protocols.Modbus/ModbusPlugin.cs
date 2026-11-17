using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.Modbus;

/// <summary>Modbus 插件：TCP/RTU × 主/从 四个菜单变体。</summary>
public sealed class ModbusPlugin : IProtocolPlugin
{
    public string Name => "Modbus";

    public IReadOnlyList<ProtocolVariant> Variants { get; } = new[]
    {
        new ProtocolVariant(ProtocolKind.ModbusTcp, StationRole.Master, "Modbus TCP 主站", "NModbus · TCP 客户端 · 标准功能码读写", "LanConnect"),
        new ProtocolVariant(ProtocolKind.ModbusTcp, StationRole.Slave,  "Modbus TCP 从站", "NModbus · TCP 服务端 · 点位模拟", "Lan"),
        new ProtocolVariant(ProtocolKind.ModbusRtu, StationRole.Master, "Modbus RTU 主站", "NModbus RTU · 串口/TCP 虚拟串口", "SerialPort"),
        new ProtocolVariant(ProtocolKind.ModbusRtu, StationRole.Slave,  "Modbus RTU 从站", "NModbus RTU · 从站点位模拟", "Usb")
    };

    public SessionConfig CreateDefaultConfig(ProtocolVariant variant)
    {
        bool isRtu = variant.Kind == ProtocolKind.ModbusRtu;
        bool isSlave = variant.Role == StationRole.Slave;
        return new ModbusConfig
        {
            Name = $"{variant.Title} {DateTime.Now:HH:mm:ss}",
            Protocol = variant.Kind,
            Role = variant.Role,
            Transport = isRtu ? TransportMode.Tcp : TransportMode.Tcp,
            Host = isSlave ? "0.0.0.0" : "127.0.0.1",
            LocalAddress = "0.0.0.0",
            Port = isRtu ? 5502 : 502,
            SlaveId = 1,
            AutoPoll = !isSlave,
            PollIntervalMs = 1000
        };
    }

    public IProtocolSession CreateSession(SessionConfig config)
    {
        var cfg = (ModbusConfig)config;
        return (cfg.Protocol, cfg.Role) switch
        {
            (ProtocolKind.ModbusTcp, StationRole.Master) => new ModbusTcpMasterSession(config),
            (ProtocolKind.ModbusTcp, StationRole.Slave) => new ModbusTcpSlaveSession(config),
            (ProtocolKind.ModbusRtu, StationRole.Master) => new ModbusRtuMasterSession(config),
            (ProtocolKind.ModbusRtu, StationRole.Slave) => new ModbusRtuSlaveSession(config),
            _ => throw new NotSupportedException($"不支持的 Modbus 组合：{cfg.Protocol}/{cfg.Role}")
        };
    }
}
