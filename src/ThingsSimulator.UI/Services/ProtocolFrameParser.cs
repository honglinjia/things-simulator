using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Dlt;
using ThingsSimulator.Protocols.IEC60870;

namespace ThingsSimulator.UI.Services;

/// <summary>左侧菜单中一个协议解析器的静态描述。</summary>
public sealed record ParserOption(
    string Key, string Label, string Family, string Sample, bool DefaultHex, string Hint);

/// <summary>解析器输出的一行字段。Level=1 表示上一层字段的子项；Raw 是该字段对应的原始字节 HEX。</summary>
public sealed record ParserField(string Name, string Value, string Meaning, int Level = 0, string Raw = "")
{
    /// <summary>用两个空格表示一层，避免引入额外转换器。</summary>
    public string DisplayName => new string(' ', Level * 2) + Name;
}

/// <summary>一次解析的完整结果：Summary 是一句话结论，Fields 是逐层拆解。</summary>
public sealed record ParserResult
{
    public bool Ok { get; init; }
    public string Summary { get; init; } = string.Empty;
    public string Error { get; init; } = string.Empty;
    public IReadOnlyList<ParserField> Fields { get; init; } = [];

    /// <summary>协议键，用于把字段列表还原成「上帧头 / 中 ASDU / 下明细」的分层图。</summary>
    public string ProtocolKey { get; init; } = string.Empty;

    /// <summary>本次输入的原始字节（HEX），用于时序图中替换当前步骤的报文。</summary>
    public string RawHex { get; init; } = string.Empty;

    public ParserDiagram Diagram => ParserDiagram.Build(ProtocolKey, Fields);

    /// <summary>当前协议的主从时序；解析后当前步骤显示本帧报文并高亮。</summary>
    public ParserSequenceDiagram SequenceDiagram =>
        ParserSequenceDiagram.Build(ProtocolKey, Fields, RawHex);

    public static ParserResult Success(string summary, IReadOnlyList<ParserField> fields, string protocolKey = "") =>
        new() { Ok = true, Summary = summary, Fields = fields, ProtocolKey = protocolKey };

    public static ParserResult Fail(string error) =>
        new() { Ok = false, Summary = "解析失败", Error = error, Fields = [] };
}

/// <summary>
/// 协议报文解析器：输入一帧原始报文，输出逐层字段说明。
/// 刻意与通信会话解耦——不连设备、不启停链路，粘贴报文即可解析。
/// </summary>
public static class ProtocolFrameParser
{
    private sealed record ProtectionAsdu(byte Type, byte Cot, byte Ca, byte Fun, byte Inf, byte[] Data);

    private sealed class Builder
    {
        public readonly List<ParserField> Fields = [];

        public void Add(string name, string value, string meaning, int level = 0, string raw = "") =>
            Fields.Add(new ParserField(name, value, meaning, level, raw));
    }

    private static string Hx(ReadOnlySpan<byte> bytes) => Convert.ToHexString(bytes);

    // ---------------------------------------------------------------- 目录与示例

    public static IReadOnlyList<ParserOption> Options { get; } =
    [
        new("iec101", "101 解析器", "IEC 60870-5-101", SampleIec101(), true,
            "FT1.2 可变帧：68 L L 68 C A ASDU CS 16。可解析主站/从站固定帧、单字符 E5 与遥测 ASDU。"),
        new("iec102", "102 解析器", "IEC 60870-5-102", SampleIec102(), true,
            "累计量规约：ASDU = Type/VSQ/COT/CA(2B)/IOA(2B)/累计量 + CP40 时标。"),
        new("iec103", "103 解析器", "IEC 60870-5-103", SampleIec103(), true,
            "继电保护接口：ASDU = Type/VSQ/COT/CA/FUN/INF/Info，支持测量值与带时标报文。"),
        new("iec104", "104 解析器", "IEC 60870-5-104", SampleIec104(), true,
            "TCP 上的 APDU：68 长度 4 字节控制域 ASDU，区分 I/S/U 帧并解出序号与信息对象。"),
        new("dlt645", "645 解析器", "DL/T 645-2007", SampleDlt645(), true,
            "电表帧：FE…68 地址 68 C L DATA CS 16，地址与 DATA 均减 0x33 后解释。"),
        new("dlt667", "667 解析器", "DL/T 667-1999", SampleDlt667(), true,
            "保护设备通信规约：FT1.2 承载，ASDU 含 FUN/INF，结构与 103 对齐。"),
        new("dlt719", "719 解析器", "DL/T 719-2000", SampleDlt719(), true,
            "电能累计量传输规约：FT1.2 承载，ASDU 含 2 字节 CA/IOA 与 BCR + CP40。"),
        new("dlt698", "698 解析器", "DL/T 698.45", SampleDlt698(), true,
            "DL/T 698.45 标准帧：68 L C SA CA HCS APDU FCS 16，CRC-16/X-25 两级校验，按 OAD（OI/属性/索引）访问对象。"),
        new("modbustcp", "Modbus TCP 解析器", "Modbus TCP", "00 01 00 00 00 06 01 03 00 00 00 02", true,
            "MBAP 头 + PDU：解析事务号、单元号，以及功能码/寄存器地址/数量/值。"),
        new("modbusrtu", "Modbus RTU 解析器", "Modbus RTU", SampleModbusRtu(), true,
            "站号 + PDU + CRC16：校验 CRC 后解析功能码、寄存器地址与数据。"),
        new("rawserial", "裸串口解析器", "裸串口", "TEMP=23.5\r\n", false,
            "无结构规约：按 UTF-8/HEX 解释原始字节，并识别 LF/CR/CRLF 帧分隔符。")
    ];

    public static ParserOption? Find(string key) => Options.FirstOrDefault(o => o.Key == key);

    // ---------------------------------------------------------------- 入口

    public static ParserResult Parse(ParserOption option, string input, bool hex, int addressLength)
    {
        if (string.IsNullOrWhiteSpace(input)) return ParserResult.Fail("请先输入报文，或点击「示例」载入一帧。");

        if (!TryDecodeInput(input, hex, out var frame, out var decodeError))
            return ParserResult.Fail(decodeError);

        if (frame.Length == 0) return ParserResult.Fail("报文字节为空。");

        var parsed = option.Key switch
        {
            "iec104" => ParseIec104(frame),
            "iec101" or "iec102" or "iec103" or "dlt667" or "dlt719" =>
                ParseFt12(frame, option, Math.Clamp(addressLength, 0, 2)),
            "dlt645" => ParseDlt645(frame),
            "dlt698" => ParseDlt698(frame),
            "modbustcp" => ParseModbusTcp(frame),
            "modbusrtu" => ParseModbusRtu(frame),
            "rawserial" => ParseRawSerial(frame),
            _ => ParserResult.Fail($"尚未注册的解析器：{option.Key}")
        };
        return parsed with { ProtocolKey = option.Key, RawHex = Hx(frame) };
    }

