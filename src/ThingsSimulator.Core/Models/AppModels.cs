
namespace ThingsSimulator.Core.Models;

/// <summary>协议类型。新增协议时在此追加枚举值即可。</summary>
public enum ProtocolKind
{
    Iec60870_104,
    Iec60870_101,
    Iec60870_102,
    Iec60870_103,
    Dlt719,
    Dlt667,
    ModbusTcp,
    ModbusRtu,
    RawSerial,
    Dlt645_2007,
    Dlt698_45
}

public enum StationRole
{
    Master,
    Slave
}

public enum LinkState
{
    Offline,
    Starting,
    Online,
    Fault
}

public enum PointKind
{
    Boolean,
    Double,
    Normalized,
    Scaled,
    Float,
    Step,
    Bitstring,
    IntegratedTotal
}

/// <summary>点位类型在界面上的显示名与对应 ASDU 类型。</summary>
public static class PointKindInfo
{
    public static string Display(this PointKind kind) => kind switch
    {
        PointKind.Boolean => "单点遥信",
        PointKind.Double => "双点遥信",
        PointKind.Normalized => "归一化遥测",
        PointKind.Scaled => "标度化遥测",
        PointKind.Float => "短浮点遥测",
        PointKind.Step => "步进量",
        PointKind.Bitstring => "位串",
        PointKind.IntegratedTotal => "累计量",
        _ => kind.ToString()
    };
}

public enum FrameDirection
{
    Rx,
    Tx,
    Info
}

/// <summary>点位自动变化模式（对齐 Iec104Simulator 的 ChangeMode）。</summary>
public enum ChangeMode
{
    RandomWalk,
    Sine,
    Toggle,
    Increment
}

public enum TransportMode
{
    Tcp,
    Serial
}

/// <summary>所有协议会话配置的基类。</summary>
public abstract class SessionConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];

    public string Name { get; set; } = "未命名会话";

    public ProtocolKind Protocol { get; set; }

    public StationRole Role { get; set; }
}

/// <summary>
/// IEC 60870-5-104 / 101 会话配置。字段与默认值对齐 Iec104Simulator 的
/// ServerConfig / ClientConfig / SimulationConfig，便于两套模拟器联调。
/// </summary>
public sealed class Iec60870Config : SessionConfig
{
    public TransportMode Transport { get; set; } = TransportMode.Tcp;

    // ---- 传输层通用（104 TCP / 101 TCP 虚拟串口）----
    public string Host { get; set; } = "127.0.0.1";
    public string LocalAddress { get; set; } = "0.0.0.0";
    public int Port { get; set; } = 2404;

    // ---- APCI 帧与超时 ----
    public int K { get; set; } = 12;
    public int W { get; set; } = 8;
    public int T0 { get; set; } = 10;
    public int T1 { get; set; } = 15;
    public int T2 { get; set; } = 10;
    public int T3 { get; set; } = 20;

    // ---- 应用层参数 ----
    public int SizeOfCa { get; set; } = 2;
    public int SizeOfIoa { get; set; } = 3;
    public int MaxAsduLength { get; set; } = 249;
    public int CommonAddress { get; set; } = 1;
    public int SourceAddress { get; set; } = 0;
    public int Qoi { get; set; } = 20;
    public bool TimeTagged { get; set; } = false;

    // ---- 主站运行参数 ----
    public bool AutoStartDt { get; set; } = true;
    public bool AutoInterrogation { get; set; } = true;
    public int InterrogationDelayMs { get; set; } = 800;
    public int InterrogationPeriodSec { get; set; } = 30;
    public bool AutoReconnect { get; set; } = true;
    public int ReconnectDelayMs { get; set; } = 3000;
    public bool AutoConnect { get; set; } = true;

    // ---- 从站运行参数 ----
    public int MaxQueueSize { get; set; } = 100;
    public bool MultiClient { get; set; } = true;
    public bool SendEndOfInit { get; set; } = true;
    public bool AutoStart { get; set; } = true;

    // ---- 101 链路层参数（FT1.2）----
    public int LinkOwnAddress { get; set; } = 1;
    public int LinkPeerAddress { get; set; } = 3;
    public int LinkAddressLength { get; set; } = 1;
    public bool UseSingleCharAck { get; set; } = true;
    public int TimeoutForAck { get; set; } = 500;
    public bool BalancedMode { get; set; } = true;
    public int Class1QueueSize { get; set; } = 50;
    public int Class2QueueSize { get; set; } = 20;

