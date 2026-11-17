using System.Buffers.Binary;
using System.Globalization;
using ThingsSimulator.Core.Models;
using lib60870;
using lib60870.CS101;

namespace ThingsSimulator.Protocols.IEC60870;

/// <summary>
/// ASDU 与界面点位之间的转换。
/// lib60870.NET 部分测量类型未公开数值属性，因此这里按 IEC 60870-5 帧格式直接解码字节，
/// 保证遥测/遥信值都能在界面上正确显示。
/// </summary>
internal static class IecAsduCodec
{
    /// <summary>
    /// 解码 ASDU。优先使用链路层捕获的原始 ASDU 字节：lib60870.NET 对"接收到的 ASDU"
    /// 调用 AsByteArray() 会因内部 spaceLeft 未初始化而返回 null，不能直接用于字节解码。
    /// </summary>
    public static IReadOnlyList<PointItem> Decode(ASDU asdu, ApplicationLayerParameters par, byte[]? rawAsdu = null)
    {
        var list = new List<PointItem>();
        byte[]? data = rawAsdu;
        if (data is null)
        {
            try { data = asdu.AsByteArray(); }
            catch { return list; }
        }
        if (data is null || data.Length < 6) return list;

        int p = 0;
        var typeId = (TypeID)data[p++];
        byte vsq = data[p++];
        int count = vsq & 0x7F;
        bool sequenced = (vsq & 0x80) != 0;
        p += Math.Max(1, par.SizeOfCOT);
        p += Math.Max(1, par.SizeOfCA);
        int ioaSize = Math.Max(1, par.SizeOfIOA);

        int ioa = 0;
        for (int i = 0; i < count; i++)
        {
            if (p + ioaSize > data.Length) break;
            if (!sequenced || i == 0)
            {
                ioa = (int)ReadUInt(data, p, ioaSize);
                p += ioaSize;
            }
            else ioa++;

            var item = new PointItem
            {
                IoA = ioa,
                Time = DateTime.Now,
                Source = $"{typeId} · COT {asdu.Cot}"
            };

            bool Need(int n) => p + n <= data.Length;
            byte qds = 0;
            switch (typeId)
            {
                case TypeID.M_SP_NA_1:
                case TypeID.M_SP_TA_1:
                case TypeID.M_SP_TB_1:
                    if (Need(1)) { qds = data[p]; item.Value = (data[p] & 0x01) != 0 ? "合" : "分"; item.Kind = PointKind.Boolean; }
                    p += 1 + TimeBytes(typeId);
                    break;

                case TypeID.M_DP_NA_1:
                case TypeID.M_DP_TA_1:
                case TypeID.M_DP_TB_1:
                    if (Need(1))
                    {
                        qds = data[p];
                        item.Value = (data[p] & 0x03) switch { 1 => "分", 2 => "合", 3 => "不定", _ => "中间" };
                        item.Kind = PointKind.Double;
                    }
                    p += 1 + TimeBytes(typeId);
                    break;

                case TypeID.M_ST_NA_1:
                case TypeID.M_ST_TA_1:
                case TypeID.M_ST_TB_1:
                    if (Need(2))
                    {
                        int raw = data[p] & 0x3F;
                        if ((data[p] & 0x20) != 0) raw -= 0x40;
                        item.Value = raw.ToString(CultureInfo.InvariantCulture);
                        qds = data[p + 1];
                        item.Kind = PointKind.Step;
                    }
                    p += 2 + TimeBytes(typeId);
                    break;

                case TypeID.M_BO_NA_1:
                case TypeID.M_BO_TA_1:
                case TypeID.M_BO_TB_1:
                    if (Need(5))
                    {
                        item.Value = "0x" + BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(p)).ToString("X8");
                        qds = data[p + 4];
                        item.Kind = PointKind.Bitstring;
                    }
                    p += 5 + TimeBytes(typeId);
                    break;

                case TypeID.M_ME_NA_1:
                case TypeID.M_ME_TA_1:
                case TypeID.M_ME_TD_1:
                    if (Need(3))
                    {
                        float v = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(p)) / 32768f;
                        item.Value = v.ToString("F4", CultureInfo.InvariantCulture);
                        qds = data[p + 2];
                        item.Kind = PointKind.Normalized;
                    }
                    p += 3 + TimeBytes(typeId);
                    break;

                case TypeID.M_ME_NB_1:
                case TypeID.M_ME_TB_1:
                case TypeID.M_ME_TE_1:
                    if (Need(3))
                    {
                        item.Value = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(p)).ToString(CultureInfo.InvariantCulture);
                        qds = data[p + 2];
                        item.Kind = PointKind.Scaled;
                    }
                    p += 3 + TimeBytes(typeId);
                    break;

