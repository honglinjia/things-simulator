using System.Globalization;
using System.Text;

namespace ThingsSimulator.Protocols.Dlt;

/// <summary>一帧已解析的 DL/T 698.45 报文（教学简化模型）。</summary>
public sealed record Dlt698Frame(byte Control, byte[] Address, byte[] Oad, byte[] Data)
{
    public bool FromSlave => (Control & 0x80) != 0;
    public bool Abnormal => (Control & 0x40) != 0;
    public int Function => Control & 0x3F;
    public string FunctionName => Dlt698Framing.FunctionName(Function);
    public string AddressText => Dlt698Framing.Hex(Address);
    public string OadText => Dlt698Framing.OadText(Oad);
    public int OiOfFrame => Dlt698Framing.OiOf(Oad);
    public byte[] Raw { get; init; } = Array.Empty<byte>();
}

/// <summary>对象标识定义。IoA 与 OI 一致，便于复用通用点表界面。</summary>
public sealed record Dlt698Object(int Oi, string Name, string Unit, int ByteCount, int Decimals)
{
    public string OiText => Oi.ToString("X4", CultureInfo.InvariantCulture);
}

/// <summary>
/// DL/T 698.45 面向对象数据交换帧编解码（教学简化实现）。
/// 帧格式：68 L1 L2 C A… OAD(4) DATA… CS 16
/// - L 为 C + 地址 + OAD + DATA 的字节数；CS 为 68/L1/L2/后续所有字节的算术和（模 256）。
/// - OAD = OI(2) + 属性标识 PI(1) + 索引(1)，本模拟器只演示属性 0（值）。
/// - 控制码低 6 位为功能码，D7 表示从站发出，D6 表示异常应答。
/// </summary>
public static class Dlt698Framing
{
    public const byte Start = 0x68;
    public const byte End = 0x16;

    /// <summary>内置对象目录：OI 采用教学示例值，名称/单位贴近 698 常用采集对象。</summary>
    public static readonly Dlt698Object[] KnownObjects =
    {
        new(0x0001, "组合有功总电能", "kWh",  4, 2),
        new(0x0002, "正向有功总电能", "kWh",  4, 2),
        new(0x0003, "反向有功总电能", "kWh",  4, 2),
        new(0x0010, "A 相电压",       "V",    2, 1),
        new(0x0011, "B 相电压",       "V",    2, 1),
        new(0x0012, "C 相电压",       "V",    2, 1),
        new(0x0020, "A 相电流",       "A",    2, 3),
        new(0x0021, "B 相电流",       "A",    2, 3),
        new(0x0022, "C 相电流",       "A",    2, 3),
        new(0x0030, "瞬时总有功功率", "kW",   3, 1),
        new(0x0040, "总功率因数",     "",     2, 3),
        new(0x00FF, "日期及时间",     "",     6, 0)
    };

    public static Dlt698Object? FindObject(int oi) => KnownObjects.FirstOrDefault(o => o.Oi == oi);

    public static string NameOf(int oi) => FindObject(oi)?.Name ?? $"对象 {oi:X4}";

    public static string Hex(ReadOnlySpan<byte> bytes) => Convert.ToHexString(bytes);

    public static string FunctionName(int code) => code switch
    {
        0x01 => "读对象",
        0x02 => "读对象应答",
        0x03 => "写对象",
        0x04 => "写对象应答",
        0x05 => "事件上报",
        0x06 => "链路心跳",
        _ => $"功能码 {code:X2}"
    };

    // ---------------------------------------------------------------- 地址 / OAD