    // ---- 101 串口参数（真实串口模式时生效）----
    public string SerialPort { get; set; } = "COM1";
    public int BaudRate { get; set; } = 9600;
    public int DataBits { get; set; } = 8;
    public int StopBits { get; set; } = 1;
    public string Parity { get; set; } = "None";
    public int LinkAddress { get; set; } = 1;

    // ---- 从站数据模拟参数 ----
    public bool SimEnabled { get; set; } = true;
    public int TickMs { get; set; } = 500;
    public bool SendSpontaneous { get; set; } = true;
}

/// <summary>
/// IEC 60870-5-102 电能累计量会话配置。DL/T 719-2000 使用独立的 Dlt719Config。
/// 点表：PointItem.IoA 为 2 字节信息对象地址，Kind 用 IntegratedTotal，Value 为累计量整数。
/// </summary>
public sealed class Iec102Config : SessionConfig
{
    public TransportMode Transport { get; set; } = TransportMode.Tcp;
    public string Host { get; set; } = "127.0.0.1";
    public string LocalAddress { get; set; } = "0.0.0.0";
    public int Port { get; set; } = 10200;

    public int LinkOwnAddress { get; set; } = 1;
    public int LinkPeerAddress { get; set; } = 3;
    public int LinkAddressLength { get; set; } = 1;
    public int CommonAddress { get; set; } = 1;

    public string SerialPort { get; set; } = "COM1";
    public int BaudRate { get; set; } = 9600;
    public int DataBits { get; set; } = 8;
    public int StopBits { get; set; } = 1;
    public string Parity { get; set; } = "None";

    /// <summary>累计时段：15分钟/60分钟/日。</summary>
    public string AccountingPeriod { get; set; } = "60分钟";
    public int PollIntervalMs { get; set; } = 2000;
    public bool AutoPoll { get; set; } = true;

    public bool SimEnabled { get; set; } = true;
    public int TickMs { get; set; } = 1000;
}

/// <summary>
/// IEC 60870-5-103 继电保护接口会话配置。DL/T 667-1999 使用独立的 Dlt667Config。
/// 点表：PointItem.IoA = FUN*256 + INF；Fun 为保护功能类型，Inf 为信息序号。
/// </summary>
public sealed class Iec103Config : SessionConfig
{
    public TransportMode Transport { get; set; } = TransportMode.Tcp;
    public string Host { get; set; } = "127.0.0.1";
    public string LocalAddress { get; set; } = "0.0.0.0";
    public int Port { get; set; } = 10300;

    public int LinkOwnAddress { get; set; } = 1;
    public int LinkPeerAddress { get; set; } = 3;
    public int LinkAddressLength { get; set; } = 1;
    public int CommonAddress { get; set; } = 1;

    public string SerialPort { get; set; } = "COM1";
    public int BaudRate { get; set; } = 9600;
    public int DataBits { get; set; } = 8;
    public int StopBits { get; set; } = 1;
    public string Parity { get; set; } = "None";

    /// <summary>保护功能类型 FUN（0x20 测控单元）。</summary>
    public byte FunctionType { get; set; } = 0x20;
    public string DeviceId { get; set; } = "RELAY-103";
    public byte ScanNumber { get; set; } = 1;
    public double SimStep { get; set; } = 1.5;

    public int PollIntervalMs { get; set; } = 2000;
    public bool AutoPoll { get; set; } = true;
    public bool SimEnabled { get; set; } = true;
    public int TickMs { get; set; } = 800;
}

/// <summary>
/// DL/T 719-2000 电能累计量会话配置（独立协议族）。
/// 点表：PointItem.IoA 为 2 字节信息对象地址，Kind 用 IntegratedTotal，Value 为累计量整数。
/// </summary>
public sealed class Dlt719Config : SessionConfig
{
    public TransportMode Transport { get; set; } = TransportMode.Tcp;
    public string Host { get; set; } = "127.0.0.1";
    public string LocalAddress { get; set; } = "0.0.0.0";
    public int Port { get; set; } = 7190;

    public int LinkOwnAddress { get; set; } = 1;
    public int LinkPeerAddress { get; set; } = 3;
    public int LinkAddressLength { get; set; } = 1;
    public int CommonAddress { get; set; } = 1;

    public string SerialPort { get; set; } = "COM1";
    public int BaudRate { get; set; } = 9600;
    public int DataBits { get; set; } = 8;
    public int StopBits { get; set; } = 1;
    public string Parity { get; set; } = "None";

    /// <summary>累计时段：15分钟/60分钟/日。</summary>
    public string AccountingPeriod { get; set; } = "60分钟";
    public int PollIntervalMs { get; set; } = 2000;
    public bool AutoPoll { get; set; } = true;

