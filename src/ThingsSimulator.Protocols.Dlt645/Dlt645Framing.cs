using System.Globalization;
using System.Text;

namespace ThingsSimulator.Protocols.Dlt645;

/// <summary>一帧已解析的 645 报文：地址为 12 位十进制串，DATA 已减去 0x33。</summary>
public sealed record Dlt645Frame(string Address, byte Control, byte[] Data)
{
    /// <summary>D7：1=从站发出，0=主站发出。</summary>
    public bool FromSlave => (Control & 0x80) != 0;

    /// <summary>D6：1=异常应答，DATA 首字节为错误信息。</summary>
    public bool Abnormal => (Control & 0x40) != 0;

    /// <summary>D5：1=后续还有帧。</summary>
    public bool FollowUp => (Control & 0x20) != 0;

    public int Function => Control & 0x1F;

    public string FunctionName => Dlt645Framing.FunctionName(Function);

    /// <summary>原始帧字节（含前导），用于报文监视。</summary>
    public byte[] Raw { get; init; } = Array.Empty<byte>();
}

/// <summary>数据标识定义。IoA 为 DI 的 8 位十进制 BCD 表示（DI 02 01 01 00 → 2010100）。</summary>
public sealed record DltDataId(int IoA, string Name, string Unit, int ByteCount, int Decimals)
{
    public string DiText => IoA.ToString("D8", CultureInfo.InvariantCulture);
}

/// <summary>
/// DL/T645-2007 帧编解码。帧格式：
/// FE…FE 68 A0…A5 68 C L DATA… CS 16
/// 地址与 DATA 在帧中逐字节 +0x33；CS 为从第一个 68 到 DATA 末尾的累加和（模 256）。
/// </summary>
public static class Dlt645Framing
{
    public const byte Start = 0x68;
    public const byte End = 0x16;
    public const byte Preamble = 0xFE;
    public const byte Offset = 0x33;

    public static readonly DltDataId[] KnownDataIds =
    {
        new(0,       "组合有功总电能",   "kWh",   4, 2),
        new(10000,   "正向有功总电能",   "kWh",   4, 2),
        new(20000,   "反向有功总电能",   "kWh",   4, 2),
        new(40000,   "组合无功1总电能",  "kvarh", 4, 2),
        new(50000,   "组合无功2总电能",  "kvarh", 4, 2),
        new(2010100, "A相电压",          "V",     2, 1),
        new(2020100, "B相电压",          "V",     2, 1),
        new(2030100, "C相电压",          "V",     2, 1),
        new(2010200, "A相电流",          "A",     2, 3),
        new(2020200, "B相电流",          "A",     2, 3),
        new(2030200, "C相电流",          "A",     2, 3),
        new(2010300, "瞬时总有功功率",   "kW",    3, 1),
        new(2010400, "总功率因数",       "",      2, 3),
        new(80000,   "日期及时间",       "",      6, 0)
    };

    public static DltDataId? FindDataId(int ioa) => KnownDataIds.FirstOrDefault(d => d.IoA == ioa);

    public static string NameOf(int ioa) => FindDataId(ioa)?.Name ?? $"数据标识 {ioa:D8}";

    public static string Hex(ReadOnlySpan<byte> bytes) => Convert.ToHexString(bytes);

    // ---------------------------------------------------------------- 地址