    /// <summary>本模拟器统一使用 2 字节逻辑地址；非法字符按 0 处理，不足补 0，超出取末 4 位。</summary>
    public static byte[] ParseAddress(string? address)
    {
        var hex = new string((address ?? string.Empty).Where(Uri.IsHexDigit).Take(4).ToArray()).ToUpperInvariant();
        hex = hex.PadLeft(4, '0');
        return new[]
        {
            byte.Parse(hex.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(hex.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
        };
    }

    public static string AddressText(ReadOnlySpan<byte> bytes) => Hex(bytes);

    /// <summary>OI + 属性 PI + 索引 → OAD 四字节。</summary>
    public static byte[] BuildOad(int oi, byte property = 0, byte index = 0) => new[]
    {
        (byte)((oi >> 8) & 0xFF), (byte)(oi & 0xFF), property, index
    };

    public static int OiOf(ReadOnlySpan<byte> oad) => oad.Length < 2 ? 0 : (oad[0] << 8) | oad[1];

    public static string OadText(ReadOnlySpan<byte> oad) => oad.Length < 4
        ? string.Empty
        : $"{OiOf(oad):X4}/{oad[2]:X2}/{oad[3]:X2}";

    // ---------------------------------------------------------------- 组帧 / 解帧

    public static byte[] Build(string address, byte control, ReadOnlySpan<byte> oad,
        ReadOnlySpan<byte> payload = default)
    {
        var addr = ParseAddress(address);
        var body = new byte[1 + addr.Length + oad.Length + payload.Length];
        int p = 0;
        body[p++] = control;
        addr.CopyTo(body, p); p += addr.Length;
        oad.CopyTo(body.AsSpan(p)); p += oad.Length;
        payload.CopyTo(body.AsSpan(p));

        var frame = new byte[4 + body.Length + 2];
        frame[0] = Start;
        frame[1] = (byte)(body.Length & 0xFF);
        frame[2] = (byte)((body.Length >> 8) & 0xFF);
        body.CopyTo(frame, 3);
        byte cs = 0;
        for (int i = 0; i < 3 + body.Length; i++) cs += frame[i];
        frame[3 + body.Length] = cs;
        frame[4 + body.Length] = End;
        return frame;
    }

    /// <summary>从字节流切出一帧；返回 null 表示尚未收满，consumed 为可丢弃的无效前导字节数。</summary>
    public static Dlt698Frame? TryExtract(ReadOnlySpan<byte> buffer, out int consumed)
    {
        consumed = 0;
        int start = buffer.IndexOf(Start);
        if (start < 0) { consumed = Math.Max(0, buffer.Length - 1); return null; }
        if (start > 0) { consumed = start; return null; }
        if (buffer.Length < 5) return null;

        int length = buffer[1] | (buffer[2] << 8);
        if (length < 7 || length > 508) { consumed = 1; return null; }
        int total = 4 + length + 1; // 68 L1 L2 + body + CS + 16
        if (buffer.Length < total) return null;
        if (buffer[total - 1] != End) { consumed = 1; return null; }

        byte cs = 0;
        for (int i = 0; i < total - 2; i++) cs += buffer[i];
        if (cs != buffer[total - 2]) { consumed = 1; return null; }

        int pos = 3;
        byte control = buffer[pos++];
        const int addrLen = 2; // 本模拟器固定 2 字节逻辑地址
        var addr = buffer.Slice(pos, addrLen).ToArray(); pos += addrLen;
        var oad = buffer.Slice(pos, 4).ToArray(); pos += 4;
        var data = buffer.Slice(pos, total - 2 - pos).ToArray();
        consumed = total;
        return new Dlt698Frame(control, addr, oad, data) { Raw = buffer[..total].ToArray() };
    }

    // ---------------------------------------------------------------- 值编解码

    /// <summary>按对象定义把界面值编码为小端定点整数；时间对象用 6 字节 BCD。</summary>
    public static byte[] EncodeValue(int oi, string value)
    {
        if (oi == 0x00FF) return EncodeDateTime(value);
        var obj = FindObject(oi);
        int bytes = obj?.ByteCount ?? 4;
        int decimals = obj?.Decimals ?? 0;
        double number = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        ulong scaled = (ulong)Math.Round(Math.Abs(number) * Math.Pow(10, decimals));
        var result = new byte[bytes];
        for (int i = 0; i < bytes; i++)
        {
            result[i] = (byte)(scaled & 0xFF);
            scaled >>= 8;
        }
        return result;
    }

    public static string DecodeValue(int oi, ReadOnlySpan<byte> payload)
    {
        if (oi == 0x00FF) return DecodeDateTime(payload);
        var obj = FindObject(oi);
        int decimals = obj?.Decimals ?? 0;
        ulong scaled = 0;
        for (int i = Math.Min(payload.Length, 8) - 1; i >= 0; i--) scaled = (scaled << 8) | payload[i];
        return (scaled / Math.Pow(10, decimals)).ToString("F" + decimals, CultureInfo.InvariantCulture);
    }

    private static byte[] EncodeDateTime(string value)
    {
        if (!DateTime.TryParse(value, CultureInfo.CurrentCulture, DateTimeStyles.None, out var dt)) dt = DateTime.Now;
        return new[]
        {
            Bcd(dt.Year % 100), Bcd(dt.Month), Bcd(dt.Day),
            Bcd(dt.Hour), Bcd(dt.Minute), Bcd(dt.Second)
        };
    }

    private static string DecodeDateTime(ReadOnlySpan<byte> b)
    {
        if (b.Length < 6) return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        return $"20{BcdText(b[0])}-{BcdText(b[1])}-{BcdText(b[2])} " +
               $"{BcdText(b[3])}:{BcdText(b[4])}:{BcdText(b[5])}";
    }

    private static byte Bcd(int n) => (byte)(((n / 10) << 4) | (n % 10));
    private static string BcdText(byte b) => $"{((b >> 4) & 0x0F)}{(b & 0x0F):X}";

    public static string Describe(ReadOnlySpan<byte> oad, ReadOnlySpan<byte> payload)
    {
        int oi = OiOf(oad);
        var obj = FindObject(oi);
        string name = obj?.Name ?? $"对象 {oi:X4}";
        string unit = string.IsNullOrEmpty(obj?.Unit) ? string.Empty : $" {obj.Unit}";
        return $"{name} = {DecodeValue(oi, payload)}{unit}";
    }

    public static string FormatHex(ReadOnlySpan<byte> bytes)
    {
        var sb = new StringBuilder(bytes.Length * 3);
        foreach (var b in bytes) sb.Append(b.ToString("X2", CultureInfo.InvariantCulture)).Append(' ');
        return sb.ToString().TrimEnd();
    }
}