    public bool SimEnabled { get; set; } = true;
    public int TickMs { get; set; } = 1000;
}

/// <summary>
/// DL/T 667-1999 继电保护接口会话配置（独立协议族）。
/// 点表：PointItem.IoA = FUN*256 + INF；Fun 为保护功能类型，Inf 为信息序号。
/// </summary>
public sealed class Dlt667Config : SessionConfig
{
    public TransportMode Transport { get; set; } = TransportMode.Tcp;
    public string Host { get; set; } = "127.0.0.1";
    public string LocalAddress { get; set; } = "0.0.0.0";
    public int Port { get; set; } = 6670;

    public int LinkOwnAddress { get; set; } = 1;
    public int LinkPeerAddress { get; set; } = 3;
    public int LinkAddressLength { get; set; } = 1;
    public int CommonAddress { get; set; } = 1;

    public string SerialPort { get; set; } = "COM1";
    public int BaudRate { get; set; } = 9600;
    public int DataBits { get; set; } = 8;
    public int StopBits { get; set; } = 1;
    public string Parity { get; set; } = "None";

    /// <summary>保护功能类型 FUN（0x20 测控单元）。</summary>
    public byte FunctionType { get; set; } = 0x20;
    public string DeviceId { get; set; } = "RELAY-667";
    public byte ScanNumber { get; set; } = 1;
    public double SimStep { get; set; } = 1.5;

    public int PollIntervalMs { get; set; } = 2000;
    public bool AutoPoll { get; set; } = true;
    public bool SimEnabled { get; set; } = true;
    public int TickMs { get; set; } = 800;
}

/// <summary>界面与协议层之间传递的点位模型。</summary>
public sealed class PointItem
{
    public int IoA { get; set; }
    public string Name { get; set; } = string.Empty;
    public PointKind Kind { get; set; } = PointKind.Boolean;
    public string Value { get; set; } = "0";
    public bool Good { get; set; } = true;
    public DateTime Time { get; set; } = DateTime.Now;
    public string Source { get; set; } = string.Empty;

    /// <summary>分组号，用于分组总召唤（QOI 21-36）。</summary>
    public int Group { get; set; } = 1;

    /// <summary>类型显示名（界面绑定用）。</summary>
    public string KindText => Kind.Display();

    /// <summary>浅拷贝：字段均为标量，直接复用即可。</summary>
    public PointItem Clone() => (PointItem)MemberwiseClone();

    // ---- 自动模拟参数（对齐 Iec104Simulator 的 DataPoint）----
    public bool AutoChange { get; set; }
    public ChangeMode Mode { get; set; } = ChangeMode.RandomWalk;
    public int PeriodMs { get; set; } = 3000;
    public double Amplitude { get; set; } = 5;
    public double Min { get; set; } = -50;
    public double Max { get; set; } = 50;
}

/// <summary>
/// Modbus TCP / RTU 会话配置。线圈/离散输入/保持寄存器/输入寄存器四区统一用 PointItem 表示，
/// 由 PointKind 映射到区类型：Boolean=线圈、Double=离散输入、Scaled/Normalized=保持寄存器、
/// IntegratedTotal=输入寄存器、Float=保持寄存器(2 寄存器)。
/// </summary>
public sealed class ModbusConfig : SessionConfig
{
    public TransportMode Transport { get; set; } = TransportMode.Tcp;

    // ---- TCP / TCP 虚拟串口 ----
    public string Host { get; set; } = "127.0.0.1";
    public string LocalAddress { get; set; } = "0.0.0.0";
    public int Port { get; set; } = 502;

    // ---- RTU 链路 ----
    public int SlaveId { get; set; } = 1;
    public int DataBits { get; set; } = 8;
    public int StopBits { get; set; } = 1;
    public string Parity { get; set; } = "None";
    public string SerialPort { get; set; } = "COM1";
    public int BaudRate { get; set; } = 9600;

    // ---- 主站超时 / 重试 / 重连 ----
    public int ConnectTimeoutMs { get; set; } = 3000;
    public int ReadTimeoutMs { get; set; } = 3000;
    public int WriteTimeoutMs { get; set; } = 3000;
    public int Retries { get; set; } = 1;
    public int WaitToRetryMs { get; set; } = 150;
    public int ReconnectDelayMs { get; set; } = 3000;
    public bool AutoReconnect { get; set; } = true;

