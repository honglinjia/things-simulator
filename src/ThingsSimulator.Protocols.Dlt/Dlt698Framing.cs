using System.Globalization;
using System.Text;

namespace ThingsSimulator.Protocols.Dlt;

/// <summary>DL/T 698.45 应用层服务标识（Client-APDU / Server-APDU 外层 CHOICE 标签）。</summary>
public enum Dlt698Service : byte
{
    /// <summary>LINK-Request 预连接请求（控制域功能码 0x01）。</summary>
    LinkRequest = 0x01,
    /// <summary>GET-Request 读取对象属性（外层标签 [5]）。</summary>
    GetRequest = 0x05,
    /// <summary>SET-Request 设置对象属性（外层标签 [6]）。</summary>
    SetRequest = 0x06,
    /// <summary>REPORT-Notification 服务器主动上报（Server-APDU 外层标签 [136] = 0x88）。</summary>
    Report = 0x88,
}

/// <summary>
/// 一帧已解析的 DL/T 698.45 报文。
/// 链路帧：68 | L(2, 小端) | C | SA(描述符+地址) | CA(1) | HCS(2) | APDU | FCS(2) | 16。
/// </summary>
public sealed record Dlt698Frame(
    byte Control,
    byte AddressDescriptor,
    byte[] Address,
    byte ClientAddress,
    byte Service,
    byte Piid,
    byte[] Oad,
    byte Dar,
    byte[] Data,
    byte[] Raw)
{
    /// <summary>D7 DIR：0 = 客户机(主站)发出，1 = 服务器(从站)发出。</summary>
    public bool FromSlave => (Control & 0x80) != 0;

    /// <summary>D6 PRM：1 = 客户机发起（客户机请求、服务器对客户机请求的响应，见标准表 2）。</summary>
    public bool Prm => (Control & 0x40) != 0;

    /// <summary>兼容命名：等价于 PRM=1。</summary>
    public bool ClientInitiated => Prm;

    /// <summary>D5 分帧标识：1 = APDU 片段（本模拟器不重组，仅透传标记）。</summary>
    public bool Segmented => (Control & 0x20) != 0;

    /// <summary>D3 扰码标志 SC：1 = 链路用户数据按字节加 33H 传输。</summary>
    public bool Scrambled => (Control & 0x08) != 0;

    /// <summary>控制域功能码（D2..D0）：0x01 链路管理，0x03 用户数据。</summary>
    public int ControlFunction => Control & 0x07;

    public bool IsLinkManagement => ControlFunction == Dlt698Framing.ControlFunctionLink || Service is 0x01 or 0x81;

    /// <summary>内层服务子类型（本模拟器实现 [1] 单对象 Normal 子类型）。</summary>
    public byte SubType { get; init; } = Dlt698Framing.NormalSubType;

    /// <summary>是否携带非零时间标签（模拟器仅支持时间标签=00 的无时间标签帧）。</summary>
    public bool TimeTagPresent { get; init; }

    /// <summary>D7..D6：0 单地址，1 通配地址，2 组地址，3 广播地址。</summary>
    public int AddressType => (AddressDescriptor >> 6) & 0x03;

    public int LogicalAddressField => (AddressDescriptor >> 4) & 0x03;

    public bool IsResponse => Service is >= 0x80 and not 0x01;

    public bool Success => Dar == 0;

    /// <summary>去掉响应标志（0x85→0x05，0x86→0x06），用于主站匹配请求服务。</summary>
    public byte RequestService => (byte)(Service == 0x85 ? 0x05 : Service == 0x86 ? 0x06 : (Service & 0x7F));

    public int Function => Service;
    public string FunctionName => Dlt698Framing.ServiceName(Service);
    public string AddressText => Dlt698Framing.AddressText(Address);
    public string OadText => Dlt698Framing.OadText(Oad);
    public string DarText => Dlt698Framing.DarText(Dar);
    public int OiOfFrame => Dlt698Framing.OiOf(Oad);
}

/// <summary>标准对象目录项（OI 取自 DL/T 698.45-2017 附录 E）。Decimals 对应标准换算指数的绝对值。</summary>
public sealed record Dlt698Object(int Oi, string Name, string Unit, int ByteCount, int Decimals)
{
    public string OiText => Oi.ToString("X4", CultureInfo.InvariantCulture);
}

