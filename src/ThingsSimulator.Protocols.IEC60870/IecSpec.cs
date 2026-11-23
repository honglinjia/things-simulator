using System.Buffers.Binary;
using System.Globalization;

namespace ThingsSimulator.Protocols.IEC60870;

/// <summary>IEC 60870-5 类型标识（ASDU Type ID）。数值即协议线上的字节值。</summary>
public enum IecTypeId : byte
{
    M_SP_NA_1 = 1, M_SP_TA_1 = 2, M_DP_NA_1 = 3, M_DP_TA_1 = 4,
    M_ST_NA_1 = 5, M_ST_TA_1 = 6, M_BO_NA_1 = 7, M_BO_TA_1 = 8,
    M_ME_NA_1 = 9, M_ME_TA_1 = 10, M_ME_NB_1 = 11, M_ME_TB_1 = 12,
    M_ME_NC_1 = 13, M_ME_TC_1 = 14, M_IT_NA_1 = 15, M_IT_TA_1 = 16,
    M_EP_TA_1 = 17, M_EP_TB_1 = 18, M_EP_TC_1 = 19, M_PS_NA_1 = 20,
    M_ME_ND_1 = 21, M_SP_TB_1 = 30, M_DP_TB_1 = 31, M_ST_TB_1 = 32,
    M_BO_TB_1 = 33, M_ME_TD_1 = 34, M_ME_TE_1 = 35, M_ME_TF_1 = 36,
    M_IT_TB_1 = 37, M_EP_TD_1 = 38, M_EP_TE_1 = 39, M_EP_TF_1 = 40,
    C_SC_NA_1 = 45, C_DC_NA_1 = 46, C_LC_NA_1 = 47,
    C_SE_NA_1 = 48, C_SE_NB_1 = 49, C_SE_NC_1 = 50, C_BO_NA_1 = 51,
    C_SC_TA_1 = 58, C_DC_TA_1 = 59, C_SE_TA_1 = 60, C_SE_TB_1 = 61, C_SE_TC_1 = 62,
    M_EI_NA_1 = 70,
    C_IC_NA_1 = 100, C_CI_NA_1 = 101, C_RD_NA_1 = 102, C_CS_NA_1 = 103,
    C_TS_NA_1 = 104, C_RP_NA_1 = 105, C_CD_NA_1 = 106, C_TS_TA_1 = 107,
    P_ME_NA_1 = 110, P_ME_NB_1 = 111, P_ME_NC_1 = 112, P_AC_NA_1 = 113,
    F_FR_NA_1 = 120, F_SR_NA_1 = 121, F_SC_NA_1 = 122, F_LS_NA_1 = 123,
    F_AF_NA_1 = 124, F_SG_NA_1 = 125, F_DR_TA_1 = 126
}

/// <summary>传送原因（COT）。数值即协议线上的低 6 位。</summary>
public enum IecCot : byte
{
    PERIODIC = 1, BACKGROUND = 2, SPONTANEOUS = 3, INITIALIZED = 4,
    REQUEST = 5, ACTIVATION = 6, ACTIVATION_CON = 7, DEACTIVATION = 8,
    DEACTIVATION_CON = 9, ACTIVATION_TERMINATION = 10, RETURN_INFO = 11,
    RETURN_INFO_NEG = 12, UNKNOWN_TYPE = 13, UNKNOWN_CA = 14, UNKNOWN_IOA = 15,
    INTERROGATED_BY_STATION = 20, INTERROGATED_BY_FC_1 = 21,
    INTERROGATED_BY_FC_2 = 22, INTERROGATED_BY_FC_3 = 23,
    INTERROGATED_BY_FC_4 = 24, INTERROGATED_BY_FC_5 = 25,
    INTERROGATED_BY_FC_6 = 26, INTERROGATED_BY_FC_7 = 27,
    INTERROGATED_BY_FC_8 = 28, INTERROGATED_BY_FC_9 = 29,
    INTERROGATED_BY_FC_10 = 30, INTERROGATED_BY_FC_11 = 31,
    INTERROGATED_BY_FC_12 = 32, INTERROGATED_BY_FC_13 = 33,
    INTERROGATED_BY_FC_14 = 34, INTERROGATED_BY_FC_15 = 35,
    INTERROGATED_BY_FC_16 = 36, REQUEST_COUNTER_INTERROGATION = 37,
    INTERROGATED_BY_COUNTER_INTERROGATION = 38,
    UNKNOWN_TYPE_ID = 44, UNKNOWN_COMMON_ADDRESS = 45, UNKNOWN_INFORMATION_OBJECT_ADDRESS = 46
}

