using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.IEC60870;

namespace ThingsSimulator.Protocols.Dlt;

/// <summary>
/// DL/T 667-1999 继电保护设备信息接口的 ASDU 编解码。
/// ASDU = TypeID(1) VSQ(1) COT(1) CA(1) FUN(1) INF(1) Info...
/// FUN=功能类型、INF=信息序号，二者组成信息对象地址（PointItem.IoA = FUN*256+INF）。
/// 全自研实现。
/// </summary>
public static class Dlt667Spec
{
    public enum Type : byte
    {
        M_TTM_TA_3 = 1,   // 带时标报文
        M_TMR_TA_3 = 2,   // 带相对时间时标报文
        M_MEI_NA_3 = 3,   // 测量值 I
        M_TME_TA_3 = 4,   // 带相对时间测量值
        M_IRC_NA_3 = 5,   // 标识
        M_SYN_TA_3 = 6,   // 时间同步（监视）
        C_SYN_TA_3 = 6,   // 时间同步（控制）
        C_IGI_NA_3 = 7,   // 总查询启动
        M_TGI_NA_3 = 8,   // 总查询结束
        M_MEII_NA_3 = 9,  // 测量值 II
        M_GD_XA_3 = 10,   // 通用数据
        M_GI_XA_3 = 11,   // 通用识别
        C_GRC_NA_3 = 20,  // 通用命令
        C_GC_NA_3 = 21,   // 通用命令（扩展）
        M_LRD_TA_3 = 23,
        C_ODT_NA_3 = 24,
        C_ADT_NA_3 = 25,
        M_RTD_TA_3 = 26
    }

    public static string TypeName(byte t) => ((Type)t) switch
    {
        Type.M_TTM_TA_3 => "带时标报文",
        Type.M_TMR_TA_3 => "带相对时间报文",
        Type.M_MEI_NA_3 => "测量值 I",
        Type.M_TME_TA_3 => "带相对时间测量值",
        Type.M_IRC_NA_3 => "装置标识",
        Type.M_SYN_TA_3 => "时间同步",
        Type.C_IGI_NA_3 => "总查询启动",
        Type.M_TGI_NA_3 => "总查询结束",
        Type.M_MEII_NA_3 => "测量值 II",
        Type.M_GD_XA_3 => "通用数据",
        Type.C_GRC_NA_3 => "通用命令",
        Type.C_GC_NA_3 => "通用命令(扩展)",
        _ => $"类型 {t}"
    };

    /// <summary>功能类型 FUN 的常见取值。</summary>
    public static string FunName(byte fun) => fun switch
    {
        0x01 => "距离保护",
        0x02 => "过流保护",
        0x04 => "变压器差动",
        0x06 => "线路差动",
        0x20 => "测控单元",
        0xFE => "系统功能",
        0xFF => "全局功能",
        _ => $"功能 {fun:X2}"
    };

    public static int MakeIoa(byte fun, byte inf) => fun * 256 + inf;
    public static byte FunOf(int ioa) => (byte)(ioa >> 8);
    public static byte InfOf(int ioa) => (byte)(ioa & 0xFF);

    public sealed record Asdu(byte Type, byte Cot, byte Ca, byte Fun, byte Inf, byte[] Data)
    {
        public static Asdu Create(byte type, byte cot, byte ca, byte fun, byte inf, byte[]? data = null) =>
            new(type, cot, ca, fun, inf, data ?? []);

        public byte[] Encode()
        {
            var bytes = new List<byte> { Type, 0x81, Cot, Ca, Fun, Inf }; // VSQ: SQ=1, 单个综合信息对象
            bytes.AddRange(Data);
            return bytes.ToArray();
        }

        public static Asdu? Decode(byte[] raw)
        {
            if (raw.Length < 6) return null;
            return new Asdu(raw[0], raw[2], raw[3], raw[4], raw[5],
                raw.Length > 6 ? raw.AsSpan(6).ToArray() : []);
        }
    }

    /// <summary>测量值 I：2 字节标度化值 + 品质。值放大 100 倍存储以保留两位小数。</summary>
    public static byte[] BuildMei(double value, byte qds = 0)
    {
        int scaled = (int)Math.Round(value * 100);
        return [(byte)scaled, (byte)(scaled >> 8), qds];
    }

    public static (double Value, byte Qds)? ParseMei(byte[] d)
    {
        if (d.Length < 3) return null;
        short v = (short)(d[0] | (d[1] << 8));
        return (v / 100.0, d[2]);
    }

    /// <summary>测量值 II：4 字节短浮点 + 品质。</summary>
    public static byte[] BuildMeIeee(float value, byte qds = 0)
    {
        var f = BitConverter.GetBytes(value);
        return [f[0], f[1], f[2], f[3], qds];
    }

    public static (float Value, byte Qds)? ParseMeIeee(byte[] d)
    {
        if (d.Length < 5) return null;
        return (BitConverter.ToSingle(d, 0), d[4]);
    }

    /// <summary>带时标报文：状态(1) + CP56Time2a(7)。</summary>
    public static byte[] BuildTtm(bool on, DateTime? time = null)
    {
        var d = new List<byte> { on ? (byte)1 : (byte)0 };
        d.AddRange(IecTime.Encode(time ?? DateTime.Now));
        return d.ToArray();
    }

    public static (bool On, DateTime Time)? ParseTtm(byte[] d)
    {
        if (d.Length < 8) return null;
        return (d[0] != 0, IecTime.Decode(d.AsSpan(1, 7)));
    }

    /// <summary>通用命令：命令类型(1) + 值(2)。</summary>
    public static byte[] BuildCommand(string kind, string value)
    {
        byte cmd = kind switch
        {
            "合闸" or "ON" or "1" => 1,
            "分闸" or "OFF" or "0" => 0,
            "设点" or "SET" => 2,
            _ => 0
        };
        int v = int.TryParse(value, out var iv) ? iv : 0;
        return [cmd, (byte)v, (byte)(v >> 8)];
    }

    public static (byte Cmd, int Value)? ParseCommand(byte[] d)
    {
        if (d.Length < 3) return null;
        return (d[0], d[1] | (d[2] << 8));
    }

    public static string Describe(byte[] asdu)
    {
        var a = Asdu.Decode(asdu);
        if (a is null) return "无法解析的 DL/T 667 ASDU";
        int ioa = MakeIoa(a.Fun, a.Inf);
        var text = $"类型={TypeName(a.Type)}({a.Type:X2}) COT={a.Cot} CA={a.Ca} FUN={a.Fun:X2}({FunName(a.Fun)}) INF={a.Inf} IOA={ioa}";
        if (a.Type == (byte)Type.M_MEI_NA_3)
        {
            var v = ParseMei(a.Data);
            if (v is not null) text += $" 值={v.Value.Value:F2}";
        }
        else if (a.Type == (byte)Type.M_MEII_NA_3)
        {
            var v = ParseMeIeee(a.Data);
            if (v is not null) text += $" 值={v.Value.Value:F2}";
        }
        else if (a.Type == (byte)Type.M_TTM_TA_3)
        {
            var v = ParseTtm(a.Data);
            if (v is not null) text += $" 状态={(v.Value.On ? "合" : "分")} {v.Value.Time:HH:mm:ss}";
        }
        else if (a.Type is (byte)Type.C_GRC_NA_3 or (byte)Type.C_GC_NA_3)
        {
            var v = ParseCommand(a.Data);
            if (v is not null) text += $" 命令={v.Value.Cmd} 值={v.Value.Value}";
        }
        else text += $" 数据={Convert.ToHexString(a.Data)}";
        return text;
    }
}
