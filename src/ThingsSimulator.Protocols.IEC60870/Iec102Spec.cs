using System.Globalization;
using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Protocols.IEC60870;

/// <summary>
/// IEC 60870-5-102 电能累计量传输规约的 ASDU 编解码。
/// ASDU = TypeID(1) VSQ(1) COT(1) CA(2) IOA(2) Info...
/// 累计量信息体 = BCR(4B LE) + 品质(顺序号/CY/CA/IV) + CP40 时标(5B)（TA 型）。
/// 全自研实现。
/// </summary>
public static class Iec102Spec
{
    public enum Type : byte
    {
        M_SP_TA_2 = 1,
        M_IT_TA_2 = 2,    // Accounting integrated totals, 4 octets
        M_IT_TB_2 = 3,    // 3 octets
        M_IT_TC_2 = 4,    // 2 octets
        M_IT_TD_2 = 5,    // periodical reset, 4 octets
        M_IT_TE_2 = 6,
        M_IT_TF_2 = 7,
        M_IT_TG_2 = 8,    // operational, 4 octets
        M_IT_TH_2 = 9,
        M_IT_TI_2 = 10,
        M_EI_NA_2 = 70,
        P_MP_NA_2 = 71,
        M_TI_TA_2 = 72,
        C_RD_NA_2 = 100,
        C_TI_NA_2 = 103,
        C_CI_NA_2 = 104   // 读最旧累计时段累计量
    }

    public static string TypeName(byte t) => ((Type)t) switch
    {
        Type.M_SP_TA_2 => "带时标单点信息",
        Type.M_IT_TA_2 => "会计累计量(4字节)",
        Type.M_IT_TB_2 => "会计累计量(3字节)",
        Type.M_IT_TC_2 => "会计累计量(2字节)",
        Type.M_IT_TD_2 => "周期复位累计量(4字节)",
        Type.M_IT_TG_2 => "运行累计量(4字节)",
        Type.M_EI_NA_2 => "初始化结束",
        Type.M_TI_TA_2 => "系统时间",
        Type.C_RD_NA_2 => "读制造厂与产品标识",
        Type.C_TI_NA_2 => "读系统时间",
        Type.C_CI_NA_2 => "读最旧累计时段累计量",
        _ => $"类型 {t}"
    };

    public sealed record Asdu(byte Type, byte Cot, int Ca, List<(int Ioa, byte[] Data)> Objects)
    {
        public static Asdu Create(byte type, byte cot, int ca) => new(type, cot, ca, []);

        public byte[] Encode()
        {
            var bytes = new List<byte> { Type, (byte)Objects.Count, Cot,
                (byte)Ca, (byte)(Ca >> 8) };
            foreach (var (ioa, data) in Objects)
            {
                bytes.Add((byte)ioa);
                bytes.Add((byte)(ioa >> 8));
                bytes.AddRange(data);
            }
            return bytes.ToArray();
        }

        public static Asdu? Decode(byte[] raw)
        {
            if (raw.Length < 7) return null;
            int type = raw[0], count = raw[1], cot = raw[2];
            int ca = raw[3] | (raw[4] << 8);
            var objs = new List<(int, byte[])>();
            int p = 5;
            for (int i = 0; i < count; i++)
            {
                if (p + 2 > raw.Length) return null;
                int ioa = raw[p] | (raw[p + 1] << 8);
                p += 2;
                int len = ObjectLength((byte)type);
                if (len < 0) len = Math.Max(0, raw.Length - p);
                if (p + len > raw.Length) return null;
                objs.Add((ioa, raw.AsSpan(p, len).ToArray()));
                p += len;
            }
            return new Asdu((byte)type, (byte)cot, ca, objs);
        }