/// <summary>应用层参数：地址与 COT 字节数，替代 lib60870 的 ApplicationLayerParameters。</summary>
public sealed record IecAppParameters(int SizeOfCa = 1, int SizeOfIoa = 3, int SizeOfCot = 1,
    int MaxAsduLength = 253, byte Oa = 0);

/// <summary>信息对象：信息体地址 + 信息体元素（不含地址）。</summary>
public sealed record IecInfoObject(int IoA, byte[] Data);

/// <summary>
/// 完整 ASDU：Type/VSQ/COT/OA/CA + 信息对象序列。
/// 编解码严格按 IEC 60870-5-3 的字节布局，不依赖任何第三方库。
/// </summary>
public sealed class IecAsdu
{
    public IecTypeId TypeId { get; set; }
    public IecCot Cot { get; set; }
    public bool Test { get; set; }
    public bool Negative { get; set; }
    public byte Oa { get; set; }
    public int Ca { get; set; }
    public bool Sequenced { get; set; }
    public List<IecInfoObject> Objects { get; } = [];

    public int Count => Objects.Count;
    public string TypeName => TypeId.ToString();

    public IecAsdu() { }

    public IecAsdu(IecTypeId typeId, IecCot cot, IecAppParameters par, int ca, byte oa = 0)
    {
        TypeId = typeId;
        Cot = cot;
        Oa = oa;
        Ca = ca;
    }

    public void Add(int ioa, byte[] data) => Objects.Add(new IecInfoObject(ioa, data));

    /// <summary>按配置的 CA/IOA/COT 字节数序列化为 ASDU 字节。</summary>
    public byte[] Encode(IecAppParameters par)
    {
        var bytes = new List<byte>(64)
        {
            (byte)TypeId,
            (byte)((Sequenced ? 0x80 : 0) | (Objects.Count & 0x7F)),
            (byte)((byte)Cot | (Test ? 0x80 : 0) | (Negative ? 0x40 : 0))
        };
        if (par.SizeOfCot > 1) bytes.Add(Oa);
        WriteAddress(bytes, Ca, par.SizeOfCa);
        foreach (var obj in Objects)
        {
            // SQ=1 时后续对象省略地址，解码端按前一地址递增；编码端默认 SQ=0，
            // 但仍按规范处理，便于构造第三方互操作报文。
            if (!Sequenced || ReferenceEquals(obj, Objects[0])) WriteAddress(bytes, obj.IoA, par.SizeOfIoa);
            bytes.AddRange(obj.Data);
        }
        return bytes.ToArray();
    }

    /// <summary>从 ASDU 字节解析；失败返回 null。data 必须已去掉 APCI 头。</summary>
    public static IecAsdu? Decode(byte[] data, IecAppParameters par)
    {
        if (data.Length < 2 + par.SizeOfCot + par.SizeOfCa) return null;
        int p = 0;
        var asdu = new IecAsdu
        {
            TypeId = (IecTypeId)data[p++],
            Sequenced = (data[p] & 0x80) != 0
        };
        int count = data[p++] & 0x7F;
        byte cotByte = data[p++];
        asdu.Cot = (IecCot)(cotByte & 0x3F);
        asdu.Test = (cotByte & 0x80) != 0;
        asdu.Negative = (cotByte & 0x40) != 0;
        if (par.SizeOfCot > 1)
        {
            if (p >= data.Length) return null;
            asdu.Oa = data[p++];
        }
        if (p + par.SizeOfCa > data.Length) return null;
        asdu.Ca = (int)ReadAddress(data, p, par.SizeOfCa);
        p += par.SizeOfCa;

        int ioa = 0;
        for (int i = 0; i < count; i++)
        {
            if (!asdu.Sequenced || i == 0)
            {
                if (p + par.SizeOfIoa > data.Length) break;
                ioa = (int)ReadAddress(data, p, par.SizeOfIoa);
                p += par.SizeOfIoa;
            }
            else ioa++;

            int bytes = InformationLength(asdu.TypeId, data, p);
            if (bytes < 0 || p + bytes > data.Length) break;
            asdu.Objects.Add(new IecInfoObject(ioa, data.AsSpan(p, bytes).ToArray()));
            p += bytes;
        }
        return asdu.Objects.Count > 0 || count == 0 ? asdu : null;
    }