                case TypeID.M_ME_NC_1:
                case TypeID.M_ME_TC_1:
                case TypeID.M_ME_TF_1:
                    if (Need(5))
                    {
                        item.Value = BitConverter.ToSingle(data, p).ToString("F3", CultureInfo.InvariantCulture);
                        qds = data[p + 4];
                        item.Kind = PointKind.Float;
                    }
                    p += 5 + TimeBytes(typeId);
                    break;

                case TypeID.M_ME_ND_1:
                    if (Need(2))
                    {
                        item.Value = (BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(p)) / 32768f).ToString("F4", CultureInfo.InvariantCulture);
                        item.Kind = PointKind.Normalized;
                    }
                    p += 2;
                    break;

                case TypeID.M_IT_NA_1:
                case TypeID.M_IT_TA_1:
                case TypeID.M_IT_TB_1:
                    if (Need(5))
                    {
                        item.Value = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(p)).ToString(CultureInfo.InvariantCulture);
                        qds = data[p + 4];
                        item.Kind = PointKind.IntegratedTotal;
                    }
                    p += 5 + TimeBytes(typeId);
                    break;

                default:
                    // 命令类 ASDU 不作为点位显示，由从站命令处理器单独记录。
                    p = data.Length;
                    continue;
            }

            item.Good = (qds & 0x80) == 0;
            list.Add(item);
        }
        return list;
    }

    public static InformationObject? BuildInformationObject(PointItem point, TypeID type)
    {
        var quality = new QualityDescriptor { Invalid = !point.Good };
        double number = double.TryParse(point.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var d) ? d : 0;
        return type switch
        {
            TypeID.M_SP_NA_1 => new SinglePointInformation(point.IoA, IsOn(point.Value), quality),
            TypeID.M_DP_NA_1 => new DoublePointInformation(point.IoA, ParseDouble(point.Value), quality),
            TypeID.M_ST_NA_1 => new StepPositionInformation(point.IoA, (int)number, false, quality),
            TypeID.M_ME_NA_1 => new MeasuredValueNormalized(point.IoA, (float)number, quality),
            TypeID.M_ME_NB_1 => new MeasuredValueScaled(point.IoA, (int)number, quality),
            TypeID.M_ME_NC_1 => new MeasuredValueShort(point.IoA, (float)number, quality),
            TypeID.M_IT_NA_1 => new IntegratedTotals(point.IoA,
                new BinaryCounterReading { Value = (int)number }),
            _ => null
        };
    }

    /// <summary>双点值解析："合"→ON，"分"→OFF，"中间"/0→INTERMEDIATE，"不定"/3→INDETERMINATE。</summary>
    private static DoublePointValue ParseDouble(string value) => value switch
    {
        "合" or "1" or "on" or "ON" or "2" => DoublePointValue.ON,
        "中间" or "0" or "intermediate" => DoublePointValue.INTERMEDIATE,
        "不定" or "3" or "indeterminate" => DoublePointValue.INDETERMINATE,
        _ => DoublePointValue.OFF
    };

    public static bool IsOn(string value) =>
        value is "合" or "1" or "on" or "ON" or "true" or "True" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);

    private static int TimeBytes(TypeID type) => type switch
    {
        TypeID.M_SP_TA_1 or TypeID.M_DP_TA_1 or TypeID.M_ST_TA_1 or TypeID.M_BO_TA_1 or
        TypeID.M_ME_TA_1 or TypeID.M_ME_TB_1 or TypeID.M_ME_TC_1 or TypeID.M_IT_TA_1 => 3,
        TypeID.M_SP_TB_1 or TypeID.M_DP_TB_1 or TypeID.M_ST_TB_1 or TypeID.M_BO_TB_1 or
        TypeID.M_ME_TD_1 or TypeID.M_ME_TE_1 or TypeID.M_ME_TF_1 or TypeID.M_IT_TB_1 => 7,
        _ => 0
    };

    private static uint ReadUInt(byte[] data, int offset, int size)
    {
        // IOA 默认 3 字节，必须按 little-endian 逐字节合成；
        // 原实现把 3 落到 ReadUInt32 分支，会多吃 1 字节并产生巨大的假 IOA。
        uint value = 0;
        for (int i = 0; i < Math.Clamp(size, 1, 4); i++)
            value |= (uint)data[offset + i] << (8 * i);
        return value;
    }
}