    private static bool TryDecodeInput(string input, bool hex, out byte[] bytes, out string error)
    {
        bytes = [];
        error = string.Empty;
        if (hex)
        {
            var clean = new string(input.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
            if (clean.Length == 0) { error = "没有找到十六进制字符（0-9 / A-F）。"; return false; }
            if (clean.Length % 2 != 0)
            {
                error = $"HEX 字符数为奇数（{clean.Length}），请检查是否少了一个半字节。";
                return false;
            }
            try { bytes = Convert.FromHexString(clean); }
            catch (FormatException ex) { error = $"HEX 格式错误：{ex.Message}"; return false; }
            return true;
        }

        bytes = Encoding.UTF8.GetBytes(input);
        return true;
    }

    // ---------------------------------------------------------------- IEC 60870-5-104

    private static ParserResult ParseIec104(byte[] frame)
    {
        var b = new Builder();
        if (frame.Length < 6 || frame[0] != 0x68)
            return ParserResult.Fail("104 APDU 必须以 0x68 开始，且至少 6 字节（68 + 长度 + 4 字节控制域）。");

        int declared = frame[1];
        if (declared < 4) return ParserResult.Fail($"APDU 长度域={declared}，但控制域就需要 4 字节。");
        int total = declared + 2;
        if (frame.Length < total)
            return ParserResult.Fail($"帧不完整：长度域声明 {total} 字节，实际只有 {frame.Length} 字节。");

        b.Add("起始符", "68", "APDU 固定起始字节", raw: Hx(frame.AsSpan(0, 1)));
        b.Add("长度域", declared.ToString(CultureInfo.InvariantCulture),
            $"控制域 4 字节 + ASDU {declared - 4} 字节", raw: Hx(frame.AsSpan(1, 1)));
        b.Add("控制域", Convert.ToHexString(frame.AsSpan(2, 4)), "APCI 的 4 字节控制域",
            raw: Hx(frame.AsSpan(2, 4)));

        var apci = Iec104Frame.Decode(frame[..total]);
        if (apci is null)
            return ParserResult.Fail("APCI 控制域非法：既不是 I 帧、S 帧，也不是已定义的 U 帧。");

        string kindText = apci.Kind switch
        {
            Iec104FrameKind.I => "I 帧（编号信息传输）",
            Iec104FrameKind.S => "S 帧（编号确认）",
            _ => "U 帧（控制帧）"
        };
        b.Add("帧类型", kindText, "APCI 低 2 位决定帧类别");
        if (apci.Kind == Iec104FrameKind.I)
        {
            b.Add("发送序号 Ns", apci.SendSeq.ToString(CultureInfo.InvariantCulture), "本端已发送并被编号的 APDU 计数");
            b.Add("接收序号 Nr", apci.RecvSeq.ToString(CultureInfo.InvariantCulture), "期待收到的下一帧编号");
        }
        else if (apci.Kind == Iec104FrameKind.S)
        {
            b.Add("接收序号 Nr", apci.RecvSeq.ToString(CultureInfo.InvariantCulture), "S 帧只确认，不带 ASDU");
        }
        else
        {
            b.Add("U 功能码", $"0x{apci.UFunction:X2}", UFunctionName(apci.UFunction));
        }

        if (apci.Asdu.Length == 0)
            return ParserResult.Success(kindText + "：无 ASDU", b.Fields);

        var par = new IecAppParameters(SizeOfCa: 1, SizeOfIoa: 3, SizeOfCot: 1);
        var asdu = IecAsdu.Decode(apci.Asdu, par);
        if (asdu is null) return ParserResult.Fail("APCI 后面的 ASDU 无法解码（类型/长度不匹配）。");

        b.Add("ASDU 类型", $"{asdu.TypeName} ({ (byte)asdu.TypeId:X2})", "Type Identifier",
            raw: apci.Asdu.Length > 0 ? $"{(byte)asdu.TypeId:X2}" : "");
        b.Add("VSQ", $"SQ={(asdu.Sequenced ? 1 : 0)} 数量={asdu.Count}", "可变结构限定词：最高位表示连续寻址",
            raw: apci.Asdu.Length > 1 ? $"{apci.Asdu[1]:X2}" : "");
        b.Add("传送原因 COT", $"{asdu.Cot} ({ (byte)asdu.Cot:X2})",
            $"测试={asdu.Test} 否定确认={asdu.Negative}",
            raw: apci.Asdu.Length > 2 ? $"{apci.Asdu[2]:X2}" : "");
        b.Add("公共地址 CA", asdu.Ca.ToString(CultureInfo.InvariantCulture), "站地址/公共地址",
            raw: apci.Asdu.Length > 3 ? $"{apci.Asdu[3]:X2}" : "");

        var points = IecAsduCodec.Decode(asdu, par);
        if (points.Count == 0)
        {
            foreach (var obj in asdu.Objects)
                b.Add($"IOA={obj.IoA}", Convert.ToHexString(obj.Data), "命令或系统类 ASDU，按原始信息体显示", 1);
        }
        else
        {
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                b.Add($"对象 {i + 1} · IOA={p.IoA}", p.Value,
                    $"{p.Kind.Display()} · 品质={(p.Good ? "有效" : "无效")}", 1);
            }
        }

        return ParserResult.Success($"{kindText} · {asdu.TypeName} · {asdu.Count} 个对象", b.Fields);
    }

    private static string UFunctionName(byte code) => code switch
    {
        Iec104Frame.StartDtAct => "启动数据传输 STARTDT ACT",
        Iec104Frame.StartDtCon => "启动数据传输确认 STARTDT CON",
        Iec104Frame.StopDtAct => "停止数据传输 STOPDT ACT",
        Iec104Frame.StopDtCon => "停止数据传输确认 STOPDT CON",
        Iec104Frame.TestFrAct => "测试帧 TESTFR ACT",
        Iec104Frame.TestFrCon => "测试帧确认 TESTFR CON",
        _ => "未定义的 U 功能码"
    };

    // ---------------------------------------------------------------- FT1.2：101/102/103/719/667