/// <summary>
/// DL/T 698.45-2017 帧与 APDU 编解码（实现子集：Normal 单对象 GET/SET、REPORT 解析展示与链路管理帧解析）。
/// 依据：
/// - 5.1 帧结构：68 | L(2B 小端，bit14..15 保留，bit0..13 长度) | C | 地址域 A(SA+CA) | HCS(2B) | APDU | FCS(2B) | 16；
/// - HCS 校验 L+C+A（不含 68 与 HCS 自身），FCS 校验整帧除 68、16、FCS 自身外全部字节（含 HCS）；
///   算法均为 CRC-16/X-25（PPP FCS-16，反射多项式 0x8408，初值 0xFFFF，输出取反），低字节在前；
/// - 控制域 C（图 8）：bit7 DIR、bit6 PRM、bit5 分帧、bit4 保留、bit3 扰码 SC、bit2..bit0 功能码；
///   DIR/PRM 组合按表 2：0/1 客户机请求(43H)、1/1 服务器响应(C3H)、1/0 服务器主动上报(83H)、0/0 客户机对上报响应(03H)；
/// - APDU（表 54/55、6.3.8、6.3.9 与附录 D 编码示例）：
///   GET-Request  = 05 01 PIID OAD(4) 00；
///   SET-Request  = 06 01 PIID OAD(4) Data 00；
///   GET-Response = 85 01 PIID-ACD OAD(4) [01 Data | 00 DAR] 00 00；
///   SET-Response = 86 01 PIID-ACD OAD(4) DAR 00 00；
///   其中首字节为服务 CHOICE 标签，01 为 Normal 单对象子类型标签，末尾 00 为可选时间标签/跟随上报信息域为空；
/// - A-XDR 多字节整数与 date_time_s 年份均为高字节在前（大端），date_time_s 为 1C + 年(2) 月 日 时 分 秒（无长度字节）。
/// </summary>
public static class Dlt698Framing
{
    public const byte Start = 0x68;
    public const byte End = 0x16;
    public const byte Preamble = 0xFE;

    public const int ControlFunctionLink = 0x01;
    public const int ControlFunctionData = 0x03;

    /// <summary>Normal 单对象子类型 CHOICE 标签 [1]。</summary>
    public const byte NormalSubType = 0x01;

    /// <summary>标准值属性编号：属性 2（值/数值属性）。</summary>
    public const byte ValueProperty = 0x02;

    /// <summary>标准时钟对象 OI = 4000H（日期时间，属性 2 为 date_time_s，附录 E 表 E.5）。</summary>
    public const int ClockOi = 0x4000;

    /// <summary>标准通信地址对象 OI = 4001H（octet-string，附录 E 表 E.5 / 附录 D.3.1）。</summary>
    public const int MeterAddressOi = 0x4001;

    // A-XDR 数据类型标签（表 24 / 表 25）
    public const byte TagNull = 0x00;
    public const byte TagArray = 0x01;
    public const byte TagBool = 0x03;
    public const byte TagDoubleLong = 0x05;
    public const byte TagDoubleLongUnsigned = 0x06;
    public const byte TagOctetString = 0x09;
    public const byte TagInteger = 0x0F;
    public const byte TagLong = 0x10;
    public const byte TagUnsigned = 0x11;
    public const byte TagLongUnsigned = 0x12;
    public const byte TagEnum = 0x16;
    public const byte TagDateTime = 0x19;
    public const byte TagDateTimeS = 0x1C;

    /// <summary>内置标准对象目录（OI 均出自附录 E；点表 IoA 与 OI 一致）。</summary>
    public static readonly Dlt698Object[] KnownObjects =
    [
        new(0x0000, "组合有功电能", "kWh", 4, 2),   // 附录 E.1：double-long，换算 -2
        new(0x0010, "正向有功电能", "kWh", 4, 2),   // 附录 E.1：double-long-unsigned，换算 -2
        new(0x0020, "反向有功电能", "kWh", 4, 2),   // 附录 E.1：double-long-unsigned，换算 -2
        new(0x2000, "电压",        "V",   2, 1),   // 附录 E.3：long-unsigned，V，换算 -1
        new(0x2001, "电流",        "A",   4, 3),   // 附录 E.3：double-long，A，换算 -3
        new(0x2004, "有功功率",     "W",   4, 1),   // 附录 E.3：double-long，W，换算 -1
        new(0x200A, "功率因数",     "",    2, 3),   // 附录 E.3：long，无单位，换算 -3
        new(0x4000, "日期时间",     "",    7, 0),   // 附录 E.5：date_time_s
        new(0x4001, "通信地址",     "",    6, 0),   // 附录 E.5：octet-string（压缩 BCD）
    ];

    public static Dlt698Object? FindObject(int oi) => KnownObjects.FirstOrDefault(o => o.Oi == oi);

    public static string NameOf(int oi) => FindObject(oi)?.Name ?? $"对象 {oi:X4}";

    public static string Hex(ReadOnlySpan<byte> bytes) => Convert.ToHexString(bytes);