    // ---- 主站自动轮询（四区独立，ReadStartAddress/ReadQuantity 对应线圈） ----
    public int PollIntervalMs { get; set; } = 1000;
    public bool AutoPoll { get; set; } = true;
    public bool PollCoils { get; set; } = true;
    public int ReadStartAddress { get; set; } = 0;
    public int ReadQuantity { get; set; } = 8;
    public bool PollDiscreteInputs { get; set; } = true;
    public int DiscreteStartAddress { get; set; } = 100;
    public int DiscreteQuantity { get; set; } = 4;
    public bool PollHoldingRegisters { get; set; } = true;
    public int HoldingStartAddress { get; set; } = 200;
    public int HoldingQuantity { get; set; } = 4;
    public bool PollInputRegisters { get; set; } = true;
    public int InputStartAddress { get; set; } = 300;
    public int InputQuantity { get; set; } = 2;

    // ---- 数据解释（主/从站共用） ----
    /// <summary>寄存器数据类型：UInt16 / Int16 / UInt32 / Int32 / Float32（默认 UInt16）。</summary>
    public string DataType { get; set; } = "UInt16";
    /// <summary>多寄存器字节序：ABCD / CDAB / BADC / DCBA（默认 ABCD 大端）。</summary>
    public string ByteOrder { get; set; } = "ABCD";
    /// <summary>工程量倍率：工程值 = 原始值 × Scale + Offset。</summary>
    public double Scale { get; set; } = 1;
    /// <summary>工程量偏移。</summary>
    public double Offset { get; set; }
    /// <summary>工程值显示小数位（0~6）。</summary>
    public int Decimals { get; set; } = 2;
    /// <summary>地址输入模式：false=0-based PDU 地址；true=1-based 参考地址（如 40001 / 4001）。</summary>
    public bool OneBasedAddress { get; set; }

    // ---- 从站模拟 ----
    public bool SimEnabled { get; set; } = true;
    public int TickMs { get; set; } = 500;
    public int ResponseDelayMs { get; set; } = 0;
    /// <summary>读取未定义地址时返回异常 02（默认 false，保持模拟器「返回 0」惯例）。</summary>
    public bool UndefinedAddressException { get; set; }

    // ---- 从站异常注入 / 站号策略（第三批） ----
    /// <summary>异常码注入：0=关闭；-1=随机异常码（01/02/03/04/06）；1/2/3/4/6=指定异常码。</summary>
    public int ExceptionInjectCode { get; set; }
    /// <summary>异常码注入触发概率（0~100，默认 100）。</summary>
    public int ExceptionInjectPercent { get; set; } = 100;
    /// <summary>无应答/丢包概率（0~100）：按概率不回应答帧，用于测试主站超时与重试。</summary>
    public int DropResponsePercent { get; set; }
    /// <summary>RTU 从站应答 CRC 错误注入：翻转校验字节，测试主站校验拦截。</summary>
    public bool CorruptRtuCrc { get; set; }
    /// <summary>忽略站号：任意站号请求都按本站点表应答（应答回显请求站号）；默认 false。</summary>
    public bool IgnoreUnitId { get; set; }
    /// <summary>多站号模拟：一台从站同时模拟多个站号，各站号拥有独立点表（1~8 个）。</summary>
    public bool MultiUnitEnabled { get; set; }
    /// <summary>多站号列表（逗号分隔，1~247）；未包含主站号时自动补入。</summary>
    public string MultiUnitList { get; set; } = "1,2,3";

    // ---- 从站设备标识（FC 43 / 0x2B） ----
    public string DeviceVendorName { get; set; } = "ThingsSimulator";
    public string DeviceProductCode { get; set; } = "TS-MB";
    public string DeviceRevision { get; set; } = "1.0";

    // ---- 串口流控（RTU 物理串口） ----
    /// <summary>串口流控：None / XOnXOff / RequestToSend。</summary>
    public string Handshake { get; set; } = "None";
    /// <summary>RTS 使能（Handshake=None 时生效，部分 USB-485 靠 RTS 切换收发方向）。</summary>
    public bool RtsEnable { get; set; }
    /// <summary>DTR 使能（Handshake=None 时生效）。</summary>
    public bool DtrEnable { get; set; }
}

/// <summary>裸串口（自定义文本帧）会话配置。TCP 虚拟串口与物理串口两种链路。</summary>
public sealed class RawSerialConfig : SessionConfig
{
    public TransportMode Transport { get; set; } = TransportMode.Tcp;

    public string Host { get; set; } = "127.0.0.1";
    public string LocalAddress { get; set; } = "0.0.0.0";
    public int Port { get; set; } = 5000;