    private static ParserResult ParseFt12(byte[] frame, ParserOption option, int addressLength)
    {
        var b = new Builder();

        if (frame.Length == 1 && frame[0] == 0xE5)
        {
            b.Add("单字符确认", "E5", "FT1.2 的肯定确认，无地址与 ASDU", raw: "E5");
            return ParserResult.Success("FT1.2 单字符确认 E5", b.Fields);
        }

        if (frame.Length >= 4 && frame[0] == 0x10)
        {
            int fixedLength = 4 + addressLength;
            if (frame.Length < fixedLength)
                return ParserResult.Fail($"固定帧至少需要 {fixedLength} 字节，当前 {frame.Length} 字节。");
            if (frame[^1] != 0x16) return ParserResult.Fail("固定帧必须以 0x16 结束。");

            byte cs = 0;
            for (int i = 1; i < fixedLength - 2; i++) cs += frame[i];
            bool csOk = cs == frame[fixedLength - 2];

            b.Add("起始符", "10", "FT1.2 固定帧", raw: Hx(frame.AsSpan(0, 1)));
            AddLinkControl(b, frame[1]);
            b.Add("链路地址 A", ReadLe(frame.AsSpan(2, addressLength)).ToString(CultureInfo.InvariantCulture),
                $"{addressLength} 字节，低字节在前", raw: Hx(frame.AsSpan(2, addressLength)));
            b.Add("校验和 CS", $"0x{frame[fixedLength - 2]:X2}", csOk ? "校验通过" : $"应为 0x{cs:X2}，校验失败",
                raw: Hx(frame.AsSpan(fixedLength - 2, 1)));
            b.Add("结束符", "16", "固定帧结束", raw: Hx(frame.AsSpan(fixedLength - 1, 1)));
            if (!csOk) return ParserResult.Fail($"链路校验和错误：收到 0x{frame[fixedLength - 2]:X2}，应为 0x{cs:X2}。");
            return ParserResult.Success("FT1.2 固定帧（确认或数据请求）", b.Fields);
        }

        if (frame.Length < 6 || frame[0] != 0x68)
            return ParserResult.Fail("FT1.2 可变帧必须以 68 L L 68 开始；固定帧以 10 开始，单字符确认为 E5。");
        if (frame[1] != frame[2]) return ParserResult.Fail($"两个长度域不一致：{frame[1]:X2} / {frame[2]:X2}。");
        if (frame[3] != 0x68) return ParserResult.Fail("第 4 字节应为第二个 0x68。");

        int length = frame[1];
        int total = length + 6;
        if (frame.Length < total)
            return ParserResult.Fail($"帧不完整：长度域声明 {total} 字节，实际 {frame.Length} 字节。");
        if (frame[total - 1] != 0x16) return ParserResult.Fail("可变帧必须以 0x16 结束。");

        byte checksum = 0;
        for (int i = 4; i < 4 + length; i++) checksum += frame[i];
        bool checksumOk = checksum == frame[4 + length];

        b.Add("起始符", "68 L L 68", "FT1.2 可变帧头", raw: Hx(frame.AsSpan(0, 4)));
        b.Add("长度域 L", length.ToString(CultureInfo.InvariantCulture), "C + 地址 + ASDU 的字节数（不含 CS 与 16）",
            raw: Hx(frame.AsSpan(1, 2)));
        AddLinkControl(b, frame[4]);
        b.Add("链路地址 A", ReadLe(frame.AsSpan(5, addressLength)).ToString(CultureInfo.InvariantCulture),
            $"{addressLength} 字节，低字节在前", raw: Hx(frame.AsSpan(5, addressLength)));

        int asduStart = 5 + addressLength;
        int asduEnd = 4 + length;
        if (asduStart > asduEnd) return ParserResult.Fail("链路地址字节数超过帧长度，请把左侧「链路地址字节」改成 0 或 1。");

        var asduBytes = frame.AsSpan(asduStart, asduEnd - asduStart).ToArray();
        b.Add("ASDU", Convert.ToHexString(asduBytes), $"{asduBytes.Length} 字节，已剥离 C 与链路地址",
            raw: Hx(asduBytes));
        b.Add("校验和 CS", $"0x{frame[4 + length]:X2}", checksumOk ? "校验通过" : $"应为 0x{checksum:X2}，校验失败",
            raw: Hx(frame.AsSpan(4 + length, 1)));
        b.Add("结束符", "16", "可变帧结束", raw: Hx(frame.AsSpan(total - 1, 1)));
        if (!checksumOk) return ParserResult.Fail($"链路校验和错误：收到 0x{frame[4 + length]:X2}，应为 0x{checksum:X2}。");

        if (asduBytes.Length == 0) return ParserResult.Success("FT1.2 可变帧：空 ASDU", b.Fields);

        switch (option.Key)
        {
            case "iec101":
                AddIec101Asdu(b, asduBytes);
                return ParserResult.Success("IEC 60870-5-101 用户数据帧", b.Fields);
            case "iec102":
                AddCounterAsdu(b, asduBytes, "IEC 60870-5-102",
                    Iec102Spec.TypeName, Iec102Spec.Describe,
                    raw => Iec102Spec.Asdu.Decode(raw) is { } a
                        ? (a.Type, a.Cot, a.Ca, a.Objects.Select(o => (o.Ioa, o.Data)).ToList()) : null,
                    raw => Iec102Spec.Asdu.ParseCounter(raw));
                return ParserResult.Success("IEC 60870-5-102 累计量 ASDU", b.Fields);
            case "dlt719":
                AddCounterAsdu(b, asduBytes, "DL/T 719-2000",
                    Dlt719Spec.TypeName, Dlt719Spec.Describe,
                    raw => Dlt719Spec.Asdu.Decode(raw) is { } a
                        ? (a.Type, a.Cot, a.Ca, a.Objects.Select(o => (o.Ioa, o.Data)).ToList()) : null,
                    raw => Dlt719Spec.Asdu.ParseCounter(raw));
                return ParserResult.Success("DL/T 719-2000 累计量 ASDU", b.Fields);
            case "iec103":
                AddProtectionAsdu(b, asduBytes,
                    Iec103Spec.TypeName, Iec103Spec.FunName, Iec103Spec.Describe,
                    raw => Iec103Spec.Asdu.Decode(raw) is { } a
                        ? new ProtectionAsdu(a.Type, a.Cot, a.Ca, a.Fun, a.Inf, a.Data) : null);
                return ParserResult.Success("IEC 60870-5-103 保护 ASDU", b.Fields);
            case "dlt667":
                AddProtectionAsdu(b, asduBytes,
                    Dlt667Spec.TypeName, Dlt667Spec.FunName, Dlt667Spec.Describe,
                    raw => Dlt667Spec.Asdu.Decode(raw) is { } a
                        ? new ProtectionAsdu(a.Type, a.Cot, a.Ca, a.Fun, a.Inf, a.Data) : null);
                return ParserResult.Success("DL/T 667-1999 保护 ASDU", b.Fields);
            default:
                return ParserResult.Fail($"FT1.2 解析器不支持 {option.Key}");
        }
    }

    private static void AddLinkControl(Builder b, byte c)
    {
        bool dir = (c & 0x80) != 0;
        bool prm = (c & 0x40) != 0;
        bool fcb = (c & 0x20) != 0;
        bool fcv = (c & 0x10) != 0;
        int fc = c & 0x0F;
        b.Add("控制域 C", $"0x{c:X2}", $"DIR={(dir ? "从站→主站" : "主站→从站")} PRM={(prm ? 1 : 0)} FCB={(fcb ? 1 : 0)} FCV={(fcv ? 1 : 0)}",
            raw: $"{c:X2}");
        b.Add("链路功能码 FC", fc.ToString(CultureInfo.InvariantCulture), FcName(fc, prm), raw: $"{c:X2}");
    }

    private static string FcName(int fc, bool prm) => prm switch
    {
        true => fc switch
        {
            3 => "用户数据（本项目中主站发送）",
            4 => "用户数据，需要确认",
            9 => "请求访问需求",
            10 => "请求 2 级数据（本项目实现）",
            11 => "请求 1 级数据（本项目实现）",
            _ => "主站侧功能码"
        },
        false => fc switch
        {
            0 => "肯定确认 ACK",
            1 => "否定确认 NACK",
            _ => "从站侧功能码"
        }
    };

