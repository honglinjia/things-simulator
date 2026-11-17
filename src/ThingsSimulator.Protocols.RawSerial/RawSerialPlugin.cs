using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.RawSerial;

/// <summary>裸串口插件：文本帧收发，主/从两个变体。</summary>
public sealed class RawSerialPlugin : IProtocolPlugin
{
    public string Name => "裸串口";

    public IReadOnlyList<ProtocolVariant> Variants { get; } = new[]
    {
        new ProtocolVariant(ProtocolKind.RawSerial, StationRole.Master, "串口 主站", "文本帧 · 周期发送与接收", "SerialPort"),
        new ProtocolVariant(ProtocolKind.RawSerial, StationRole.Slave,  "串口 从站", "文本帧 · 回显与自动应答", "Usb")
    };

    public SessionConfig CreateDefaultConfig(ProtocolVariant variant)
    {
        bool isSlave = variant.Role == StationRole.Slave;
        return new RawSerialConfig
        {
            Name = $"{variant.Title} {DateTime.Now:HH:mm:ss}",
            Protocol = variant.Kind,
            Role = variant.Role,
            Transport = TransportMode.Tcp,
            Host = isSlave ? "0.0.0.0" : "127.0.0.1",
            LocalAddress = "0.0.0.0",
            Port = 6000,
            FrameDelimiter = "LF",
            Encoding = "UTF8",
            AutoSend = !isSlave,
            SendText = "PING",
            EchoEnabled = isSlave,
            AutoReply = isSlave,
            ReplyText = "PONG"
        };
    }

    public IProtocolSession CreateSession(SessionConfig config) =>
        config.Role == StationRole.Master
            ? new RawSerialMasterSession(config)
            : new RawSerialSlaveSession(config);
}