    /// <summary>
    /// 信息体元素（不含 IOA）的固定字节数。按 IEC 60870-5-101/104 类型定义直接查表：
    /// 值域 + 品质/限定词 + 时标（CP24Time2a=3、CP56Time2a=7）。
    /// </summary>
    private static int InformationLength(IecTypeId type, byte[] data, int p)
    {
        int len = type switch
        {
            // 单点 / 双点：1 字节（值+品质）
            IecTypeId.M_SP_NA_1 or IecTypeId.M_DP_NA_1 => 1,
            // 步位置：值字节 + QDS = 2 字节（bit7 为瞬变位）
            IecTypeId.M_ST_NA_1 => 2,
            // 带 3 字节时标
            IecTypeId.M_SP_TA_1 or IecTypeId.M_DP_TA_1 => 4,
            IecTypeId.M_ST_TA_1 => 5,
            // 带 7 字节时标
            IecTypeId.M_SP_TB_1 or IecTypeId.M_DP_TB_1 => 8,
            IecTypeId.M_ST_TB_1 => 9,
            // 32 位比特串
            IecTypeId.M_BO_NA_1 => 5,
            IecTypeId.M_BO_TA_1 => 8,
            IecTypeId.M_BO_TB_1 => 12,
            // 归一化 / 标度化测量值：2 字节值 + 1 字节品质
            IecTypeId.M_ME_NA_1 or IecTypeId.M_ME_NB_1 => 3,
            IecTypeId.M_ME_TA_1 or IecTypeId.M_ME_TB_1 => 6,
            IecTypeId.M_ME_TD_1 or IecTypeId.M_ME_TE_1 => 10,
            // 短浮点 / 累计量：4 字节值 + 1 字节品质
            IecTypeId.M_ME_NC_1 or IecTypeId.M_IT_NA_1 => 5,
            IecTypeId.M_ME_TC_1 or IecTypeId.M_IT_TA_1 => 8,
            IecTypeId.M_ME_TF_1 or IecTypeId.M_IT_TB_1 => 12,
            // 无品质的归一化测量值
            IecTypeId.M_ME_ND_1 => 2,
            // 命令
            IecTypeId.C_SC_NA_1 or IecTypeId.C_DC_NA_1 or IecTypeId.C_LC_NA_1 => 1,
            IecTypeId.C_SC_TA_1 or IecTypeId.C_DC_TA_1 => 4,
            IecTypeId.C_SE_NA_1 or IecTypeId.C_SE_NB_1 => 3,
            IecTypeId.C_SE_NC_1 => 5,
            IecTypeId.C_SE_TA_1 or IecTypeId.C_SE_TB_1 => 10,
            IecTypeId.C_SE_TC_1 => 12,
            IecTypeId.C_IC_NA_1 or IecTypeId.C_CI_NA_1 or IecTypeId.C_RP_NA_1
                or IecTypeId.M_EI_NA_1 or IecTypeId.P_AC_NA_1 => 1,
            IecTypeId.C_RD_NA_1 => 0,
            IecTypeId.C_CS_NA_1 => 7,
            _ => -1
        };
        // 未知类型按剩余长度消费，保证不因单个未识别 ASDU 中断整帧解析。
        return len >= 0 ? len : Math.Max(0, data.Length - p);
    }

    private static void WriteAddress(List<byte> bytes, int value, int size)
    {
        for (int i = 0; i < Math.Clamp(size, 1, 4); i++)
            bytes.Add((byte)(value >> (8 * i)));
    }

    private static uint ReadAddress(byte[] data, int offset, int size)
    {
        uint value = 0;
        for (int i = 0; i < Math.Clamp(size, 1, 4); i++)
            value |= (uint)data[offset + i] << (8 * i);
        return value;
    }
}

/// <summary>CP56Time2a 七字节时标。</summary>
public static class IecTime
{
    public static int TimeBytes(IecTypeId type) => type switch
    {
        IecTypeId.M_SP_TA_1 or IecTypeId.M_DP_TA_1 or IecTypeId.M_ST_TA_1 or IecTypeId.M_BO_TA_1
            or IecTypeId.M_ME_TA_1 or IecTypeId.M_ME_TB_1 or IecTypeId.M_ME_TC_1 or IecTypeId.M_IT_TA_1
            or IecTypeId.C_SC_TA_1 or IecTypeId.C_DC_TA_1 => 3,
        IecTypeId.M_SP_TB_1 or IecTypeId.M_DP_TB_1 or IecTypeId.M_ST_TB_1 or IecTypeId.M_BO_TB_1
            or IecTypeId.M_ME_TD_1 or IecTypeId.M_ME_TE_1 or IecTypeId.M_ME_TF_1 or IecTypeId.M_IT_TB_1
            or IecTypeId.C_SE_TA_1 or IecTypeId.C_SE_TB_1 or IecTypeId.C_SE_TC_1 => 7,
        _ => 0
    };