    private static void AddIec101Asdu(Builder b, byte[] asduBytes)
    {
        var par = new IecAppParameters(SizeOfCa: 1, SizeOfIoa: 3, SizeOfCot: 1);
        var asdu = IecAsdu.Decode(asduBytes, par);
        if (asdu is null) { b.Add("ASDU 解码", "失败", "类型标识或长度不匹配", 1); return; }

        b.Add("ASDU 类型", $"{asdu.TypeName} ({ (byte)asdu.TypeId:X2})", "Type Identifier", 1,
            raw: asduBytes.Length > 0 ? $"{(byte)asdu.TypeId:X2}" : "");
        b.Add("VSQ", $"SQ={(asdu.Sequenced ? 1 : 0)} 数量={asdu.Count}", "可变结构限定词", 1,
            raw: asduBytes.Length > 1 ? $"{asduBytes[1]:X2}" : "");
        b.Add("传送原因 COT", $"{asdu.Cot} ({ (byte)asdu.Cot:X2})",
            $"测试={asdu.Test} 否定={asdu.Negative}", 1,
            raw: asduBytes.Length > 2 ? $"{asduBytes[2]:X2}" : "");
        b.Add("公共地址 CA", asdu.Ca.ToString(CultureInfo.InvariantCulture), "公共地址/站地址", 1,
            raw: asduBytes.Length > 3 ? $"{asduBytes[3]:X2}" : "");

        var points = IecAsduCodec.Decode(asdu, par);
        foreach (var p in points)
        {
            var matched = asdu.Objects.FirstOrDefault(o => o.IoA == p.IoA);
            b.Add($"IOA={p.IoA}", p.Value, $"{p.Kind.Display()} · 品质={(p.Good ? "有效" : "无效")}", 2,
                raw: matched is null ? "" : Convert.ToHexString(matched.Data));
        }
        if (points.Count == 0)
            foreach (var obj in asdu.Objects)
                b.Add($"IOA={obj.IoA}", Convert.ToHexString(obj.Data), "命令/系统类 ASDU 原始信息体", 2,
                    raw: Convert.ToHexString(obj.Data));
    }

    private static void AddCounterAsdu(
        Builder b, byte[] asduBytes, string protocol,
        Func<byte, string> typeName, Func<byte[], string> describe,
        Func<byte[], (byte Type, byte Cot, int Ca, List<(int Ioa, byte[] Data)> Objects)?> decode,
        Func<byte[], (int Value, int Seq, bool Carry, bool Adjusted, bool Invalid, DateTime Time)?> parseCounter)
    {
        b.Add("ASDU 摘要", describe(asduBytes), $"{protocol} 协议栈生成的完整解读", 1);
        var parsed = decode(asduBytes);
        if (parsed is null) { b.Add("ASDU 解码", "失败", "长度或类型不匹配", 1); return; }
        var a = parsed.Value;
        b.Add("ASDU 类型", $"{typeName(a.Type)} ({a.Type:X2})", "Type Identifier", 1);
        b.Add("传送原因 COT", a.Cot.ToString(CultureInfo.InvariantCulture), "Cause of Transmission", 1);
        b.Add("公共地址 CA", a.Ca.ToString(CultureInfo.InvariantCulture), "2 字节，低字节在前", 1);
        b.Add("对象数", a.Objects.Count.ToString(CultureInfo.InvariantCulture), "VSQ 低 7 位", 1);

        foreach (var (ioa, data) in a.Objects)
        {
            var counter = parseCounter(data);
            if (counter is not null)
            {
                var c = counter.Value;
                b.Add($"IOA={ioa} 累计量", c.Value.ToString(CultureInfo.InvariantCulture),
                    $"顺序号={c.Seq} CY={(c.Carry ? 1 : 0)} 调整={(c.Adjusted ? 1 : 0)} IV={(c.Invalid ? 1 : 0)}", 2);
                b.Add($"IOA={ioa} 时标", c.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    "CP40 五字节时标", 2);
            }
            else b.Add($"IOA={ioa}", Convert.ToHexString(data), "非累计量信息体", 2);
        }
    }

    private static void AddProtectionAsdu(
        Builder b, byte[] asduBytes,
        Func<byte, string> typeName, Func<byte, string> funName, Func<byte[], string> describe,
        Func<byte[], ProtectionAsdu?> decode)
    {
        b.Add("ASDU 摘要", describe(asduBytes), "协议栈生成的完整解读", 1);
        var a = decode(asduBytes);
        if (a is null) { b.Add("ASDU 解码", "失败", "长度不足 6 字节", 1); return; }

        b.Add("ASDU 类型", $"{typeName(a.Type)} ({a.Type:X2})", "Type Identifier", 1);
        b.Add("传送原因 COT", a.Cot.ToString(CultureInfo.InvariantCulture), "Cause of Transmission", 1);
        b.Add("公共地址 CA", a.Ca.ToString(CultureInfo.InvariantCulture), "装置地址", 1);
        b.Add("功能类型 FUN", $"0x{a.Fun:X2} ({funName(a.Fun)})", "保护功能分类", 1);
        b.Add("信息序号 INF", a.Inf.ToString(CultureInfo.InvariantCulture), " FUN 下的具体信息", 1);
        b.Add("信息对象地址 IOA", (a.Fun * 256 + a.Inf).ToString(CultureInfo.InvariantCulture),
            "IOA = FUN × 256 + INF", 1);
        b.Add("信息体数据", Convert.ToHexString(a.Data), "按类型解释的测量值/命令/时标", 1);
    }

    // ---------------------------------------------------------------- DL/T 645-2007