    public static string ServiceName(int service) => service switch
    {
        0x01 => "LINK-Request 链路管理请求",
        0x81 => "LINK-Response 链路管理应答",
        0x05 => "GET-Request 读对象",
        0x85 => "GET-Response 读对象应答",
        0x06 => "SET-Request 设置对象",
        0x86 => "SET-Response 设置对象应答",
        0x88 => "REPORT-Notification 事件上报",
        0xEE => "ERROR-Response 异常响应",
        _ => $"服务 0x{service:X2}"
    };

    /// <summary>DAR 枚举文本（标准 6.3.3.11 表 34 常用取值）。</summary>
    public static string DarText(byte dar) => dar switch
    {
        0 => "成功",
        1 => "硬件失效",
        2 => "暂时失效",
        3 => "拒绝读写",
        4 => "对象未定义",
        5 => "对象接口类不符合",
        6 => "对象不存在",
        7 => "类型不匹配",
        8 => "越界",
        9 => "数据块不可用",
        15 => "密码错/未授权",
        20 => "安全认证不匹配",
        32 => "时间标签无效",
        33 => "请求超时",
        255 => "其他错误",
        _ => $"DAR={dar}"
    };

    // ---------------------------------------------------------------- 校验（附录 A：PPP FCS-16 / CRC-16-X25）

