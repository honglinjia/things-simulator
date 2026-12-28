using System.Buffers.Binary;
using System.Globalization;
using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Protocols.Modbus;

/// <summary>Modbus 寄存器数据类型（决定单个元素占用的 16 位寄存器数）。</summary>
public static class ModbusDataType
{
    public const string UInt16 = "UInt16";
    public const string Int16 = "Int16";
    public const string UInt32 = "UInt32";
    public const string Int32 = "Int32";
    public const string Float32 = "Float32";
    public static readonly string[] All = { UInt16, Int16, UInt32, Int32, Float32 };

    public static bool IsValid(string? type) => type is UInt16 or Int16 or UInt32 or Int32 or Float32;
}

/// <summary>
/// 多寄存器字节序（按字节位置命名，ABCD = 标准大端）。
/// ABCD 大端高字节在前；CDAB 字序交换（国内 PLC/电表常见）；
/// BADC 字内字节交换；DCBA 全反转。
/// </summary>
public static class ModbusByteOrder
{
    public const string ABCD = "ABCD";
    public const string CDAB = "CDAB";
    public const string BADC = "BADC";
    public const string DCBA = "DCBA";
    public static readonly string[] All = { ABCD, CDAB, BADC, DCBA };

    public static bool IsValid(string? order) => order is ABCD or CDAB or BADC or DCBA;
}

/// <summary>
/// Modbus 数据解释层：数据类型、字节序、工程量换算（Scale/Offset）与 0/1-based 参考地址解析。
/// 主站读写落点与从站数据区共用同一套编解码规则。
/// </summary>
public static class ModbusCodec
{
    /// <summary>单个元素占用的寄存器数（16 位字）。</summary>
    public static int WordsPerElement(string dataType) => dataType switch
    {
        ModbusDataType.Int16 or ModbusDataType.UInt16 => 1,
        ModbusDataType.Int32 or ModbusDataType.UInt32 or ModbusDataType.Float32 => 2,
        _ => 1
    };

    /// <summary>把寄存器数组中的一个元素按字节序与数据类型解码为原始数值（不含 Scale/Offset）。</summary>
    public static double DecodeRaw(string dataType, string byteOrder, ushort[] registers, int offset)
    {
        int words = WordsPerElement(dataType);
        if (registers.Length - offset < words)
            throw new ArgumentOutOfRangeException(nameof(offset), "寄存器数量不足，无法解码完整元素");

        var bytes = new byte[words * 2];
        for (int i = 0; i < words; i++)
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(i * 2, 2), registers[offset + i]);