    private static ParserResult ParseDlt645(byte[] frame)
    {
        if (!Dlt645Framing.TryParse(frame, out var f))
            return ParserResult.Fail("645 帧校验失败：请检查 68 起始符、长度域、地址/DATA 的 0x33 偏移与 CS 校验和。");

        var b = new Builder();
        int preamble = 0;
        while (preamble < frame.Length && frame[preamble] == Dlt645Framing.Preamble) preamble++;
        int length = frame[preamble + 9];
        b.Add("前导字节 FE", preamble.ToString(CultureInfo.InvariantCulture), "唤醒字节，可省略",
            raw: preamble > 0 ? Hx(frame.AsSpan(0, preamble)) : "");
        b.Add("起始符", "68", "帧起始", raw: Hx(frame.AsSpan(preamble, 1)));
        b.Add("通讯地址", f.Address, "12 位地址，低字节在前，已减 0x33",
            raw: Hx(frame.AsSpan(preamble + 1, 6)));
        b.Add("控制码 C", $"0x{f.Control:X2}",
            $"D7 方向={(f.FromSlave ? "从站→主站" : "主站→从站")} D6 异常={(f.Abnormal ? 1 : 0)} D5 后续={(f.FollowUp ? 1 : 0)}",
            raw: Hx(frame.AsSpan(preamble + 8, 1)));
        b.Add("功能码", f.Function.ToString(CultureInfo.InvariantCulture), f.FunctionName,
            raw: Hx(frame.AsSpan(preamble + 8, 1)));
        b.Add("数据长度 L", length.ToString(CultureInfo.InvariantCulture), "DATA 域字节数",
            raw: Hx(frame.AsSpan(preamble + 9, 1)));
        b.Add("数据域 DATA", Convert.ToHexString(f.Data), "已逐字节减 0x33",
            raw: Hx(frame.AsSpan(preamble + 10, length)));
        b.Add("校验和 CS", $"0x{frame[preamble + 10 + length]:X2}", "从第一个 68 累加到 DATA 末尾，校验通过",
            raw: Hx(frame.AsSpan(preamble + 10 + length, 1)));
        b.Add("结束符", "16", "帧结束", raw: Hx(frame.AsSpan(preamble + 11 + length, 1)));

        if (f.Abnormal)
        {
            if (f.Data.Length > 0)
                b.Add("错误信息", Dlt645Framing.ErrorText(f.Data[0]), "异常应答时 DATA 首字节为错误码", 1);
            return ParserResult.Success($"645 异常应答 · {f.FunctionName}", b.Fields);
        }

        if (f.Data.Length >= 4 && f.Function is 0x01 or 0x02 or 0x04 or 0x12)
        {
            int ioa = Dlt645Framing.DiToIoA(f.Data[0], f.Data[1], f.Data[2], f.Data[3]);
            var def = Dlt645Framing.FindDataId(ioa);
            b.Add("数据标识 DI", Convert.ToHexString(f.Data[..4]),
                $"{ioa:D8} · {def?.Name ?? Dlt645Framing.NameOf(ioa)}", 1);
            if (f.Data.Length > 4)
            {
                var value = Dlt645Framing.DecodeValue(ioa, f.Data.AsSpan(4));
                b.Add("数据值", value, string.IsNullOrWhiteSpace(def?.Unit) ? "BCD 解码" : $"单位 {def.Unit}", 1);
            }
            else b.Add("数据值", "(读数据请求，无数据值)", "主站请求帧只带 DI", 1);
        }
        else if ((f.Function == 0x03 || f.Function == 0x05) && f.Data.Length >= 6)
        {
            b.Add("通讯地址(数据域)", Dlt645Framing.ParseAddress(f.Data.AsSpan(0, 6)), "读/写通讯地址的应答数据", 1);
        }
        else if (f.Function == 0x06 && f.Data.Length >= 6)
        {
            b.Add("校时时间", Dlt645Framing.DecodeValue(80000, f.Data.AsSpan(0, 6)), "BCD 日期时间", 1);
        }

        return ParserResult.Success($"645 {f.FunctionName} · 地址 {f.Address}", b.Fields);
    }

    // ---------------------------------------------------------------- DL/T 698.45