    /// <summary>CRC-16/X-25：反射多项式 0x8408，初值 0xFFFF，结果取反 0xFFFF；低字节在前存储。</summary>
    public static ushort Crc16(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;
        foreach (byte b in data)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc & 0x0001) != 0 ? (ushort)((crc >> 1) ^ 0x8408) : (ushort)(crc >> 1);
        }
        return (ushort)(crc ^ 0xFFFF);
    }

    // ---------------------------------------------------------------- 控制域 / 地址 / OAD

    /// <summary>
    /// 构造控制域 C：bit7 DIR、bit6 PRM、bit5 分帧、bit4 保留=0、bit3 SC 扰码、bit2..0 功能码。
    /// fromServer=false（客户机请求）→ PRM=1（0x43）；fromServer=true 且 serverResponse!=false（服务器响应）→ PRM=1（0xC3）；
    /// 服务器主动上报传 serverResponse:false → PRM=0（0x83）。
    /// </summary>
    public static byte BuildControl(bool fromServer, int function = ControlFunctionData, bool segmented = false,
        bool scramble = false, bool? serverResponse = null)
    {
        bool prm = !fromServer || (serverResponse ?? true);
        return (byte)((fromServer ? 0x80 : 0x00) | (prm ? 0x40 : 0x00) |
                      (segmented ? 0x20 : 0x00) | (scramble ? 0x08 : 0x00) | (function & 0x07));
    }

    /// <summary>
    /// 解析 SA 地址文本为压缩 BCD 字节序列（高位在前，每 2 个字符 1 字节）。
    /// 奇数位在末字节低 4 位补 F（符合标准图 12），空串归零为单字节 0x00，最长 16 字节。
    /// </summary>
    public static byte[] ParseAddress(string? address)
    {
        var hex = new string((address ?? string.Empty).Where(Uri.IsHexDigit).Take(32).ToArray()).ToUpperInvariant();
        if (hex.Length == 0) return [0x00];
        if (hex.Length % 2 != 0) hex += "F";
        var bytes = new byte[hex.Length / 2];
        for (int i = 0; i < bytes.Length; i++)
            bytes[i] = byte.Parse(hex.AsSpan(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return bytes;
    }

    /// <summary>地址域描述符（图 10）：bit7..6 地址类型，bit5..4 逻辑地址，bit3..0 = 地址字节数 - 1（0..15 对应 1..16B）。</summary>
    public static byte BuildAddressDescriptor(int addressLength, int addressType = 0, int logicalAddress = 0) =>
        (byte)(((addressType & 0x03) << 6) | ((logicalAddress & 0x03) << 4) | ((addressLength - 1) & 0x0F));

    public static int AddressLengthOf(byte descriptor) => (descriptor & 0x0F) + 1;

    public static string AddressText(ReadOnlySpan<byte> bytes) => Hex(bytes);

    /// <summary>解析客户机地址 CA 为 1 字节无符号整数（0..255，0 表示不关注）。</summary>
    public static byte ParseClientAddress(string? ca)
    {
        var hex = new string((ca ?? string.Empty).Where(Uri.IsHexDigit).Take(2).ToArray());
        return hex.Length == 0 ? (byte)0 : byte.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }

    /// <summary>OAD = OI(2B 高字节在前) + 属性标识及特征(1B，值属性=02H) + 属性内元素索引(1B，默认 00H 全部内容)。</summary>
    public static byte[] BuildOad(int oi, byte property = ValueProperty, byte index = 0) => new[]
    {
        (byte)((oi >> 8) & 0xFF), (byte)(oi & 0xFF), property, index
    };

    public static int OiOf(ReadOnlySpan<byte> oad) => oad.Length < 2 ? 0 : (oad[0] << 8) | oad[1];

    public static string OadText(ReadOnlySpan<byte> oad) => oad.Length < 4
        ? string.Empty
        : $"{OiOf(oad):X4}/{oad[2]:X2}/{oad[3]:X2}";

    // ---------------------------------------------------------------- 组帧（链路层 + APDU）

    public static byte[] BuildFrame(string serverAddress, byte clientAddress, byte[] apdu,
        bool fromServer = false, int frameFunction = -1, bool segmented = false,
        bool preamble = false, bool? serverResponse = null, bool scramble = false)
    {
        if (apdu.Length < 2) throw new ArgumentException("APDU 长度不足", nameof(apdu));
        int func = frameFunction >= 0 ? frameFunction
            : apdu[0] is 0x01 or 0x81 ? ControlFunctionLink : ControlFunctionData;

        byte control;
        if (func == ControlFunctionLink)
        {
            // 附录 D.1 预连接帧示例：请求 C=81H（DIR=1 PRM=0 功能码 1），响应 C=01H
            control = (byte)(fromServer ? 0x01 : 0x81);
        }
        else
        {
            control = BuildControl(fromServer, func, segmented, scramble, serverResponse);
        }

        byte[] payload = scramble
            ? apdu.Select(b => (byte)((b + 0x33) & 0xFF)).ToArray()
            : apdu.ToArray();

        var sa = ParseAddress(serverAddress);
        int addressFieldLength = 1 + sa.Length + 1 + 2; // SA 描述符 + SA + CA + HCS
        int length = 2 + 1 + addressFieldLength + payload.Length + 2; // L 自身 + C + 地址域/HCS + APDU + FCS
        if (length > 0x3FFF) throw new ArgumentException("帧长度超出 698 长度域 14 位上限", nameof(apdu));

        int prefix = preamble ? 1 : 0;
        var frame = new byte[prefix + length + 2]; // 68(1) + L(含自身) + 16(1)
        int p = prefix;
        frame[p++] = Start;
        frame[p++] = (byte)(length & 0xFF);
        frame[p++] = (byte)((length >> 8) & 0xFF);
        frame[p++] = control;
        int headerStart = p - 3; // 从长度域首字节起算校验
        frame[p++] = BuildAddressDescriptor(sa.Length);
        sa.CopyTo(frame, p); p += sa.Length;
        frame[p++] = clientAddress;

        int headerEnd = p;
        ushort hcs = Crc16(frame.AsSpan(headerStart, headerEnd - headerStart));
        frame[p++] = (byte)(hcs & 0xFF);
        frame[p++] = (byte)(hcs >> 8);

        payload.CopyTo(frame, p); p += payload.Length;

        ushort fcs = Crc16(frame.AsSpan(headerStart, p - headerStart)); // 覆盖 L+C+A+HCS+链路用户数据
        frame[p++] = (byte)(fcs & 0xFF);
        frame[p++] = (byte)(fcs >> 8);
        frame[p] = End;
        return frame;
    }

    /// <summary>客户机请求 APDU（表 64/78 与附录 D）：GET=05 01 PIID OAD 00，SET=06 01 PIID OAD Data 00。</summary>
    public static byte[] BuildRequestApdu(Dlt698Service service, byte piid, ReadOnlySpan<byte> oad, ReadOnlySpan<byte> data = default)
    {
        if (oad.Length != 4) throw new ArgumentException("OAD 必须为 4 字节", nameof(oad));
        byte svc = (byte)((byte)service & 0x7F);
        var apdu = new byte[8 + data.Length];
        apdu[0] = svc;
        apdu[1] = NormalSubType;
        apdu[2] = piid;
        oad.CopyTo(apdu.AsSpan(3, 4));
        data.CopyTo(apdu.AsSpan(7));
        apdu[^1] = 0x00; // TimeTag OPTIONAL：00 表示没有时间标签
        return apdu;
    }

    /// <summary>
    /// 服务器响应 APDU（附录 D.3.1 / D.4.1）：
    /// GET-Response=85 01 PIID-ACD OAD [01 Data | 00 DAR] 00 00；
    /// SET-Response=86 01 PIID-ACD OAD DAR 00 00；
    /// 单对象事件上报（REPORT-Notification 子集）=88 01 PIID-ACD 01 OAD 01 Data 00。
    /// </summary>
    public static byte[] BuildResponseApdu(Dlt698Service service, byte piid, ReadOnlySpan<byte> oad, byte dar = 0, ReadOnlySpan<byte> data = default)
    {
        if (oad.Length != 4) throw new ArgumentException("OAD 必须为 4 字节", nameof(oad));
        byte req = (byte)((byte)service & 0x7F);
        if (req == 0x05)
        {
            var result = dar == 0
                ? new[] { (byte)0x01 }.Concat(data.ToArray()).ToArray()
                : new[] { (byte)0x00, dar };
            var apdu = new List<byte> { 0x85, NormalSubType, piid };
            apdu.AddRange(oad.ToArray());
            apdu.AddRange(result);
            apdu.AddRange(new byte[] { 0x00, 0x00 });
            return apdu.ToArray();
        }
        if (req == 0x88)
        {
            var apdu = new List<byte> { 0x88, NormalSubType, piid, 0x01 };
            apdu.AddRange(oad.ToArray());
            apdu.Add(0x01);
            apdu.AddRange(data.ToArray());
            apdu.Add(0x00);
            return apdu.ToArray();
        }

        var set = new byte[10];
        set[0] = 0x86;
        set[1] = NormalSubType;
        set[2] = piid;
        oad.CopyTo(set.AsSpan(3, 4));
        set[7] = dar;
        return set;
    }

    public static byte[] BuildRequest(string serverAddress, byte clientAddress, Dlt698Service service, byte piid,
        ReadOnlySpan<byte> oad, ReadOnlySpan<byte> data = default, int frameFunction = -1) =>
        BuildFrame(serverAddress, clientAddress, BuildRequestApdu(service, piid, oad, data),
            fromServer: false, frameFunction: frameFunction);

    public static byte[] BuildResponse(string serverAddress, byte clientAddress, Dlt698Service service, byte piid,
        ReadOnlySpan<byte> oad, byte dar = 0, ReadOnlySpan<byte> data = default, int frameFunction = -1)
    {
        bool report = (byte)service == 0x88;
        return BuildFrame(serverAddress, clientAddress, BuildResponseApdu(service, piid, oad, dar, data),
            fromServer: true, frameFunction: frameFunction, serverResponse: report ? false : true);
    }

    /// <summary>链路管理预连接请求 APDU（表 57 / 附录 D.1.2）：01 PIID-ACD 请求类型(0登录/1心跳/2退出) 心跳周期(u16大端) date_time(10B，不带类型标签)。</summary>
    public static byte[] BuildLinkRequestApdu(byte piid, byte requestType = 1, ushort heartbeatSeconds = 180)
    {
        var apdu = new byte[15];
        apdu[0] = 0x01;
        apdu[1] = piid;
        apdu[2] = requestType;
        apdu[3] = (byte)(heartbeatSeconds >> 8);
        apdu[4] = (byte)(heartbeatSeconds & 0xFF);
        WriteDateTime10(DateTime.Now, apdu.AsSpan(5, 10));
        return apdu;
    }

    public static byte[] BuildLinkRequest(string serverAddress, byte clientAddress, byte piid,
        byte requestType = 1, ushort heartbeatSeconds = 180) =>
        BuildFrame(serverAddress, clientAddress, BuildLinkRequestApdu(piid, requestType, heartbeatSeconds),
            fromServer: false, frameFunction: ControlFunctionLink);

    /// <summary>链路管理响应 APDU（表 58 / 附录 D.1.1）：81 PIID Result(80H 可信成功) 请求时间/收到时间/响应时间(各 10B)。</summary>
    public static byte[] BuildLinkResponse(string serverAddress, byte clientAddress, byte piid) =>
        BuildFrame(serverAddress, clientAddress, BuildLinkResponseApdu(piid), fromServer: true,
            frameFunction: ControlFunctionLink);

    private static byte[] BuildLinkResponseApdu(byte piid)
    {
        var apdu = new byte[33];
        apdu[0] = 0x81;
        apdu[1] = piid;
        apdu[2] = 0x80; // bit7 时钟可信=1，结果位 0=成功
        var now = DateTime.Now;
        WriteDateTime10(now, apdu.AsSpan(3, 10));
        WriteDateTime10(now, apdu.AsSpan(13, 10));
        WriteDateTime10(now, apdu.AsSpan(23, 10));
        return apdu;
    }

    // ---------------------------------------------------------------- 解帧

    /// <summary>
    /// 从字节流切出一帧并校验 HCS/FCS、解扰码与解析 APDU 字段。
    /// 返回 null 时 consumed 为可安全丢弃的前导字节数：未收满返回 0，垃圾字节返回跳过数，链路坏帧返回 1（重同步）；CRC 正确但 APDU 不属于支持子集时跳过整帧。
    /// </summary>
    public static Dlt698Frame? TryExtract(ReadOnlySpan<byte> buffer, out int consumed)
    {
        consumed = 0;
        int start = buffer.IndexOf(Start);
        if (start < 0) { consumed = buffer.Length; return null; }
        if (start > 0) { consumed = start; return null; }
        if (buffer.Length < 3) return null;

        int length = buffer[1] | (buffer[2] << 8);
        if (length > 0x3FFF || length < 16) { consumed = 1; return null; }
        int total = length + 2;
        if (buffer.Length < total) return null;
        if (buffer[total - 1] != End) { consumed = 1; return null; }

        int p = 3;
        byte control = buffer[p++];
        byte desc = buffer[p++];
        int saLen = AddressLengthOf(desc);
        int addrEnd = p + saLen + 1;
        int hcsPos = addrEnd;
        int fcsPos = total - 3;
        if (fcsPos - (addrEnd + 2) < 2) { consumed = 1; return null; }

        int headerStart = 1;
        ushort storedHcs = (ushort)(buffer[hcsPos] | (buffer[hcsPos + 1] << 8));
        if (Crc16(buffer[headerStart..hcsPos]) != storedHcs) { consumed = 1; return null; }
        ushort storedFcs = (ushort)(buffer[fcsPos] | (buffer[fcsPos + 1] << 8));
        if (Crc16(buffer[headerStart..fcsPos]) != storedFcs) { consumed = 1; return null; }

        byte[] rawApdu = buffer[(addrEnd + 2)..fcsPos].ToArray();
        byte[] apdu = ((control & 0x08) != 0)
            ? rawApdu.Select(b => (byte)((b - 0x33) & 0xFF)).ToArray()
            : rawApdu;

        var address = buffer.Slice(p, saLen).ToArray();
        byte clientAddress = buffer[p + saLen];

        if (!TryParseApdu(control, apdu, out byte service, out byte subType, out byte piid,
                out byte[] oad, out byte dar, out byte[] data, out bool timeTagPresent))
        {
            consumed = total; // 链路边界与 CRC 已确认，整帧跳过避免误同步帧内字节
            return null;
        }

        consumed = total;
        return new Dlt698Frame(control, desc, address, clientAddress, service, piid, oad, dar, data, buffer[..total].ToArray())
        {
            SubType = subType,
            TimeTagPresent = timeTagPresent
        };
    }

    private static bool TryParseApdu(byte control, byte[] apdu, out byte service, out byte subType, out byte piid,
        out byte[] oad, out byte dar, out byte[] data, out bool timeTagPresent)
    {
        service = apdu.Length > 0 ? apdu[0] : (byte)0;
        subType = apdu.Length > 1 ? apdu[1] : (byte)0;
        piid = 0;
        oad = Array.Empty<byte>();
        dar = 0;
        data = Array.Empty<byte>();
        timeTagPresent = false;

        if ((control & 0x07) == ControlFunctionLink || service is 0x01 or 0x81)
        {
            if (apdu.Length < 3) return false;
            piid = apdu[1];
            data = apdu[2..];
            return true;
        }

        if (apdu.Length < 8 || subType != NormalSubType) return false; // 仅支持 [1] 单对象 Normal 子类型
        piid = apdu[2];
        oad = apdu[3..7];

        switch (service)
        {
            case 0x05:
                data = Array.Empty<byte>();
                timeTagPresent = apdu.Length > 7 && apdu[^1] != 0x00;
                return true;

            case 0x06:
            {
                var tail = apdu.AsSpan(7);
                if (!TryMeasureData(tail, out int used))
                {
                    if (tail.Length < 2) return false;
                    data = tail[..^1].ToArray();
                }
                else
                {
                    data = tail[..used].ToArray();
                }
                timeTagPresent = apdu[^1] != 0x00;
                return true;
            }

            case 0x85:
            {
                if (apdu.Length < 11) return false;
                byte choice = apdu[7];
                if (choice == 0x00)
                {
                    dar = apdu[8];
                    data = Array.Empty<byte>();
                    return true;
                }
                if (choice == 0x01)
                {
                    dar = 0;
                    var d = apdu.AsSpan(8);
                    data = TryMeasureData(d, out int used) ? d[..used].ToArray() : d[..^2].ToArray();
                    return true;
                }
                return false;
            }

            case 0x86:
            {
                if (apdu.Length < 10) return false;
                dar = apdu[7];
                data = Array.Empty<byte>();
                timeTagPresent = apdu[^1] != 0x00;
                return true;
            }

            case 0x88:
            {
                if (apdu.Length < 12) return false;
                oad = apdu[4..8];
                byte choice = apdu[8];
                if (choice != 0x01) { dar = apdu[9]; return true; }
                var d = apdu.AsSpan(9);
                data = TryMeasureData(d, out int used) ? d[..used].ToArray() : d[..^1].ToArray();
                return true;
            }

            default:
                return false;
        }
    }

    /// <summary>计算 A-XDR 类型数据（含类型标签）的总字节数，用于精确剥离尾随的时间标签/跟随上报字节。</summary>
    public static bool TryMeasureData(ReadOnlySpan<byte> src, out int size)
    {
        size = 0;
        if (src.Length < 1) return false;
        switch (src[0])
        {
            case TagNull:
                size = 1; return true;
            case TagBool:
            case TagUnsigned:
            case TagInteger:
            case TagEnum:
                if (src.Length < 2) return false;
                size = 2; return true;
            case TagLong:
            case TagLongUnsigned:
                if (src.Length < 3) return false;
                size = 3; return true;
            case TagDoubleLong:
            case TagDoubleLongUnsigned:
                if (src.Length < 5) return false;
                size = 5; return true;
            case TagOctetString:
                if (src.Length < 2 || (src[1] & 0x80) != 0 || src.Length < 2 + src[1]) return false;
                size = 2 + src[1]; return true;
            case 0x1B: // time：固定 3 字节值
                if (src.Length < 4) return false;
                size = 4; return true;
            case 0x1A: // date：固定 5 字节值
                if (src.Length < 6) return false;
                size = 6; return true;
            case TagDateTimeS: // date_time_s：固定 7 字节值（octet-string(SIZE(7)) 无长度字节）
                if (src.Length < 8) return false;
                size = 8; return true;
            case TagDateTime: // date_time：固定 10 字节值
                if (src.Length < 11) return false;
                size = 11; return true;
            default:
                return false;
        }
    }

    // ---------------------------------------------------------------- 值编解码（A-XDR）

    /// <summary>对象属性 2 的首选 A-XDR 标签（按附录 E 各 OI 定义的数据类型）。</summary>
    public static byte PreferredTag(int oi) => oi switch
    {
        0x0000 => TagDoubleLong,
        0x2000 => TagLongUnsigned,
        0x2001 => TagDoubleLong,
        0x2004 => TagDoubleLong,
        0x200A => TagLong,
        0x4000 => TagDateTimeS,
        0x4001 => TagOctetString,
        _ => TagDoubleLongUnsigned
    };

    /// <summary>
    /// 编码 A-XDR 类型数据：
    /// - 整数采用大端（高字节在前），如 220.0V（换算 -1 → 2200=0x0898）编码为 12 08 98；
    /// - date_time_s = 1C + 年(2B 大端) + 月 日 时 分 秒（各 1B 十六进制数值）；
    /// - 通信地址等 octet-string = 09 + 字节长度 + 压缩 BCD 字节。
    /// </summary>
    public static byte[] EncodeValue(int oi, string value)
    {
        if (oi == ClockOi) return EncodeDateTime(value);
        if (oi == MeterAddressOi) return EncodeBcdOctetString(value);

        var obj = FindObject(oi);
        int decimals = obj?.Decimals ?? 0;
        double number = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        long scaled = (long)Math.Round(number * Math.Pow(10, decimals), MidpointRounding.AwayFromZero);
        byte tag = PreferredTag(oi);

        if (tag == TagLongUnsigned && scaled is >= 0 and <= 0xFFFF)
            return [tag, (byte)((scaled >> 8) & 0xFF), (byte)(scaled & 0xFF)];
        if (tag == TagLong && scaled is >= short.MinValue and <= short.MaxValue)
            return [tag, (byte)((scaled >> 8) & 0xFF), (byte)(scaled & 0xFF)];
        if (tag == TagLongUnsigned || tag == TagLong) tag = TagDoubleLong;

        if (scaled >= 0 && scaled <= uint.MaxValue && tag != TagDoubleLong)
        {
            uint u = (uint)scaled;
            return [TagDoubleLongUnsigned, (byte)(u >> 24), (byte)(u >> 16), (byte)(u >> 8), (byte)u];
        }
        int s = (int)Math.Clamp(scaled, int.MinValue, int.MaxValue);
        return [TagDoubleLong, (byte)(s >> 24), (byte)(s >> 16), (byte)(s >> 8), (byte)s];
    }

    /// <summary>解码 A-XDR 类型数据（整数支持 05/06/12/10/11 标签，统一按大端读取）。</summary>
    public static bool TryDecodeValue(int oi, ReadOnlySpan<byte> payload, out string value)
    {
        value = string.Empty;
        if (payload.Length == 0) return false;
        if (oi == ClockOi || payload[0] == TagDateTimeS) return TryDecodeDateTime(payload, out value);
        if (payload[0] == TagOctetString) return TryDecodeBcdOctetString(payload, out value);

        long scaled;
        switch (payload[0])
        {
            case TagDoubleLongUnsigned:
                if (payload.Length < 5) return false;
                scaled = (long)((uint)payload[1] << 24 | (uint)payload[2] << 16 | (uint)payload[3] << 8 | payload[4]);
                break;
            case TagDoubleLong:
                if (payload.Length < 5) return false;
                scaled = (int)((uint)payload[1] << 24 | (uint)payload[2] << 16 | (uint)payload[3] << 8 | payload[4]);
                break;
            case TagLongUnsigned:
                if (payload.Length < 3) return false;
                scaled = (ushort)((payload[1] << 8) | payload[2]);
                break;
            case TagLong:
                if (payload.Length < 3) return false;
                scaled = (short)((payload[1] << 8) | payload[2]);
                break;
            case TagUnsigned:
                if (payload.Length < 2) return false;
                scaled = payload[1];
                break;
            default:
                return false;
        }
        var obj = FindObject(oi);
        int decimals = obj?.Decimals ?? 0;
        value = (scaled / Math.Pow(10, decimals)).ToString("F" + decimals, CultureInfo.InvariantCulture);
        return true;
    }

    public static string DecodeValue(int oi, ReadOnlySpan<byte> payload) =>
        TryDecodeValue(oi, payload, out var value) ? value : "--";

    public static string Describe(ReadOnlySpan<byte> oad, ReadOnlySpan<byte> payload)
    {
        if (oad.Length < 4) return $"链路参数 = {Convert.ToHexString(payload)}";
        int oi = OiOf(oad);
        var obj = FindObject(oi);
        string name = obj?.Name ?? $"对象 {oi:X4}";
        string unit = string.IsNullOrEmpty(obj?.Unit) ? string.Empty : $" {obj.Unit}";
        return $"{name} = {DecodeValue(oi, payload)}{unit}";
    }

    public static string FormatHex(ReadOnlySpan<byte> bytes) =>
        string.Join(" ", bytes.ToArray().Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));

    // ---------------------------------------------------------------- 私有编码辅助

    private static byte[] EncodeDateTime(string value)
    {
        if (!DateTime.TryParse(value, CultureInfo.CurrentCulture, DateTimeStyles.None, out var dt)) dt = DateTime.Now;
        return
        [
            TagDateTimeS,
            (byte)(dt.Year >> 8), (byte)(dt.Year & 0xFF),
            (byte)dt.Month, (byte)dt.Day, (byte)dt.Hour, (byte)dt.Minute, (byte)dt.Second
        ];
    }

    private static bool TryDecodeDateTime(ReadOnlySpan<byte> payload, out string value)
    {
        value = string.Empty;
        if (payload.Length < 8 || payload[0] != TagDateTimeS) return false;
        int year = (payload[1] << 8) | payload[2];
        value = $"{year:D4}-{payload[3]:D2}-{payload[4]:D2} {payload[5]:D2}:{payload[6]:D2}:{payload[7]:D2}";
        return true;
    }

    private static void WriteDateTime10(DateTime dt, Span<byte> dest)
    {
        dest.Clear();
        dest[0] = (byte)(dt.Year >> 8);
        dest[1] = (byte)(dt.Year & 0xFF);
        dest[2] = (byte)dt.Month;
        dest[3] = (byte)dt.Day;
        dest[4] = (byte)(dt.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)dt.DayOfWeek);
        dest[5] = (byte)dt.Hour;
        dest[6] = (byte)dt.Minute;
        dest[7] = (byte)dt.Second;
        ushort ms = (ushort)dt.Millisecond;
        dest[8] = (byte)(ms >> 8);
        dest[9] = (byte)(ms & 0xFF);
    }

    private static byte[] EncodeBcdOctetString(string value)
    {
        string digits = new string((value ?? string.Empty).Where(char.IsAsciiDigit).Take(32).ToArray());
        if (digits.Length % 2 != 0) digits = "0" + digits;
        int n = digits.Length / 2;
        var result = new byte[2 + n];
        result[0] = TagOctetString;
        result[1] = (byte)n;
        for (int i = 0; i < n; i++)
            result[2 + i] = (byte)((digits[i * 2] - '0') << 4 | (digits[i * 2 + 1] - '0'));
        return result;
    }

    private static bool TryDecodeBcdOctetString(ReadOnlySpan<byte> payload, out string value)
    {
        value = string.Empty;
        if (payload.Length < 2 || payload[0] != TagOctetString || (payload[1] & 0x80) != 0 || payload.Length < 2 + payload[1])
            return false;
        var sb = new StringBuilder(payload[1] * 2);
        bool allDigits = true;
        for (int i = 0; i < payload[1]; i++)
        {
            byte b = payload[2 + i];
            int hi = b >> 4, lo = b & 0x0F;
            if (hi > 9 || lo > 9) allDigits = false;
            sb.Append(hi.ToString("X", CultureInfo.InvariantCulture)).Append(lo.ToString("X", CultureInfo.InvariantCulture));
        }
        value = allDigits ? sb.ToString() : Convert.ToHexString(payload.Slice(2, payload[1]));
        return true;
    }
}