        private static int ObjectLength(byte type) => type switch
        {
            (byte)Iec102Spec.Type.M_IT_TA_2 or (byte)Iec102Spec.Type.M_IT_TD_2 or (byte)Iec102Spec.Type.M_IT_TG_2 => 10, // 4 + q + CP40(5)
            (byte)Iec102Spec.Type.M_IT_TB_2 or (byte)Iec102Spec.Type.M_IT_TE_2 or (byte)Iec102Spec.Type.M_IT_TH_2 => 9,
            (byte)Iec102Spec.Type.M_IT_TC_2 or (byte)Iec102Spec.Type.M_IT_TF_2 or (byte)Iec102Spec.Type.M_IT_TI_2 => 8,
            (byte)Iec102Spec.Type.M_SP_TA_2 => 4,  // 1 + QDS(1) + CP24(2)
            (byte)Iec102Spec.Type.M_EI_NA_2 => 1,
            (byte)Iec102Spec.Type.M_TI_TA_2 => 6,  // CP56
            _ => -1
        };

        /// <summary>用 4 字节累计量构造信息体数据。</summary>
        public static byte[] BuildCounter(int value, int sequence, bool carry, bool adjusted, bool invalid,
            DateTime? time = null)
        {
            var d = new List<byte>
            {
                (byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)
            };
            byte q = (byte)(sequence & 0x1F);
            if (carry) q |= 0x20;
            if (adjusted) q |= 0x40;
            if (invalid) q |= 0x80;
            d.Add(q);
            d.AddRange(EncodeCp40(time ?? DateTime.Now));
            return d.ToArray();
        }

        public static (int Value, int Seq, bool Carry, bool Adjusted, bool Invalid, DateTime Time)? ParseCounter(byte[] data)
        {
            if (data.Length < 10) return null;
            int value = data[0] | (data[1] << 8) | (data[2] << 16) | (data[3] << 24);
            byte q = data[4];
            return (value, q & 0x1F, (q & 0x20) != 0, (q & 0x40) != 0, (q & 0x80) != 0,
                DecodeCp40(data.AsSpan(5, 5)));
        }
    }

    /// <summary>CP40 时标（分/时/日+星期/月/年，共 5 字节）。</summary>
    public static byte[] EncodeCp40(DateTime t)
    {
        // 字节0: 分(0-59) bit6=TIS bit7=IV
        // 字节1: 时(0-23) bit5=SU
        // 字节2: 日(低5位) + 星期(高3位)
        // 字节3: 月(低4位) + 费率信息(高4位，此处置0)
        // 字节4: 年(0-99)
        int dow = (int)t.DayOfWeek; if (dow == 0) dow = 7;
        return
        [
            (byte)(t.Minute & 0x3F),
            (byte)(t.Hour & 0x1F),
            (byte)((t.Day & 0x1F) | (dow << 5)),
            (byte)(t.Month & 0x0F),
            (byte)(t.Year % 100)
        ];
    }

    public static DateTime DecodeCp40(ReadOnlySpan<byte> b)
    {
        if (b.Length < 5) return DateTime.Now;
        int minute = b[0] & 0x3F;
        int hour = b[1] & 0x1F;
        int day = b[2] & 0x1F;
        int month = b[3] & 0x0F;
        int year = b[4] + 2000;
        try { return new DateTime(year, Math.Clamp(month, 1, 12), Math.Clamp(day, 1, 31), hour, minute, 0); }
        catch { return DateTime.Now; }
    }

    public static string Describe(byte[] asdu)
    {
        var parsed = Asdu.Decode(asdu);
        if (parsed is null) return "无法解析的 102 ASDU";
        var text = $"类型={TypeName(parsed.Type)}({parsed.Type:X2}) COT={parsed.Cot} CA={parsed.Ca} 对象数={parsed.Objects.Count}";
        foreach (var (ioa, data) in parsed.Objects.Take(3))
        {
            if (parsed.Type is (byte)Type.M_IT_TA_2 or (byte)Type.M_IT_TD_2 or (byte)Type.M_IT_TG_2)
            {
                var v = Iec102Spec.Asdu.ParseCounter(data);
                if (v is not null)
                    text += $" | IOA={ioa} 累计量={v.Value.Value}{(v.Value.Carry ? " CY" : "")}{(v.Value.Invalid ? " IV" : "")}";
            }
            else text += $" | IOA={ioa} {Convert.ToHexString(data)}";
        }
        return text;
    }

    /// <summary>IoA 存累计量值；界面值用不变 cultures 字符串。</summary>
    public static string FormatValue(int value) => value.ToString(CultureInfo.InvariantCulture);
}
