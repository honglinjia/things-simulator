using System.Globalization;

namespace ThingsSimulator.UI.Services;

/// <summary>分层图中的一个字段块：短字段名 + 实际值 + 中文含义 + 原始字节 HEX。</summary>
public sealed record ParserChip(string Field, string Value, string Meaning, string Raw = "");

/// <summary>
/// 报文解析结果的可视化分层。<br/>
/// 上层 = 帧头字段块（68 / L / C / A …），中层 = ASDU / PDU 块，下层 = 字段·值·含义明细表。<br/>
/// 界面用箭头把三层串起来，初学者可以先看结构、再看明细。
/// </summary>
public sealed class ParserDiagram
{
    public string Title { get; init; } = "帧结构";
    public string HeaderTitle { get; init; } = "帧头";
    public IReadOnlyList<ParserChip> Header { get; init; } = [];
    public string AsduTitle { get; init; } = "ASDU";
    public string AsduSummary { get; init; } = "";
    public IReadOnlyList<ParserChip> Asdu { get; init; } = [];
    public string TrailerTitle { get; init; } = "校验 / 结束";
    public IReadOnlyList<ParserChip> Trailer { get; init; } = [];
    public bool HasTrailer => Trailer.Count > 0;
    public bool IsEmpty => Header.Count == 0 && Asdu.Count == 0 && Trailer.Count == 0;

    private const int MaxChips = 10;

    /// <summary>由解析器输出的字段列表反推出三层结构，避免每个协议各写一套界面。</summary>
    public static ParserDiagram Build(string protocolKey, IReadOnlyList<ParserField> fields)
    {
        if (fields.Count == 0) return new ParserDiagram();

        string boundary = protocolKey switch
        {
            "iec101" or "iec102" or "iec103" or "dlt667" or "dlt719" => "ASDU",
            "iec104" => "帧类型",
            "dlt645" => "数据域 DATA",
            "dlt698" => "OAD 对象标识",
            "modbustcp" => "单元标识",
            "modbusrtu" => "PDU",
            "rawserial" => "解码文本",
            _ => string.Empty
        };

        int split = -1;
        for (int i = 0; i < fields.Count; i++)
            if (fields[i].Name == boundary) { split = i; break; }

        var headSource = split >= 0 ? fields.Take(split).ToList() : fields.Where(f => f.Level == 0).ToList();
        var asduSource = split >= 0 ? fields.Skip(split).ToList() : fields.Where(f => f.Level > 0).ToList();

        var header = new List<ParserChip>();
        var trailer = new List<ParserChip>();
        foreach (var f in headSource)
        {
            var chip = HeadChip(f, protocolKey);
            if (chip is null) continue;
            chip = chip with { Raw = Shorten(f.Raw, 20) };
            if (f.Name.Contains("校验", StringComparison.Ordinal) || f.Name == "结束符") trailer.Add(chip);
            else header.Add(chip);
        }

        // 104 的 4 字节控制域拆成 CF1～CF4，与常见教材图示一致。
        var cf = headSource.FirstOrDefault(f => f.Name == "控制域");
        if (protocolKey == "iec104" && cf is not null && cf.Value.Length >= 8)
        {
            header.RemoveAll(c => c.Field == "CF");
            for (int i = 0; i < 4; i++)
                header.Add(new ParserChip($"CF{i + 1}", cf.Value.Substring(i * 2, 2), "控制域",
                    cf.Raw.Length >= (i + 1) * 2 ? cf.Raw.Substring(i * 2, 2) : ""));
        }

        var asdu = new List<ParserChip>();
        foreach (var f in asduSource)
        {
            if (f.Name.Contains("校验", StringComparison.Ordinal) || f.Name == "结束符" || f.Name == "CRC16")
            {
                var t = HeadChip(f, protocolKey);
                if (t is not null) trailer.Add(t with { Raw = Shorten(f.Raw, 20) });
                continue;
            }
            var chip = AsduChip(f, protocolKey);
            if (chip is not null) asdu.Add(chip with { Raw = Shorten(f.Raw, 20) });
            if (asdu.Count >= MaxChips) break;
        }
        if (asduSource.Count > MaxChips)
            asdu.Add(new ParserChip("…", $"其余 {asduSource.Count - MaxChips} 项", "见下表"));

        string summary = asduSource.FirstOrDefault()?.Value ?? string.Empty;
        if (summary.Length > 44) summary = summary[..44] + "…";

        return new ParserDiagram
        {
            Title = protocolKey switch
            {
                "iec104" => "104 APDU 分层结构",
                "dlt645" => "645 电表帧分层结构",
                "dlt698" => "698 对象帧分层结构",
                "modbustcp" => "Modbus TCP 帧分层结构",
                "modbusrtu" => "Modbus RTU 帧分层结构",
                "rawserial" => "裸串口帧分层结构",
                _ => "FT1.2 可变帧分层结构"
            },
            HeaderTitle = "上 · 帧头",
            Header = header,
            AsduTitle = protocolKey switch
            {
                "modbustcp" or "modbusrtu" => "PDU",
                "dlt645" => "DATA 数据域",
                "dlt698" => "OAD + DATA 对象域",
                "rawserial" => "TEXT 数据",
                _ => "ASDU 应用数据"
            },
            AsduSummary = summary,
            Asdu = asdu,
            TrailerTitle = "校验 / 结束",
            Trailer = trailer
        };
    }