    private static ParserResult ParseDlt698(byte[] input)
    {
        int baseIdx = Array.IndexOf(input, (byte)0x68);
        var frame = baseIdx > 0 ? input[baseIdx..] : input;
        var f = Dlt698Framing.TryExtract(frame, out _);
        if (f is null)
            return ParserResult.Fail("698 帧校验失败：请检查 68 起始符、长度域 L（bit0..13）、地址域描述符、HCS/FCS（CRC-16/X-25）与 16 结束符，或 APDU 是否属于支持子集（Normal 单对象服务）。");

        int length = frame[1] | (frame[2] << 8);
        int saLen = Dlt698Framing.AddressLengthOf(f.AddressDescriptor);
        int addrStart = 4;
        int saStart = addrStart + 1;
        int caStart = saStart + saLen;
        int hcsPos = caStart + 1;
        int fcsPos = frame.Length - 3;
        int apduStart = hcsPos + 2;

        var b = new Builder();
        b.Add("起始符", "68", "帧起始字符（串口传输可在其前加 4 个 FEH 前导码）", raw: Hx(frame.AsSpan(0, 1)));
        b.Add("长度域 L", length.ToString(CultureInfo.InvariantCulture),
            "bit0..13 为帧数据长度，等于除 68、16 之外的帧字节数（含 L 自身、C、地址域、HCS、APDU、FCS，低字节在前）",
            raw: Hx(frame.AsSpan(1, 2)));
        string dirPrm = (f.FromSlave, f.Prm) switch
        {
            (false, true) => "客户机发起的请求",
            (true, true) => "服务器对客户机请求的响应",
            (true, false) => "服务器发起的上报",
            _ => "客户机对上报的响应"
        };
        b.Add("控制域 C", $"0x{f.Control:X2}",
            $"DIR={(f.FromSlave ? 1 : 0)}（{dirPrm}），PRM={(f.Prm ? 1 : 0)}，分帧={(f.Segmented ? 1 : 0)}，SC扰码={(f.Scrambled ? 1 : 0)}，功能码={f.ControlFunction}（1 链路管理 / 3 用户数据）",
            raw: Hx(frame.AsSpan(3, 1)));
        b.Add("地址描述符", $"0x{f.AddressDescriptor:X2}",
            $"地址类型={(f.AddressType switch { 0 => "单地址（压缩 BCD）", 1 => "通配地址", 2 => "组地址", _ => "广播地址" })}，逻辑地址={f.LogicalAddressField}，SA 长度 {saLen} 字节",
            raw: Hx(frame.AsSpan(addrStart, 1)));
        b.Add("服务器地址 SA", f.AddressText, "服务器（从站/电表）地址，压缩 BCD 高字节在前", raw: Hx(frame.AsSpan(saStart, saLen)));
        b.Add("客户机地址 CA", f.ClientAddress.ToString("X2", CultureInfo.InvariantCulture), "1 字节客户机（主站）地址，0 表示不关注", raw: Hx(frame.AsSpan(caStart, 1)));
        b.Add("帧头校验 HCS", $"0x{(frame[hcsPos] | (frame[hcsPos + 1] << 8)):X4}",
            "CRC-16/X-25，覆盖长度域 L + 控制域 C + 地址域 A（不含 68H 与 HCS 自身），低字节在前，校验通过",
            raw: Hx(frame.AsSpan(hcsPos, 2)));

        if (f.IsLinkManagement)
        {
            b.Add("服务类型", $"0x{f.Service:X2} {f.FunctionName}", "LINK-APDU 服务标签（01H 请求 / 81H 响应）", raw: Hx(frame.AsSpan(apduStart, 1)));
            b.Add("PIID", $"0x{f.Piid:X2}", "服务序号-优先级-ACD", raw: Hx(frame.AsSpan(apduStart + 1, 1)));
            if (f.Service == 0x01 && f.Data.Length >= 13)
            {
                b.Add("请求类型", f.Data[0].ToString(), f.Data[0] switch { 0 => "登录（预连接建立）", 1 => "心跳", 2 => "退出登录", _ => "未知类型" },
                    raw: Hx(frame.AsSpan(apduStart + 2, 1)));
                int hb = (f.Data[1] << 8) | f.Data[2];
                b.Add("心跳周期", $"{hb} s", "long-unsigned，高字节在前，单位秒", raw: Hx(frame.AsSpan(apduStart + 3, 2)));
            }
            b.Add("链路数据", Convert.ToHexString(f.Data), "LINK-APDU 后续字段（心跳周期 / date_time 等，不带 Data 类型标签）",
                raw: f.Data.Length > 0 ? Hx(frame.AsSpan(apduStart + 2, f.Data.Length)) : string.Empty);
            b.Add("帧校验 FCS", $"0x{(frame[fcsPos] | (frame[fcsPos + 1] << 8)):X4}",
                "CRC-16/X-25，覆盖除 68H、16H 与 FCS 自身之外的整帧全部字节（含 HCS），校验通过", raw: Hx(frame.AsSpan(fcsPos, 2)));
            b.Add("结束符", "16", "帧结束字符 16H", raw: Hx(frame.AsSpan(frame.Length - 1, 1)));
            return ParserResult.Success($"698 {f.FunctionName} · PIID {f.Piid:X2}", b.Fields);
        }

        b.Add("服务类型", $"{f.Service:X2} {f.FunctionName}",
            "Client-APDU / Server-APDU 外层服务 CHOICE 标签（05 读、06 写、85 读响应、86 写响应、88 上报通知）",
            raw: Hx(frame.AsSpan(apduStart, 1)));
        b.Add("服务子类型", $"{f.SubType:X2} Normal 单对象", "内层 CHOICE 子类型 [1] = 单个对象属性的请求/响应", raw: Hx(frame.AsSpan(apduStart + 1, 1)));
        b.Add("PIID", $"0x{f.Piid:X2}",
            $"优先级={((f.Piid & 0x80) != 0 ? "高" : "一般")}，服务序号={f.Piid & 0x3F}（0..63 循环；服务器响应为 PIID-ACD）",
            raw: Hx(frame.AsSpan(apduStart + 2, 1)));

        int oadRawPos = f.Service == 0x88 ? apduStart + 4 : apduStart + 3;
        if (f.Service == 0x88)
            b.Add("上报个数", "1", "REPORT-Notification 对象结果列表元素个数", raw: Hx(frame.AsSpan(apduStart + 3, 1)));
        b.Add("OAD 对象标识", f.OadText, "OAD = OI(2 字节高字节在前) / 属性标识及特征 PI(1 字节) / 属性内元素索引(1 字节)",
            raw: Hx(frame.AsSpan(oadRawPos, 4)));

        int oi = f.OiOfFrame;
        var obj = Dlt698Framing.FindObject(oi);
        b.Add("对象 OI", $"0x{oi:X4}", obj is not null ? $"{obj.Name}（附录 E 标准对象，单位 {obj.Unit}）" : "未在示例目录登记的对象 OI", 1, Hx(frame.AsSpan(oadRawPos, 2)));
        b.Add("属性 PI", $"0x{f.Oad[2]:X2}",
            f.Oad[2] == Dlt698Framing.ValueProperty ? "属性 2 = 对象的值/数值属性" : "本模拟器会话仅处理属性 2（值属性）", 1, Hx(frame.AsSpan(oadRawPos + 2, 1)));
        b.Add("属性索引", $"0x{f.Oad[3]:X2}", "00H 表示整个属性的全部内容", 1, Hx(frame.AsSpan(oadRawPos + 3, 1)));

        if (f.Service == 0x85)
        {
            int choicePos = oadRawPos + 4;
            byte choice = frame[choicePos];
            if (choice == 0x01)
            {
                b.Add("Get-Result", "01 数据", "Get-Result CHOICE：01H 表示后面跟 A-XDR Data", raw: Hx(frame.AsSpan(choicePos, 1)));
            }
            else
            {
                b.Add("Get-Result", "00 错误信息", "Get-Result CHOICE：00H 表示后面跟 1 字节 DAR", raw: Hx(frame.AsSpan(choicePos, 1)));
                b.Add("DAR", $"{f.Dar} {f.DarText}", "数据访问结果枚举（表 34），0 表示成功", raw: Hx(frame.AsSpan(choicePos + 1, 1)));
            }
        }
        else if (f.Service == 0x86)
        {
            int darPos = oadRawPos + 4;
            b.Add("DAR", $"{f.Dar} {f.DarText}", "SET 执行结果 DAR（表 34），0 表示成功", raw: Hx(frame.AsSpan(darPos, 1)));
        }

        b.Add("数据 DATA", f.Data.Length == 0 ? "（无）" : Convert.ToHexString(f.Data),
            f.Data.Length == 0 ? "本帧无返回数据（请求读取或写入确认）" : $"A-XDR 类型数据（含类型标签），{f.Data.Length} 字节；整数多字节高字节在前",
            raw: Convert.ToHexString(f.Data));
        if (f.Data.Length > 0 && Dlt698Framing.TryDecodeValue(oi, f.Data, out var value))
        {
            string unit = string.IsNullOrWhiteSpace(obj?.Unit) ? string.Empty : $" {obj.Unit}";
            b.Add("数据值", value + unit, "按 A-XDR 类型标签与对象换算（10^-Decimals）解码", 2);
        }
        b.Add("可选信息域", f.TimeTagPresent ? "含非零时间标签" : "00H 占位（无）",
            "TimeTag / FollowReport 可选字段以 00H 表示不存在（模拟器不生成非零时间标签）");
        b.Add("帧校验 FCS", $"0x{(frame[fcsPos] | (frame[fcsPos + 1] << 8)):X4}",
            "CRC-16/X-25，覆盖除 68H、16H 与 FCS 自身之外的整帧全部字节（含 HCS），低字节在前，校验通过",
            raw: Hx(frame.AsSpan(fcsPos, 2)));
        b.Add("结束符", "16", "帧结束字符 16H", raw: Hx(frame.AsSpan(frame.Length - 1, 1)));

        string summary = f.Oad.Length == 4
            ? $"698 {f.FunctionName} · PIID {f.Piid:X2} · OAD {f.OadText} · {Dlt698Framing.NameOf(oi)}"
            : $"698 {f.FunctionName} · PIID {f.Piid:X2}";
        return ParserResult.Success(summary, b.Fields);
    }

    // ---------------------------------------------------------------- Modbus

