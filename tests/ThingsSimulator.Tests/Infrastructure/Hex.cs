using System.Globalization;

namespace ThingsSimulator.Tests.Infrastructure;

/// <summary>测试用十六进制工具：把标准报文文本转成字节序列。</summary>
public static class Hex
{
    public static byte[] Parse(string text)
    {
        var tokens = text.Split([' ', '\t', '\r', '\n', ',', '-'], StringSplitOptions.RemoveEmptyEntries);
        var bytes = new byte[tokens.Length];
        for (int i = 0; i < tokens.Length; i++)
            bytes[i] = byte.Parse(tokens[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return bytes;
    }

    public static string Format(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(bytes).Replace(" ", "");

    public static string Spaced(ReadOnlySpan<byte> bytes)
    {
        var parts = new string[bytes.Length];
        for (int i = 0; i < bytes.Length; i++)
            parts[i] = bytes[i].ToString("X2", CultureInfo.InvariantCulture);
        return string.Join(' ', parts);
    }
}