        Reorder(bytes, byteOrder);
        return dataType switch
        {
            ModbusDataType.Int16 => BinaryPrimitives.ReadInt16BigEndian(bytes),
            ModbusDataType.Int32 => BinaryPrimitives.ReadInt32BigEndian(bytes),
            ModbusDataType.UInt32 => BinaryPrimitives.ReadUInt32BigEndian(bytes),
            ModbusDataType.Float32 => BinaryPrimitives.ReadSingleBigEndian(bytes),
            _ => BinaryPrimitives.ReadUInt16BigEndian(bytes)
        };
    }

    /// <summary>把工程值按数据类型、字节序与 Scale/Offset 编码为寄存器数组。</summary>
    public static ushort[] Encode(string dataType, string byteOrder, double engineering, double scale, double offset)
    {
        int words = WordsPerElement(dataType);
        double raw = ToRaw(engineering, scale, offset);
        var bytes = new byte[words * 2];
        switch (dataType)
        {
            case ModbusDataType.Int16:
                BinaryPrimitives.WriteInt16BigEndian(bytes,
                    (short)Math.Clamp(Math.Round(raw), short.MinValue, short.MaxValue));
                break;
            case ModbusDataType.Int32:
                BinaryPrimitives.WriteInt32BigEndian(bytes,
                    (int)Math.Clamp(Math.Round(raw), int.MinValue, int.MaxValue));
                break;
            case ModbusDataType.UInt32:
                BinaryPrimitives.WriteUInt32BigEndian(bytes,
                    (uint)Math.Clamp(Math.Round(raw), uint.MinValue, uint.MaxValue));
                break;
            case ModbusDataType.Float32:
                BinaryPrimitives.WriteSingleBigEndian(bytes, (float)raw);
                break;
            default:
                // UInt16 兼容既有「负值写入按 16 位补码」惯例：-25 -> 65511
                double u16 = Math.Round(raw);
                if (u16 < 0 && u16 >= short.MinValue) u16 += 65536;
                BinaryPrimitives.WriteUInt16BigEndian(bytes,
                    (ushort)Math.Clamp(u16, ushort.MinValue, ushort.MaxValue));
                break;
        }

        Reorder(bytes, byteOrder);
        var regs = new ushort[words];
        for (int i = 0; i < words; i++)
            regs[i] = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(i * 2, 2));
        return regs;
    }

    public static double ToEngineering(double raw, double scale, double offset) => raw * scale + offset;

    public static double ToRaw(double engineering, double scale, double offset) =>
        Math.Abs(scale) < double.Epsilon ? engineering : (engineering - offset) / scale;

    /// <summary>按配置格式化工程值；默认 UInt16 且无换算时保持整数字符串，兼容既有行为。</summary>
    public static string FormatEngineering(double value, ModbusConfig cfg)
    {
        if (cfg.DataType == ModbusDataType.UInt16 && cfg.Scale == 1 && cfg.Offset == 0)
            return Math.Round(value, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture);

        int decimals = Math.Clamp(cfg.Decimals, 0, 6);
        if (decimals == 0)
            return Math.Round(value, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture);

        double rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
        if (Math.Abs(rounded) < 0.5 * Math.Pow(10, -decimals)) return "0";
        return rounded.ToString("F" + decimals, CultureInfo.InvariantCulture).TrimEnd('0').TrimEnd('.');
    }

    public static bool TryParseEngineering(string? text, out double value) =>
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
        !double.IsNaN(value) && !double.IsInfinity(value);

    /// <summary>
    /// 把界面输入的地址解析为 0-based PDU 地址。
    /// oneBased=false：直接 0~65535；
    /// oneBased=true：按功能区识别 5 位参考地址（00001~09999 / 10001~19999 / 30001~39999 / 40001~49999）
    /// 或 4 位短地址（1001~1999 / 3001~3999 / 4001~4999），并拒绝跨区误填。
    /// </summary>
    public static bool TryResolveAddress(int input, MbArea area, bool oneBased, out int pdu, out string error)
    {
        error = string.Empty;
        pdu = input;
        if (!oneBased)
        {
            if (input is >= 0 and <= 65535) return true;
            error = $"PDU 地址需在 0~65535，当前 {input}";
            return false;
        }

        // 先识别是否属于其它功能区的参考地址，避免把 40001 误当作线圈 40000
        foreach (var other in new[] { MbArea.DiscreteInput, MbArea.InputRegister, MbArea.HoldingRegister })
        {
            if (other == area) continue;
            int otherBase = AreaReferenceBase(other);
            int otherShort = otherBase / 10;
            if (input >= otherBase + 1 && input <= otherBase + 9999 ||
                input >= otherShort + 1 && input <= otherShort + 999)
            {
                error = $"地址 {input} 属于{AreaLabel(other)}，与当前{AreaLabel(area)}不匹配";
                return false;
            }
        }

        int fullBase = AreaReferenceBase(area);
        int shortBase = fullBase / 10;
        string label = AreaLabel(area);

        if (input >= fullBase + 1 && input <= fullBase + 9999)
        {
            pdu = input - fullBase - 1;
            return true;
        }
        if (shortBase > 0 && input >= shortBase + 1 && input <= shortBase + 999)
        {
            pdu = input - shortBase - 1;
            return true;
        }

        error = $"{label} 的 1-based 参考地址应为 {shortBase + 1}~{shortBase + 999} 或 {fullBase + 1}~{fullBase + 9999}";
        return false;
    }

    public static int AreaReferenceBase(MbArea area) => area switch
    {
        MbArea.Coil => 0,
        MbArea.DiscreteInput => 10000,
        MbArea.InputRegister => 30000,
        _ => 40000
    };

    public static string AreaLabel(MbArea area) => area switch
    {
        MbArea.Coil => "线圈(0x)",
        MbArea.DiscreteInput => "离散输入(1x)",
        MbArea.InputRegister => "输入寄存器(3x)",
        _ => "保持寄存器(4x)"
    };

    /// <summary>就地重排 16 位字展开得到的字节序列（四种置换均为自逆，编码/解码可复用）。</summary>
    private static void Reorder(byte[] bytes, string order)
    {
        switch (order)
        {
            case ModbusByteOrder.CDAB:
                if (bytes.Length == 2)
                    (bytes[0], bytes[1]) = (bytes[1], bytes[0]);
                else
                    for (int i = 0; i + 3 < bytes.Length; i += 4)
                    {
                        (bytes[i], bytes[i + 2]) = (bytes[i + 2], bytes[i]);
                        (bytes[i + 1], bytes[i + 3]) = (bytes[i + 3], bytes[i + 1]);
                    }
                break;
            case ModbusByteOrder.BADC:
                for (int i = 0; i + 1 < bytes.Length; i += 2)
                    (bytes[i], bytes[i + 1]) = (bytes[i + 1], bytes[i]);
                break;
            case ModbusByteOrder.DCBA:
                Array.Reverse(bytes);
                break;
        }
    }
}