    private static ParserResult ParseModbusTcp(byte[] frame)
    {
        if (frame.Length < 8) return ParserResult.Fail("Modbus TCP 帧至少 8 字节：6 字节 MBAP + 站号 + 功能码。");

        var b = new Builder();
        ushort tid = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(0, 2));
        ushort pid = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(2, 4));
        ushort len = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(4, 6));
        if (pid != 0) return ParserResult.Fail($"MBAP 协议标识应为 0，当前为 {pid}。");
        if (len < 2) return ParserResult.Fail($"MBAP 长度域={len}，至少需要 2 字节（单元标识 + 功能码）。");
        if (6 + len > frame.Length)
            return ParserResult.Fail($"MBAP 长度域={len}，声明 {6 + len} 字节，实际只有 {frame.Length} 字节。");

        b.Add("事务标识 TID", tid.ToString(CultureInfo.InvariantCulture), "请求/应答配对用",
            raw: Hx(frame.AsSpan(0, 2)));
        b.Add("协议标识 PID", pid.ToString(CultureInfo.InvariantCulture), "Modbus TCP 固定为 0",
            raw: Hx(frame.AsSpan(2, 2)));
        b.Add("长度域 LEN", len.ToString(CultureInfo.InvariantCulture), "单元标识 + PDU 的字节数",
            raw: Hx(frame.AsSpan(4, 2)));

        byte unit = frame[6];
        var pdu = frame.AsSpan(7, len - 1).ToArray();
        AddPdu(b, unit, pdu, "TCP");
        return ParserResult.Success($"Modbus TCP · TID={tid} · 单元={unit}", b.Fields);
    }

    private static ParserResult ParseModbusRtu(byte[] frame)
    {
        if (frame.Length < 4) return ParserResult.Fail("Modbus RTU 帧至少 4 字节：站号 + 功能码 + 2 字节 CRC。");

        var b = new Builder();
        ushort received = (ushort)(frame[^2] | (frame[^1] << 8));
        ushort calculated = Crc16(frame.AsSpan(0, frame.Length - 2));
        byte unit = frame[0];
        var pdu = frame.AsSpan(1, frame.Length - 3).ToArray();

        b.Add("站号", unit.ToString(CultureInfo.InvariantCulture), "RTU 从站地址",
            raw: Hx(frame.AsSpan(0, 1)));
        b.Add("CRC16", $"0x{received:X4}",
            calculated == received ? "校验通过（低字节在前）" : $"校验失败，应为 0x{calculated:X4}",
            raw: Hx(frame.AsSpan(frame.Length - 2, 2)));
        b.Add("PDU", Convert.ToHexString(pdu), "功能码 + 数据", raw: Hx(pdu));
        AddPdu(b, unit, pdu, "RTU", 1);

        if (calculated != received)
            return new ParserResult
            {
                Ok = false,
                Summary = "CRC16 校验失败（仍按原始 PDU 解析）",
                Error = $"收到 0x{received:X4}，应为 0x{calculated:X4}。",
                Fields = b.Fields
            };
        return ParserResult.Success($"Modbus RTU · 站号={unit} · CRC 通过", b.Fields);
    }

    private static void AddPdu(Builder b, byte unit, byte[] pdu, string transport, int level = 0)
    {
        if (pdu.Length == 0) { b.Add("PDU", "(空)", "无功能码", level); return; }
        if (transport == "TCP") b.Add("单元标识", unit.ToString(CultureInfo.InvariantCulture), "Unit Identifier", level);

        byte fc = pdu[0];
        b.Add("功能码", $"0x{fc:X2}", FcText(fc), level, raw: $"{fc:X2}");

        if ((fc & 0x80) != 0)
        {
            if (pdu.Length >= 2)
                b.Add("异常码", $"0x{pdu[1]:X2}", ModbusExceptionText(pdu[1]), level + 1);
            return;
        }

        switch (fc)
        {
            case 0x01:
            case 0x02:
            case 0x03:
            case 0x04:
            {
                bool readCoils = fc is 0x01 or 0x02;
                if (pdu.Length == 5)
                {
                    ushort start = ReadBe16(pdu.AsSpan(1));
                    ushort count = ReadBe16(pdu.AsSpan(3));
                    b.Add("方向推断", "请求", "PDU 恰好 5 字节，按请求解析", level + 1);
                    b.Add("起始地址", start.ToString(CultureInfo.InvariantCulture),
                        readCoils ? (fc == 0x01 ? "线圈 0xxxx" : "离散输入 1xxxx") :
                        (fc == 0x03 ? "保持寄存器 4xxxx" : "输入寄存器 3xxxx"), level + 1);
                    b.Add("数量", count.ToString(CultureInfo.InvariantCulture),
                        readCoils ? "线圈/离散输入个数" : "寄存器个数", level + 1);
                }
                else if (pdu.Length >= 2)
                {
                    int byteCount = pdu[1];
                    var data = pdu.AsSpan(2, Math.Min(byteCount, pdu.Length - 2));
                    b.Add("方向推断", "应答", "PDU 含字节计数，按应答解析", level + 1);
                    b.Add("字节数", byteCount.ToString(CultureInfo.InvariantCulture), "后续数据字节数", level + 1);
                    if (readCoils) AddBits(b, data, level + 1);
                    else AddRegisters(b, data, level + 1);
                }
                break;
            }
            case 0x05:
                if (pdu.Length >= 5)
                {
                    b.Add("线圈地址", ReadBe16(pdu.AsSpan(1)).ToString(CultureInfo.InvariantCulture), "写单个线圈", level + 1);
                    b.Add("写入值", $"0x{ReadBe16(pdu.AsSpan(3)):X4}",
                        ReadBe16(pdu.AsSpan(3)) == 0xFF00 ? "ON" : "OFF", level + 1);
                }
                break;
            case 0x06:
                if (pdu.Length >= 5)
                {
                    b.Add("寄存器地址", ReadBe16(pdu.AsSpan(1)).ToString(CultureInfo.InvariantCulture), "写单个寄存器", level + 1);
                    b.Add("写入值", ReadBe16(pdu.AsSpan(3)).ToString(CultureInfo.InvariantCulture),
                        $"0x{ReadBe16(pdu.AsSpan(3)):X4}", level + 1);
                }
                break;
            case 0x0F:
            case 0x10:
                if (pdu.Length >= 6)
                {
                    b.Add("起始地址", ReadBe16(pdu.AsSpan(1)).ToString(CultureInfo.InvariantCulture), "批量写入起始地址", level + 1);
                    b.Add("数量", ReadBe16(pdu.AsSpan(3)).ToString(CultureInfo.InvariantCulture),
                        fc == 0x0F ? "线圈个数" : "寄存器个数", level + 1);
                    int byteCount = pdu[5];
                    b.Add("字节数", byteCount.ToString(CultureInfo.InvariantCulture), "后续数据字节数", level + 1);
                    var data = pdu.AsSpan(6, Math.Min(byteCount, pdu.Length - 6));
                    if (fc == 0x0F) AddBits(b, data, level + 1); else AddRegisters(b, data, level + 1);
                }
                break;
            default:
                b.Add("数据", Convert.ToHexString(pdu.AsSpan(1)), "未内置语义的 PDU，按原始字节显示", level + 1);
                break;
        }
    }

    private static string FcText(byte fc) => fc switch
    {
        0x01 => "读线圈",
        0x02 => "读离散输入",
        0x03 => "读保持寄存器",
        0x04 => "读输入寄存器",
        0x05 => "写单个线圈",
        0x06 => "写单个寄存器",
        0x0F => "写多个线圈",
        0x10 => "写多个寄存器",
        _ => "未内置解释的功能码"
    };

    private static string ModbusExceptionText(byte code) => code switch
    {
        0x01 => "非法功能码",
        0x02 => "非法数据地址",
        0x03 => "非法数据值",
        0x04 => "从站设备故障",
        0x05 => "确认，需长时间处理",
        0x06 => "从站设备忙",
        _ => "保留异常码"
    };

    private static void AddBits(Builder b, ReadOnlySpan<byte> data, int level)
    {
        int shown = Math.Min(data.Length * 8, 32);
        for (int bit = 0; bit < shown; bit++)
        {
            bool on = (data[bit / 8] & (1 << (bit % 8))) != 0;
            b.Add($"位 {bit}", on ? "1 / ON" : "0 / OFF", "小端位序：字节内 bit0 在最前", level);
        }
        if (data.Length * 8 > shown)
            b.Add("…", $"其余 {data.Length * 8 - shown} 位省略", "为避免刷屏只展示前 32 位", level);
    }

    private static void AddRegisters(Builder b, ReadOnlySpan<byte> data, int level)
    {
        int count = Math.Min(data.Length / 2, 16);
        for (int i = 0; i < count; i++)
        {
            ushort v = ReadBe16(data.Slice(i * 2, 2));
            b.Add($"寄存器 {i}", v.ToString(CultureInfo.InvariantCulture), $"0x{v:X4}", level);
        }
        if (data.Length / 2 > count)
            b.Add("…", $"其余 {data.Length / 2 - count} 个寄存器省略", "为避免刷屏只展示前 16 个", level);
    }

    private static ushort Crc16(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;
        foreach (var b in data)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++)
                crc = (crc & 1) != 0 ? (ushort)((crc >> 1) ^ 0xA001) : (ushort)(crc >> 1);
        }
        return crc;
    }

    // ---------------------------------------------------------------- 裸串口

    private static ParserResult ParseRawSerial(byte[] frame)
    {
        var b = new Builder();
        b.Add("字节数", frame.Length.ToString(CultureInfo.InvariantCulture), "本帧原始长度",
            raw: Hx(frame));

        string text;
        try { text = new UTF8Encoding(false, true).GetString(frame); }
        catch (DecoderFallbackException)
        {
            text = $"(非 UTF-8 文本) {Convert.ToHexString(frame)}";
        }
        b.Add("解码文本", text.Replace("\r", "<CR>", StringComparison.Ordinal)
                              .Replace("\n", "<LF>", StringComparison.Ordinal),
            "UTF-8 解码，控制字符用尖括号显示");
        b.Add("HEX", Convert.ToHexString(frame), "原始字节，便于和报文监视对照");

        string delimiter = frame.Length >= 2 && frame[^2] == 0x0D && frame[^1] == 0x0A ? "CRLF"
            : frame.Length >= 1 && frame[^1] == 0x0A ? "LF"
            : frame.Length >= 1 && frame[^1] == 0x0D ? "CR" : "无";
        b.Add("帧分隔符", delimiter, "裸串口按分隔符切帧；无分隔符时按 500ms 静默切帧",
            raw: delimiter switch
            {
                "CRLF" => "0D 0A",
                "LF" => "0A",
                "CR" => "0D",
                _ => ""
            });
        return ParserResult.Success($"裸串口帧 · {frame.Length} 字节", b.Fields);
    }

    // ---------------------------------------------------------------- 小工具与示例

    private static int ReadLe(ReadOnlySpan<byte> bytes)
    {
        int value = 0;
        for (int i = 0; i < bytes.Length; i++) value |= bytes[i] << (8 * i);
        return value;
    }

    private static ushort ReadBe16(ReadOnlySpan<byte> bytes) =>
        (ushort)((bytes[0] << 8) | bytes[1]);

    private static string Hex(byte[] bytes) => Convert.ToHexString(bytes);

    private static byte[] BuildFt12(byte control, int addressLength, int address, byte[] asdu)
    {
        var body = new List<byte> { control };
        for (int i = 0; i < addressLength; i++) body.Add((byte)(address >> (8 * i)));
        body.AddRange(asdu);
        byte cs = 0;
        foreach (var x in body) cs += x;
        return [0x68, (byte)body.Count, (byte)body.Count, 0x68, .. body, cs, 0x16];
    }

    private static string SampleIec101()
    {
        var par = new IecAppParameters(SizeOfCa: 1, SizeOfIoa: 3, SizeOfCot: 1);
        var asdu = new IecAsdu(IecTypeId.M_ME_NB_1, IecCot.PERIODIC, par, 1);
        asdu.Add(1, [0xF4, 0x01, 0x00]); // 500
        return Hex(BuildFt12(0x63, 1, 1, asdu.Encode(par)));
    }

    private static string SampleIec102()
    {
        var a = Iec102Spec.Asdu.Create(2, 1, 1);
        a.Objects.Add((1, Iec102Spec.Asdu.BuildCounter(12345, 1, false, false, false,
            new DateTime(2026, 1, 1, 8, 0, 0))));
        return Hex(BuildFt12(0x63, 1, 1, a.Encode()));
    }

    private static string SampleIec103()
    {
        var a = Iec103Spec.Asdu.Create(3, 1, 1, 0x20, 1, Iec103Spec.BuildMei(220.5));
        return Hex(BuildFt12(0x63, 1, 1, a.Encode()));
    }

    private static string SampleIec104()
    {
        var par = new IecAppParameters(SizeOfCa: 1, SizeOfIoa: 3, SizeOfCot: 1);
        var asdu = new IecAsdu(IecTypeId.M_ME_NC_1, IecCot.PERIODIC, par, 1);
        var data = new byte[5];
        BitConverter.GetBytes(23.5f).CopyTo(data, 0);
        asdu.Add(13, data);
        return Hex(Iec104Frame.Data(1, 0, asdu.Encode(par)).Encode());
    }

    private static string SampleDlt645() =>
        Hex(Dlt645Framing.Build("000000000001", 0x01, Dlt645Framing.IoAToDi(2010100)));

    private static string SampleDlt667()
    {
        var a = Dlt667Spec.Asdu.Create(3, 1, 1, 0x20, 1, Dlt667Spec.BuildMei(220.5));
        return Hex(BuildFt12(0x63, 1, 1, a.Encode()));
    }

    private static string SampleDlt719()
    {
        var a = Dlt719Spec.Asdu.Create(2, 1, 1);
        a.Objects.Add((1, Dlt719Spec.Asdu.BuildCounter(67890, 1, false, false, false,
            new DateTime(2026, 1, 1, 8, 0, 0))));
        return Hex(BuildFt12(0x63, 1, 1, a.Encode()));
    }

    private static string SampleDlt698() =>
        Hex(Dlt698Framing.BuildRequest("02", 0x01, Dlt698Service.GetRequest, 1, Dlt698Framing.BuildOad(0x2000)));

    private static string SampleModbusRtu()
    {
        byte[] body = [0x01, 0x03, 0x00, 0x00, 0x00, 0x02];
        ushort crc = Crc16(body);
        return Hex([.. body, (byte)(crc & 0xFF), (byte)(crc >> 8)]);
    }
}