    private static ParserChip? HeadChip(ParserField f, string protocolKey) => f.Name switch
    {
        "起始符" => new ParserChip("68", f.Value, "启动字符"),
        "长度域 L" or "长度域" or "数据长度 L" => new ParserChip("L", f.Value, "长度域"),
        "控制域" => new ParserChip(protocolKey == "iec104" ? "CF" : "C", f.Value, "控制域"),
        "控制域 C" or "控制码 C" => new ParserChip("C", f.Value, "控制域"),
        "链路功能码 FC" or "功能码" => new ParserChip("FC", f.Value, "功能码"),
        "链路地址 A" or "逻辑地址 A" or "通讯地址" or "站号" => new ParserChip("A", f.Value, "地址"),
        "前导字节 FE" => new ParserChip("FE", f.Value, "前导字节"),
        "事务标识 TID" => new ParserChip("TID", f.Value, "事务标识"),
        "协议标识 PID" => new ParserChip("PID", f.Value, "协议标识"),
        "长度域 LEN" => new ParserChip("LEN", f.Value, "长度"),
        "单元标识" => new ParserChip("UID", f.Value, "单元标识"),
        "字节数" => new ParserChip("N", f.Value, "字节数"),
        "帧分隔符" => new ParserChip("DLM", f.Value, "帧分隔符"),
        "服务器地址 SA" or "客户机地址 CA" or "地址描述符" => new ParserChip("A", Shorten(f.Value, 14), "地址域"),
        "帧头校验 HCS" => new ParserChip("HCS", f.Value, "帧头校验"),
        "帧校验 FCS" => new ParserChip("FCS", f.Value, "帧校验"),
        "校验和 CS" => new ParserChip("CS", f.Value, "校验和"),
        "CRC16" => new ParserChip("CRC", f.Value, "校验和"),
        "结束符" => new ParserChip("16", f.Value, "结束符"),
        "帧类型" => new ParserChip("TYPE", Shorten(f.Value, 8), "帧类型"),
        "发送序号 Ns" => new ParserChip("Ns", f.Value, "发送序号"),
        "接收序号 Nr" => new ParserChip("Nr", f.Value, "接收序号"),
        _ => null
    };

    private static ParserChip? AsduChip(ParserField f, string protocolKey)
    {
        string name = f.Name;
        if (name.StartsWith("IOA=", StringComparison.Ordinal))
            return new ParserChip("IOA", Shorten(name[4..], 8), Shorten(f.Value, 14));
        if (name.StartsWith("寄存器", StringComparison.Ordinal))
            return new ParserChip("REG", f.Value, "寄存器值");
        if (name.StartsWith("位 ", StringComparison.Ordinal))
            return new ParserChip("BIT", f.Value, "位状态");

        return name switch
        {
            "ASDU" => new ParserChip("HEX", Shorten(f.Value, 16), "应用数据原始字节"),
            "ASDU 摘要" => new ParserChip("摘要", Shorten(f.Value, 18), "协议栈解读"),
            "ASDU 类型" => new ParserChip("TI", Shorten(f.Value, 14), "类型标识"),
            "VSQ" or "对象数" => new ParserChip("VSQ", Shorten(f.Value, 12), "可变结构"),
            "传送原因 COT" => new ParserChip("COT", Shorten(f.Value, 12), "传送原因"),
            "公共地址 CA" => new ParserChip("CA", Shorten(f.Value, 12), "公共地址"),
            "功能类型 FUN" => new ParserChip("FUN", Shorten(f.Value, 12), "功能类型"),
            "信息序号 INF" => new ParserChip("INF", Shorten(f.Value, 12), "信息序号"),
            "信息对象地址 IOA" => new ParserChip("IOA", Shorten(f.Value, 12), "信息体地址"),
            "信息体数据" => new ParserChip("INFO", Shorten(f.Value, 16), "信息体"),
        "数据标识 DI" => new ParserChip("DI", Shorten(f.Value, 12), "数据标识"),
        "OAD 对象标识" => new ParserChip("OAD", Shorten(f.Value, 14), "OI/属性/索引"),
        "服务类型" => new ParserChip("SVC", Shorten(f.Value, 16), "应用服务"),
        "PIID" => new ParserChip("PIID", Shorten(f.Value, 8), "服务序号"),
        "DAR" => new ParserChip("DAR", Shorten(f.Value, 12), "访问结果"),
        "对象 OI" => new ParserChip("OI", Shorten(f.Value, 12), "对象标识"),
        "属性 PI" => new ParserChip("PI", Shorten(f.Value, 8), "属性标识"),
        "属性索引" => new ParserChip("IDX", Shorten(f.Value, 8), "属性索引"),
        "数据 DATA" => new ParserChip("DATA", Shorten(f.Value, 16), "对象数据"),
        "异常标志" => new ParserChip("ERR", Shorten(f.Value, 8), "异常应答"),
        "数据值" => new ParserChip("VAL", Shorten(f.Value, 14), "数据值"),
            "功能码" => new ParserChip("FC", Shorten(f.Value, 12), "功能码"),
            "起始地址" => new ParserChip("ADDR", Shorten(f.Value, 12), "起始地址"),
            "数量" => new ParserChip("QTY", Shorten(f.Value, 12), "数量"),
            "字节数" => new ParserChip("BC", Shorten(f.Value, 12), "字节数"),
            "解码文本" => new ParserChip("TEXT", Shorten(f.Value, 18), "文本"),
            "HEX" => new ParserChip("HEX", Shorten(f.Value, 16), "原始字节"),
            "…" => new ParserChip("…", f.Value, f.Meaning),
            _ => null
        };
    }

    private static string Shorten(string text, int max) =>
        string.IsNullOrEmpty(text) ? "-" : text.Length <= max ? text : text[..max] + "…";
}