    /// <summary>6 个原始 BCD 地址字节（低字节在前，未加 0x33）→ 12 位十进制地址串。</summary>
    public static string ParseAddress(ReadOnlySpan<byte> bcdBytes)
    {
        if (bcdBytes.Length < 6) return string.Empty;
        var sb = new StringBuilder(12);
        for (int i = 5; i >= 0; i--)
        {
            byte b = bcdBytes[i];
            sb.Append(((b >> 4) & 0x0F).ToString("X1", CultureInfo.InvariantCulture));
            sb.Append((b & 0x0F).ToString("X1", CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }

    /// <summary>12 位十进制地址串 → 6 个 BCD 地址字节（低字节在前）。</summary>
    public static byte[] AddressToBytes(string address)
    {
        var digits = new string((address ?? string.Empty).Where(char.IsDigit).Take(12).ToArray())
            .PadLeft(12, '0');
        var result = new byte[6];
        for (int i = 0; i < 6; i++)
            result[i] = (byte)(((digits[10 - i * 2] - '0') << 4) | (digits[11 - i * 2] - '0'));
        return result;
    }

    // ---------------------------------------------------------------- 数据标识

    /// <summary>DI0..DI3 → PointItem.IoA（8 位十进制 BCD，便于 CSV/工程存档）。</summary>
    public static int DiToIoA(byte di0, byte di1, byte di2, byte di3) =>
        ((di3 * 100 + di2) * 100 + di1) * 100 + di0;

    /// <summary>PointItem.IoA → DI0..DI3（帧中按此顺序发送）。</summary>
    public static byte[] IoAToDi(int ioa)
    {
        var d = Math.Clamp(ioa, 0, 99999999).ToString("D8", CultureInfo.InvariantCulture);
        return new[]
        {
            (byte)((d[6] - '0') * 10 + d[7] - '0'),
            (byte)((d[4] - '0') * 10 + d[5] - '0'),
            (byte)((d[2] - '0') * 10 + d[3] - '0'),
            (byte)((d[0] - '0') * 10 + d[1] - '0')
        };
    }

    // ---------------------------------------------------------------- 组帧 / 解帧

    public static byte[] Build(string address, byte control, ReadOnlySpan<byte> data, int preambleCount = 4)
    {
        int pre = Math.Clamp(preambleCount, 0, 32);
        var frame = new byte[pre + 12 + data.Length];
        int p = 0;
        for (; p < pre; p++) frame[p] = Preamble;

        frame[p++] = Start;
        foreach (var b in AddressToBytes(address)) frame[p++] = (byte)(b + Offset);
        frame[p++] = Start;
        frame[p++] = control;
        frame[p++] = (byte)data.Length;
        foreach (var b in data) frame[p++] = (byte)(b + Offset);

        byte cs = 0;
        for (int i = pre; i < p; i++) cs += frame[i];
        frame[p++] = cs;
        frame[p] = End;
        return frame;
    }

    /// <summary>校验整帧（可含前导 FE），成功时返回已减去 0x33 的数据域。</summary>
    public static bool TryParse(ReadOnlySpan<byte> frame, out Dlt645Frame parsed)
    {
        parsed = null!;
        int start = 0;
        while (start < frame.Length && frame[start] == Preamble) start++;
        if (start + 12 > frame.Length || frame[start] != Start || frame[start + 7] != Start)
            return false;

        int length = frame[start + 9];
        int total = start + 12 + length;
        if (frame.Length < total || frame[total - 1] != End)
            return false;

        byte cs = 0;
        for (int i = start; i < start + 10 + length; i++) cs += frame[i];
        if (cs != frame[start + 10 + length]) return false;

        var address = new byte[6];
        for (int i = 0; i < 6; i++) address[i] = (byte)(frame[start + 1 + i] - Offset);
        var data = new byte[length];
        for (int i = 0; i < length; i++) data[i] = (byte)(frame[start + 10 + i] - Offset);

        parsed = new Dlt645Frame(ParseAddress(address), frame[start + 8], data)
        {
            Raw = frame[..total].ToArray()
        };
        return true;
    }

    /// <summary>
    /// 从接收缓冲里切出一帧。返回 false 时 consumed 表示应丢弃的字节数
    /// （帧未收全时保留起点，非法帧时丢一个字节继续找 68）。
    /// </summary>
    public static bool TryExtract(ReadOnlySpan<byte> buffer, out Dlt645Frame frame, out int consumed)
    {
        frame = null!;
        consumed = 0;
        int skip = 0;
        while (skip < buffer.Length && buffer[skip] == Preamble) skip++;
        var b = buffer[skip..];
        if (b.IsEmpty) { consumed = buffer.Length; return false; }
        if (b[0] != Start) { consumed = skip + 1; return false; }
        if (b.Length < 10) return false;
        if (b[7] != Start) { consumed = skip + 1; return false; }

        int total = 12 + b[9];
        if (b.Length < total) return false;

        if (!TryParse(b[..total], out frame)) { consumed = skip + 1; return false; }
        consumed = skip + total;
        return true;
    }

    // ---------------------------------------------------------------- 功能码

    public static string FunctionName(int code) => code switch
    {
        0x01 => "读数据",
        0x02 => "读后续数据",
        0x03 => "读通讯地址",
        0x04 => "写数据",
        0x05 => "写通讯地址",
        0x06 => "广播校时",
        0x08 => "请求上报",
        0x0F => "冻结",
        0x10 => "清需量",
        0x11 => "控制命令",
        0x12 => "设置参数",
        0x13 => "需量数据",
        _ => $"0x{code:X2}"
    };

    public static string ErrorText(byte code) => code switch
    {
        0x01 => "无此数据标识",
        0x02 => "数据标识格式错误",
        0x03 => "不能识别的命令",
        0x04 => "密码错误",
        0x05 => "帧长度错误",
        0x06 => "地址错误",
        0x07 => "从站其他错误",
        _ => $"未知错误 0x{code:X2}"
    };

    public static byte[] ErrorData(byte error) => new[] { error };

    // ---------------------------------------------------------------- 数据值 BCD 编解码

    public static string DecodeValue(int ioa, ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty) return string.Empty;
        var def = FindDataId(ioa);
        if (def is { IoA: 80000 } && data.Length >= 6) return DecodeDateTime(data);

        long n = 0;
        foreach (var b in data)
        {
            int hi = (b >> 4) & 0x0F, lo = b & 0x0F;
            if (hi > 9 || lo > 9) return "BCD 非法";
            n = n * 100 + hi * 10 + lo;
        }
        int decimals = def?.Decimals ?? 0;
        if (decimals == 0) return n.ToString(CultureInfo.InvariantCulture);
        return (n / Math.Pow(10, decimals)).ToString("F" + decimals, CultureInfo.InvariantCulture);
    }

    public static byte[] EncodeValue(int ioa, string value)
    {
        var def = FindDataId(ioa);
        if (def is { IoA: 80000 }) return EncodeDateTime(value);

        int decimals = def?.Decimals ?? 0;
        int byteCount = def?.ByteCount ?? 4;
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) d = 0;
        long n = (long)Math.Round(Math.Max(0, d) * Math.Pow(10, decimals));
        long max = (long)Math.Pow(10, byteCount * 2) - 1;
        n = Math.Clamp(n, 0, max);
        var digits = n.ToString("D" + (byteCount * 2), CultureInfo.InvariantCulture);
        var result = new byte[byteCount];
        for (int i = 0; i < byteCount; i++)
            result[i] = (byte)(((digits[i * 2] - '0') << 4) | (digits[i * 2 + 1] - '0'));
        return result;
    }

    private static string DecodeDateTime(ReadOnlySpan<byte> data)
    {
        Span<int> v = stackalloc int[6];
        for (int i = 0; i < 6; i++)
        {
            int hi = (data[i] >> 4) & 0x0F, lo = data[i] & 0x0F;
            if (hi > 9 || lo > 9) return "BCD 非法";
            v[i] = hi * 10 + lo;
        }
        return $"20{v[0]:D2}-{v[1]:D2}-{v[2]:D2} {v[3]:D2}:{v[4]:D2}:{v[5]:D2}";
    }

    private static byte[] EncodeDateTime(string value)
    {
        var now = DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : DateTime.Now;
        int[] v = { now.Year % 100, now.Month, now.Day, now.Hour, now.Minute, now.Second };
        var result = new byte[6];
        for (int i = 0; i < 6; i++)
            result[i] = (byte)(((v[i] / 10) << 4) | (v[i] % 10));
        return result;
    }

    public static byte[] CurrentDateTime() => EncodeDateTime(DateTime.Now.ToString("O", CultureInfo.InvariantCulture));
}