    public static byte[] Encode(DateTime time)
    {
        int ms = time.Millisecond + time.Second * 1000;
        return
        [
            (byte)(ms & 0xFF), (byte)((ms >> 8) & 0xFF),
            (byte)time.Minute, (byte)time.Hour,
            (byte)(time.Day | (((int)time.DayOfWeek + 6) % 7 << 5)),
            (byte)time.Month, (byte)(time.Year % 100)
        ];
    }

    public static DateTime Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 7) return DateTime.Now;
        int ms = bytes[0] | (bytes[1] << 8);
        int year = 2000 + (bytes[6] & 0x7F);
        try
        {
            return new DateTime(Math.Clamp(year, 1, 9999), Math.Clamp(bytes[5] & 0x0F, 1, 12),
                Math.Clamp(bytes[4] & 0x1F, 1, 31), bytes[3] & 0x1F, bytes[2] & 0x3F,
                ms / 1000, Math.Clamp(ms % 1000, 0, 999));
        }
        catch { return DateTime.Now; }
    }
}

/// <summary>ASDU 命令信息元素构造器与解析器（纯字节，无第三方库）。</summary>
public static class IecElements
{
    public static byte[] Single(bool on, bool select = false) =>
        [(byte)((on ? 1 : 0) | (select ? 0x80 : 0))];

    public static byte[] Double(int state, bool select = false) =>
        [(byte)((Math.Clamp(state, 0, 3)) | (select ? 0x80 : 0))];

    public static byte[] SetpointNormalized(float value, bool select = false)
    {
        var data = new byte[3];
        BinaryPrimitives.WriteInt16LittleEndian(data, (short)Math.Clamp(value * 32768f, -32768, 32767));
        data[2] = select ? (byte)0x80 : (byte)0;
        return data;
    }

    public static byte[] SetpointScaled(int value, bool select = false)
    {
        var data = new byte[3];
        BinaryPrimitives.WriteInt16LittleEndian(data, (short)Math.Clamp(value, short.MinValue, short.MaxValue));
        data[2] = select ? (byte)0x80 : (byte)0;
        return data;
    }

    public static byte[] SetpointShort(float value, bool select = false)
    {
        var data = new byte[5];
        BinaryPrimitives.WriteSingleLittleEndian(data, value);
        data[4] = select ? (byte)0x80 : (byte)0;
        return data;
    }

    public static byte[] Interrogation(byte qoi) => [qoi];

    public static byte[] ClockSync(DateTime time) => IecTime.Encode(time);

    public static byte[] EndOfInit() => [0];

    /// <summary>把命令信息元素解析成界面可读的 (类型, 值, IOA)。</summary>
    public static (string Kind, string Value)? ParseCommand(IecAsdu asdu, IecInfoObject obj)
    {
        var d = obj.Data;
        return asdu.TypeId switch
        {
            IecTypeId.C_SC_NA_1 or IecTypeId.C_SC_TA_1 when d.Length >= 1 =>
                ("单点命令", (d[0] & 0x01) != 0 ? "合闸" : "分闸"),
            IecTypeId.C_DC_NA_1 or IecTypeId.C_DC_TA_1 when d.Length >= 1 =>
                ("双点命令", (d[0] & 0x03) switch { 1 => "分闸", 2 => "合闸", 3 => "无效", _ => "中间" }),
            IecTypeId.C_LC_NA_1 when d.Length >= 1 =>
                ("升降命令", (d[0] & 0x03).ToString(CultureInfo.InvariantCulture)),
            IecTypeId.C_SE_NA_1 or IecTypeId.C_SE_TA_1 when d.Length >= 2 =>
                ("归一化设点", (BinaryPrimitives.ReadInt16LittleEndian(d) / 32768f).ToString("F5", CultureInfo.InvariantCulture)),
            IecTypeId.C_SE_NB_1 or IecTypeId.C_SE_TB_1 when d.Length >= 2 =>
                ("标度化设点", BinaryPrimitives.ReadInt16LittleEndian(d).ToString(CultureInfo.InvariantCulture)),
            IecTypeId.C_SE_NC_1 or IecTypeId.C_SE_TC_1 when d.Length >= 4 =>
                ("浮点设点", BinaryPrimitives.ReadSingleLittleEndian(d).ToString("F3", CultureInfo.InvariantCulture)),
            _ => null
        };
    }
}
