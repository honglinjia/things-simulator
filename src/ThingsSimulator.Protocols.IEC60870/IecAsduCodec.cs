using System.Buffers.Binary;
using System.Globalization;
using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Protocols.IEC60870;

/// <summary>
/// ASDU 信息对象 ↔ 界面点位。完全自研的字节编解码，按 IEC 60870-5 帧格式处理，
/// 覆盖品质描述词（QDS）、三种时标和全部常用监控类型。
/// </summary>
public static class IecAsduCodec
{
    /// <summary>把 ASDU 的信息对象解码为界面点位。</summary>
    public static IReadOnlyList<PointItem> Decode(IecAsdu asdu, IecAppParameters par)
    {
        var list = new List<PointItem>();
        foreach (var obj in asdu.Objects)
        {
            var d = obj.Data;
            var item = new PointItem
            {
                IoA = obj.IoA,
                Time = DateTime.Now,
                Source = $"{asdu.TypeId} · COT {(byte)asdu.Cot}"
            };
            byte qds = 0;
            bool Need(int n) => d.Length >= n;
            switch (asdu.TypeId)
            {
                case IecTypeId.M_SP_NA_1:
                case IecTypeId.M_SP_TA_1:
                case IecTypeId.M_SP_TB_1:
                    if (Need(1))
                    {
                        qds = d[0];
                        item.Value = (d[0] & 0x01) != 0 ? "合" : "分";
                        item.Kind = PointKind.Boolean;
                    }
                    break;

                case IecTypeId.M_DP_NA_1:
                case IecTypeId.M_DP_TA_1:
                case IecTypeId.M_DP_TB_1:
                    if (Need(1))
                    {
                        qds = d[0];
                        item.Value = (d[0] & 0x03) switch { 1 => "分", 2 => "合", 3 => "不定", _ => "中间" };
                        item.Kind = PointKind.Double;
                    }
                    break;

                case IecTypeId.M_ST_NA_1:
                case IecTypeId.M_ST_TA_1:
                case IecTypeId.M_ST_TB_1:
                    if (Need(2))
                    {
                        int raw = d[0] & 0x3F;
                        if ((d[0] & 0x20) != 0) raw -= 0x40;
                        item.Value = raw.ToString(CultureInfo.InvariantCulture);
                        qds = d[1];
                        item.Kind = PointKind.Step;
                    }
                    break;

                case IecTypeId.M_BO_NA_1:
                case IecTypeId.M_BO_TA_1:
                case IecTypeId.M_BO_TB_1:
                    if (Need(5))
                    {
                        item.Value = "0x" + BinaryPrimitives.ReadUInt32LittleEndian(d).ToString("X8");
                        qds = d[4];
                        item.Kind = PointKind.Bitstring;
                    }
                    break;

                case IecTypeId.M_ME_NA_1:
                case IecTypeId.M_ME_TA_1:
                case IecTypeId.M_ME_TD_1:
                    if (Need(3))
                    {
                        float v = BinaryPrimitives.ReadInt16LittleEndian(d) / 32768f;
                        item.Value = v.ToString("F4", CultureInfo.InvariantCulture);
                        qds = d[2];
                        item.Kind = PointKind.Normalized;
                    }
                    break;

                case IecTypeId.M_ME_NB_1:
                case IecTypeId.M_ME_TB_1:
                case IecTypeId.M_ME_TE_1:
                    if (Need(3))
                    {
                        item.Value = BinaryPrimitives.ReadInt16LittleEndian(d).ToString(CultureInfo.InvariantCulture);
                        qds = d[2];
                        item.Kind = PointKind.Scaled;
                    }
                    break;

                case IecTypeId.M_ME_NC_1:
                case IecTypeId.M_ME_TC_1:
                case IecTypeId.M_ME_TF_1:
                    if (Need(5))
                    {
                        item.Value = BinaryPrimitives.ReadSingleLittleEndian(d).ToString("F3", CultureInfo.InvariantCulture);
                        qds = d[4];
                        item.Kind = PointKind.Float;
                    }
                    break;

                case IecTypeId.M_ME_ND_1:
                    if (Need(2))
                    {
                        item.Value = (BinaryPrimitives.ReadInt16LittleEndian(d) / 32768f).ToString("F4", CultureInfo.InvariantCulture);
                        item.Kind = PointKind.Normalized;
                    }
                    break;

                case IecTypeId.M_IT_NA_1:
                case IecTypeId.M_IT_TA_1:
                case IecTypeId.M_IT_TB_1:
                    if (Need(5))
                    {
                        item.Value = BinaryPrimitives.ReadUInt32LittleEndian(d).ToString(CultureInfo.InvariantCulture);
                        qds = d[4];
                        item.Kind = PointKind.IntegratedTotal;
                    }
                    break;

                default:
                    // 命令与系统 ASDU 不作为点位显示，由从站命令处理器单独记录。
                    continue;
            }
            item.Good = (qds & 0x80) == 0;
            list.Add(item);
        }
        return list;
    }

    /// <summary>按类型把点位编码为信息体元素字节（不含 IOA），品质位反映 Good。</summary>
    public static byte[]? BuildInformationObject(PointItem point, IecTypeId type)
    {
        double number = double.TryParse(point.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var d) ? d : 0;
        byte q = point.Good ? (byte)0 : (byte)0x80;
        switch (type)
        {
            case IecTypeId.M_SP_NA_1:
                return [(byte)((IsOn(point.Value) ? 1 : 0) | q)];
            case IecTypeId.M_DP_NA_1:
                return [(byte)((ParseDouble(point.Value) & 0x03) | q)];
            case IecTypeId.M_ST_NA_1:
            {
                // 解码端按 6 位有符号（bit5 为符号）还原，编码端保持一致。
                int v = (int)Math.Clamp(Math.Round(number), -32, 31);
                return [(byte)(v & 0x3F), q];
            }
            case IecTypeId.M_ME_NA_1:
            {
                var data = new byte[3];
                BinaryPrimitives.WriteInt16LittleEndian(data, (short)Math.Clamp(number * 32768, short.MinValue, short.MaxValue));
                data[2] = q;
                return data;
            }
            case IecTypeId.M_ME_NB_1:
            {
                var data = new byte[3];
                BinaryPrimitives.WriteInt16LittleEndian(data, (short)Math.Clamp(number, short.MinValue, short.MaxValue));
                data[2] = q;
                return data;
            }
            case IecTypeId.M_ME_NC_1:
            {
                var data = new byte[5];
                BinaryPrimitives.WriteSingleLittleEndian(data, (float)number);
                data[4] = q;
                return data;
            }
            case IecTypeId.M_IT_NA_1:
            {
                var data = new byte[5];
                BinaryPrimitives.WriteUInt32LittleEndian(data, (uint)Math.Max(0, number));
                data[4] = q;
                return data;
            }
            default:
                return null;
        }
    }

    /// <summary>双点值解析："合"→ON，"分"→OFF，"中间"/0→INTERMEDIATE，"不定"/3→INDETERMINATE。</summary>
    private static int ParseDouble(string value) => value switch
    {
        "合" or "1" or "on" or "ON" or "2" => 2,
        "中间" or "0" or "intermediate" => 0,
        "不定" or "3" or "indeterminate" => 3,
        _ => 1
    };

    public static bool IsOn(string value) =>
        value is "合" or "合闸" or "1" or "on" or "ON" or "true" or "True" ||
        string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
}