    public string SerialPort { get; set; } = "COM1";
    public int BaudRate { get; set; } = 9600;
    public int DataBits { get; set; } = 8;
    public int StopBits { get; set; } = 1;
    public string Parity { get; set; } = "None";

    // ---- 帧格式 ----
    public string FrameDelimiter { get; set; } = "LF";   // None / LF / CR / CRLF
    public string Encoding { get; set; } = "UTF8";        // UTF8 / ASCII / Hex

    // ---- 主站发送 ----
    public bool AutoSend { get; set; } = true;
    public int SendPeriodMs { get; set; } = 2000;
    public string SendText { get; set; } = "PING";

    // ---- 从站应答 ----
    public bool EchoEnabled { get; set; } = true;
    public bool AutoReply { get; set; } = true;
    public string ReplyText { get; set; } = "PONG";
}

/// <summary>
/// DL/T645-2007 多功能电表会话配置。
/// 点表约定：PointItem.IoA 存数据标识 DI 的十进制 BCD 形式（如 DI 02 01 01 00 → 2010100），
/// Kind 决定界面显示类型；值的缩放小数位由协议层的数据标识库给出。
/// </summary>
public sealed class Dlt645Config : SessionConfig
{
    public TransportMode Transport { get; set; } = TransportMode.Tcp;

    // ---- TCP 虚拟串口 ----
    public string Host { get; set; } = "127.0.0.1";
    public string LocalAddress { get; set; } = "0.0.0.0";
    public int Port { get; set; } = 6450;

    // ---- 物理串口：645 规约默认 2400bps / 8E1 ----
    public string SerialPort { get; set; } = "COM1";
    public int BaudRate { get; set; } = 2400;
    public int DataBits { get; set; } = 8;
    public int StopBits { get; set; } = 1;
    public string Parity { get; set; } = "Even";

    // ---- 电表地址（12 位十进制 BCD，帧中低字节在前）----
    public string MeterAddress { get; set; } = "000000000001";
    public string BroadcastAddress { get; set; } = "999999999999";
    public int PreambleCount { get; set; } = 4;

    // ---- 主站轮询 ----
    public int PollIntervalMs { get; set; } = 2000;
    public bool AutoPoll { get; set; } = true;
    public int ResponseTimeoutMs { get; set; } = 1500;
    public bool AutoReconnect { get; set; } = true;

    // ---- 从站模拟 ----
    public bool SimEnabled { get; set; } = true;
    public int TickMs { get; set; } = 1000;
    public int ResponseDelayMs { get; set; } = 0;
}

/// <summary>
/// DL/T 698.45-2017 面向对象数据交换会话配置。
/// 点表约定：PointItem.IoA 为对象标识 OI（2 字节），Kind 决定界面显示类型。
/// </summary>
public sealed class Dlt698Config : SessionConfig
{
    public TransportMode Transport { get; set; } = TransportMode.Tcp;

    // ---- TCP 虚拟串口 ----
    public string Host { get; set; } = "127.0.0.1";
    public string LocalAddress { get; set; } = "0.0.0.0";
    public int Port { get; set; } = 6980;

    // ---- 物理串口：698 常用 9600bps / 8N1 ----
    public string SerialPort { get; set; } = "COM1";
    public int BaudRate { get; set; } = 9600;
    public int DataBits { get; set; } = 8;
    public int StopBits { get; set; } = 1;
    public string Parity { get; set; } = "None";

    // ---- 地址：主站客户端地址 / 从站逻辑地址（最多 4 字节十六进制）----
    public string ClientAddress { get; set; } = "01";
    public string LogicAddress { get; set; } = "02";

    // ---- 主站轮询 ----
    public int PollIntervalMs { get; set; } = 2000;
    public bool AutoPoll { get; set; } = true;
    public int ResponseTimeoutMs { get; set; } = 1500;
    public bool AutoReconnect { get; set; } = true;

    /// <summary>重连首次退避间隔（毫秒），之后指数翻倍，上限 30 秒。</summary>
    public int ReconnectDelayMs { get; set; } = 1000;

    // ---- 从站模拟 ----
    public bool SimEnabled { get; set; } = true;
    public int TickMs { get; set; } = 1000;
    public int ResponseDelayMs { get; set; } = 0;
}

public sealed record FrameLog(DateTime Time, FrameDirection Direction, string Text, string Bytes);

public sealed record ProtocolCommand(int IoA, string Kind, string Value, bool Select);

public sealed record CommandReceived(int IoA, string Kind, string Value, DateTime Time);
