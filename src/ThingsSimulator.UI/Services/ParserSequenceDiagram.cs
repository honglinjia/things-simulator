using System.Globalization;
using ThingsSimulator.Protocols.Dlt;
using ThingsSimulator.Protocols.IEC60870;

namespace ThingsSimulator.UI.Services;

/// <summary>时序图中的一个阶段：黄色阶段条 + 该阶段下的若干消息。</summary>
public sealed record SequencePhase(string Title, IReadOnlyList<SequenceStep> Steps);

/// <summary>
/// 时序图中的一条消息：谁发给谁、做什么、这一阶段的报文是什么。<br/>
/// FrameText 带「典型」或「本帧」前缀：典型帧由协议规格生成，本帧是刚解析的报文。
/// </summary>
public sealed record SequenceStep(
    string Time,
    string Label,
    string Detail,
    bool FromSlave,
    string FrameText = "",
    bool IsCurrent = false,
    bool IsActual = false)
{
    public string ArrowText => FromSlave ? "◀━━━━━━━━" : "━━━━━━━━▶";
    public string DirectionText => FromSlave ? "从站 → 主站" : "主站 → 从站";
}

/// <summary>
/// 报文解析器里的协议主从时序图数据。<br/>
/// 不创建通信会话，只根据「当前协议 + 已解析字段 + 原始字节」给出典型问答流程；
/// 每一阶段都带该阶段的报文，解析成功后把当前帧所在步骤替换为本帧报文并高亮。
/// </summary>
public sealed class ParserSequenceDiagram
{
    public string Title { get; init; } = "协议主从时序图";
    public string Subtitle { get; init; } = "";
    public string MasterLabel { get; init; } = "主站 (Client)";
    public string SlaveLabel { get; init; } = "从站 (Server)";
    public IReadOnlyList<SequenceStep> Steps { get; init; } = [];

    /// <summary>按阶段分组后的步骤，界面用黄色阶段条逐段展示。</summary>
    public IReadOnlyList<SequencePhase> Phases { get; init; } = [];

    public bool IsEmpty => Steps.Count == 0;

    /// <summary>未解析时显示提示；解析后显示当前帧对应的动作。</summary>
    public string CurrentHint =>
        Steps.FirstOrDefault(s => s.IsCurrent)?.Label ?? "点击「解析」可把本帧报文放进时序";

    /// <summary>由协议键、解析字段与原始字节生成时序；fields 为空时只显示典型流程。</summary>
    public static ParserSequenceDiagram Build(
        string protocolKey, IReadOnlyList<ParserField> fields, string rawHex = "")
    {
        int currentIndex = CurrentIndex(protocolKey, fields);
        var stageFrames = StageFrames(protocolKey, fields);

        var (title, subtitle, steps) = protocolKey switch
        {
            "iec101" => ("101 主从时序 · FT1.2 · 参考流程", "链路初始化 → 总召唤 → 时钟同步 → 正常轮询 → 突发上送",
                Iec101Steps(stageFrames)),
            "iec102" => ("102 主从时序 · FT1.2 · 参考流程", "链路初始化 → 读电能累计量 → 链路维持（无突发上送）",
                Iec102Steps(stageFrames)),
            "iec103" => ("103 主从时序 · FT1.2 · 参考流程", "链路初始化 → 总召唤 → 时钟同步/轮询 → ACD 突发",
                Iec103Steps(stageFrames)),
            "dlt667" => ("667 主从时序 · FT1.2 · 参考流程", "链路初始化 → 总召唤 → 正常轮询/ACD → 链路维持",
                Dlt667Steps(stageFrames)),
            "dlt719" => ("719 主从时序 · FT1.2 · 参考流程", "链路初始化 → 读取电能量累计量 → 链路维持",
                Dlt719Steps(stageFrames)),
            "iec104" => ("104 主从时序 · TCP", "先握手 STARTDT，再用 I/S 帧交换编号数据；U 帧负责启停与测试",
                Iec104Steps(stageFrames)),
            "dlt645" => ("645 主从时序 · 电表 · 参考流程", "唤醒前导符 → 读数据请求 → 连续抄读 → 异常与重试",
                Dlt645Steps(stageFrames)),
            "dlt698" => ("698 主从时序 · 面向对象数据交换", "TCP 连接 → 读对象 → 写对象 → 对时与事件上报",
                Dlt698Steps(stageFrames)),
            "modbustcp" => ("Modbus TCP 主从时序", "事务号 TID 配对请求与应答；每阶段报文为 MBAP + PDU",
                ModbusSteps(stageFrames)),
            "modbusrtu" => ("Modbus RTU 主从时序", "站号 + PDU + CRC16；一问一答，功能码高位表示异常",
                ModbusSteps(stageFrames)),
            "rawserial" => ("裸串口收发时序", "无强制规约：主从关系由设备约定，帧边界靠分隔符或静默",
                RawSerialSteps(stageFrames)),
            _ => ("协议主从时序图", "当前协议暂无预设时序", [])
        };

        bool hasRaw = !string.IsNullOrWhiteSpace(rawHex);
        var finalSteps = steps.Select((s, i) =>
        {
            bool isCurrent = hasRaw && i == currentIndex;
            string frame = isCurrent
                ? "本帧 · " + FormatHex(rawHex)
                : "典型 · " + FrameOf(stageFrames, i, s.FrameText);
            return s with { FrameText = frame, IsCurrent = isCurrent, IsActual = isCurrent };
        }).ToArray();

        return new ParserSequenceDiagram
        {
            Title = title,
            Subtitle = subtitle,
            MasterLabel = protocolKey switch
            {
                "iec103" => "主站 (控制系统)",
                "dlt645" => "主站 (采集终端/集中器)",
                "dlt698" => "主站 (采集系统)",
                "dlt667" => "主站 (控制系统)",
                _ => "主站 (控制站)"
            },
            SlaveLabel = protocolKey switch
            {
                "iec101" => "从站 (被控站)",
                "iec102" => "从站 (电能累计站)",
                "iec103" => "从站 (继电保护设备)",
                "dlt645" => "从站 (多功能电能表)",
                "dlt698" => "从站 (采集终端/电能表)",
                "dlt667" => "从站 (继电保护设备)",
                _ => "从站 (Server)"
            },
            Steps = finalSteps,
            Phases = BuildPhases(protocolKey, finalSteps)
        };
    }

    // ---------------------------------------------------------------- 典型报文

    private static Dictionary<int, string> StageFrames(
        string protocolKey, IReadOnlyList<ParserField> fields)
    {
        var frames = new Dictionary<int, string>();

        switch (protocolKey)
        {
            case "iec101":
                for (int i = 0; i < Iec101Frames.Length; i++) frames[i] = Iec101Frames[i];
                break;

            case "iec102":
                for (int i = 0; i < Iec102Frames.Length; i++) frames[i] = Iec102Frames[i];
                break;

            case "iec103":
                for (int i = 0; i < Iec103Frames.Length; i++) frames[i] = Iec103Frames[i];
                break;

            case "dlt667":
                for (int i = 0; i < Dlt667Frames.Length; i++) frames[i] = Dlt667Frames[i];
                break;

            case "dlt719":
                for (int i = 0; i < Dlt719Frames.Length; i++) frames[i] = Dlt719Frames[i];
                break;

            case "iec104":
            {
                frames[0] = "TCP SYN（端口 2404）";
                frames[1] = "TCP SYN-ACK";
                frames[2] = "TCP ACK";
                frames[3] = "68 04 07 00 00 00";
                frames[4] = "68 04 0B 00 00 00";
                frames[5] = "68 0E 00 00 00 00 64 01 06 00 01 00 00 00 00 00 14";
                frames[6] = "68 0E 00 00 00 00 64 01 07 00 01 00 00 00 00 00 14";
                frames[7] = "68 12 00 00 02 00 01 14 00 01 00 01 00 01 0C 00 00 00 80 3F";
                frames[8] = "68 0E 00 00 04 00 64 01 0A 00 01 00 00 00 00 00 14";
                frames[9] = "68 04 01 00 04 00";
                frames[10] = "68 12 00 00 06 00 00 01 03 00 01 00 64 00 00 00 00 00 48 41";
                frames[11] = "68 04 01 00 06 00";
                frames[12] = "68 04 43 00 00 00";
                frames[13] = "68 04 83 00 00 00";
                frames[14] = "68 04 13 00 00 00";
                frames[15] = "68 04 23 00 00 00";
                frames[16] = "TCP FIN";
                frames[17] = "TCP FIN-ACK";
                break;
            }

            case "dlt645":
                for (int i = 0; i < Dlt645Frames.Length; i++) frames[i] = Dlt645Frames[i];
                break;

            case "dlt698":
            {
                const byte ca = 0x01;
                var oadEnergy = Dlt698Framing.BuildOad(0x0000); // 组合有功电能 0000/02/00，属性 2 = 值
                var oadVolt = Dlt698Framing.BuildOad(0x2000);   // 电压 2000/02/00
                var oadTime = Dlt698Framing.BuildOad(Dlt698Framing.ClockOi); // 日期时间 4000/02/00
                frames[0] = "TCP SYN（端口 6980）";
                frames[1] = Hex(Dlt698Framing.BuildLinkRequest("02", ca, 0, 1, 180));
                frames[2] = Hex(Dlt698Framing.BuildRequest("02", ca, Dlt698Service.GetRequest, 1, oadEnergy));
                frames[3] = Hex(Dlt698Framing.BuildResponse("02", ca, Dlt698Service.GetRequest, 1, oadEnergy,
                    0, Dlt698Framing.EncodeValue(0x0000, "12345.67")));
                frames[4] = Hex(Dlt698Framing.BuildRequest("02", ca, Dlt698Service.SetRequest, 2, oadVolt,
                    Dlt698Framing.EncodeValue(0x2000, "220.0")));
                frames[5] = Hex(Dlt698Framing.BuildResponse("02", ca, Dlt698Service.SetRequest, 2, oadVolt));
                frames[6] = Hex(Dlt698Framing.BuildRequest("02", ca, Dlt698Service.SetRequest, 3, oadTime,
                    Dlt698Framing.EncodeValue(Dlt698Framing.ClockOi, "2026-01-01 08:00:00")));
                frames[7] = Hex(Dlt698Framing.BuildResponse("02", ca, Dlt698Service.SetRequest, 3, oadTime));
                frames[8] = Hex(Dlt698Framing.BuildResponse("02", ca, Dlt698Service.Report, 0,
                    Dlt698Framing.BuildOad(0x2000), 0, Dlt698Framing.EncodeValue(0x2000, "220.0")));
                break;
            }

            case "modbustcp":
            {
                byte[] readReq = [0x01, 0x03, 0x00, 0x00, 0x00, 0x02];
                byte[] readResp = [0x01, 0x03, 0x04, 0x00, 0x01, 0x00, 0x02];
                byte[] writeReq = [0x01, 0x06, 0x00, 0x00, 0x00, 0x01];
                byte[] exception = [0x01, 0x83, 0x02];
                frames[0] = ModbusTcp(readReq);
                frames[1] = ModbusTcp(readResp);
                frames[2] = ModbusTcp(writeReq);
                frames[3] = ModbusTcp(writeReq);
                frames[4] = ModbusTcp(exception);
                break;
            }

            case "modbusrtu":
            {
                byte[] readReq = [0x01, 0x03, 0x00, 0x00, 0x00, 0x02];
                byte[] readResp = [0x01, 0x03, 0x04, 0x00, 0x01, 0x00, 0x02];
                byte[] writeReq = [0x01, 0x06, 0x00, 0x00, 0x00, 0x01];
                byte[] exception = [0x01, 0x83, 0x02];
                frames[0] = Hex(WithCrc(readReq));
                frames[1] = Hex(WithCrc(readResp));
                frames[2] = Hex(WithCrc(writeReq));
                frames[3] = Hex(WithCrc(writeReq));
                frames[4] = Hex(WithCrc(exception));
                break;
            }

            case "rawserial":
                frames[0] = "54 45 4D 50 3D 32 33 2E 35 0D 0A";
                frames[1] = "4F 4B 0D 0A";
                break;
        }

        return frames;
    }

    // 101/102 按用户附件逐阶段生成，帧文本保留附件里的示意写法（xx / CS / 时标占位）。
    private static readonly string[] Iec101Frames =
    [
        "10 49 01 4A 16",
        "0B 01 0C 16",
        "10 40 01 41 16",
        "08 00 01 09 16",
        "68 09 09 68 53 01 64 01 06 01 00 14 9A 16",
        "68 09 09 68 08 01 64 01 07 01 00 14 8B 16",
        "10 7A 01 7B 16",
        "68 09 09 68 08 01 01 01 14 01 00 00 xx 16",
        "08 00 01 09 16",
        "68 09 09 68 08 01 64 01 0A 01 00 14 xx 16",
        "68 0F 0F 68 53 01 67 01 06 01 00 14 [时标7字节] CS 16",
        "68 09 09 68 08 01 67 01 07 01 00 14 xx 16",
        "10 5B 01 5C 16",
        "68 0B 0B 68 08 01 09 01 14 01 00 00 xx xx 16",
        "08 01 01 0A 16",
        "10 7A 01 7B 16",
        "68 09 09 68 08 01 01 01 03 01 00 00 xx 16"
    ];

    private static readonly string[] Iec102Frames =
    [
        "10 49 01 4A 16",
        "0B 01 0C 16",
        "10 40 01 41 16",
        "08 00 01 09 16",
        "68 09 09 68 53 01 68 01 06 01 00 0B CS 16",
        "68 09 09 68 08 01 68 01 07 01 00 0B CS 16",
        "10 7A/5B 01 CS 16",
        "68 L L 68 08 01 0B 01 05 01 00 0B [累计量+时标] CS 16",
        "08 00 01 09 16",
        "68 09 09 68 08 01 68 01 0A 01 00 0B CS 16",
        "10 5B 01 5C 16",
        "08 00 01 09 16"
    ];

    private static SequenceStep[] Iec101Steps(IReadOnlyDictionary<int, string> frames) =>
    [
        new("t0",  "请求链路状态（固定帧）",      "控制域 0x49：PRM=1，FC=9 请求链路状态", false, FrameOf(frames, 0)),
        new("t1",  "链路状态响应",                "控制域 0x0B：PRM=0，FC=11 链路状态", true,  FrameOf(frames, 1)),
        new("t2",  "复位远方链路（固定帧）",      "控制域 0x40：PRM=1，FC=0 复位", false, FrameOf(frames, 2)),
        new("t3",  "复位确认",                    "控制域 0x00：PRM=0，FC=0 确认", true,  FrameOf(frames, 3)),
        new("t4",  "总召唤命令 C_IC_NA_1",        "TypeID=100，COT=6 激活", false, FrameOf(frames, 4)),
        new("t5",  "总召唤确认",                  "TypeID=100，COT=7 激活确认", true,  FrameOf(frames, 5)),
        new("t6",  "召唤一级用户数据",            "FC=10；主站循环召唤，直到收到激活结束", false, FrameOf(frames, 6)),
        new("t7",  "数据帧（遥信/遥测）",         "TypeID=1 单点遥信，COT=20", true,  FrameOf(frames, 7)),
        new("t8",  "无数据响应（ACD=0）",         "从站无更多一级数据", true,  FrameOf(frames, 8)),
        new("t9",  "激活结束（在某一响应帧中）",  "TypeID=100，COT=10 激活结束", true,  FrameOf(frames, 9)),
        new("t10", "时钟同步命令",                "TypeID=103 C_CS_NA_1，主站下发时标", false, FrameOf(frames, 10)),
        new("t11", "时钟同步确认",                "TypeID=103，COT=7 激活确认", true,  FrameOf(frames, 11)),
        new("t12", "召唤二级数据",                "控制域 0x5B：FC=11 召唤二级数据", false, FrameOf(frames, 12)),
        new("t13", "二级数据响应（测量值）",      "TypeID=9 测量值，COT=20", true,  FrameOf(frames, 13)),
        new("t14", "响应帧 ACD=1",                "控制域 0x01：有突发一级数据待传", true,  FrameOf(frames, 14)),
        new("t15", "立即召唤一级数据",            "主站收到 ACD=1 后立即召唤", false, FrameOf(frames, 15)),
        new("t16", "突发数据帧",                  "TypeID=1，COT=3 自发上送", true,  FrameOf(frames, 16))
    ];

    private static SequenceStep[] Iec102Steps(IReadOnlyDictionary<int, string> frames) =>
    [
        new("t0",  "请求链路状态（固定帧）", "控制域 0x49：PRM=1，FC=9 请求链路状态", false, FrameOf(frames, 0)),
        new("t1",  "链路状态响应",           "控制域 0x0B：PRM=0，FC=11 链路状态", true,  FrameOf(frames, 1)),
        new("t2",  "复位远方链路（固定帧）", "控制域 0x40：PRM=1，FC=0 复位", false, FrameOf(frames, 2)),
        new("t3",  "复位确认",               "控制域 0x00：PRM=0，FC=0 确认", true,  FrameOf(frames, 3)),
        new("t4",  "读命令 C_CI_NA_2",       "TypeID=104，COT=6 激活", false, FrameOf(frames, 4)),
        new("t5",  "激活确认（镜像请求）",   "TypeID=104，COT=7 激活确认", true,  FrameOf(frames, 5)),
        new("t6",  "召唤一级/二级数据",      "FC=10 一级 或 FC=11 二级；循环直到 COT=10", false, FrameOf(frames, 6)),
        new("t7",  "电能累计量数据",         "TypeID=11 M_IT_TK_2，COT=5 请求被请求", true,  FrameOf(frames, 7)),
        new("t8",  "无数据响应（ACD=0）",    "从站无更多数据", true,  FrameOf(frames, 8)),
        new("t9",  "激活结束",               "TypeID=104，COT=10 激活结束", true,  FrameOf(frames, 9)),
        new("t10", "周期召唤二级数据",       "控制域 0x5B：FC=11 召唤二级数据", false, FrameOf(frames, 10)),
        new("t11", "响应（无数据/ACD=0）",   "102 无突发上送，也不发 TESTFR", true,  FrameOf(frames, 11))
    ];

    private static readonly string[] Iec103Frames =
    [
        "10 40 01 41 16",
        "08 00 01 09 16",
        "10 5B 01 5C 16",
        "08 00 01 09 16",
        "10 7A 01 7B 16",
        "68 L L 68 08 01 01 01 14 01 00 00 00 xx CS 16",
        "08 00 01 09 16",
        "68 L L 68 08 01 08 01 0A 01 00 00 00 CS 16",
        "68 0F 0F 68 53 01 06 01 06 01 00 FF [时标] CS 16",
        "08 00 01 09 16",
        "10 5B 01 5C 16",
        "68 L L 68 08 01 09 01 14 01 00 00 00 xx CS 16",
        "08 01 01 0A 16",
        "10 7A 01 7B 16",
        "68 L L 68 08 01 01 01 03 01 00 00 00 xx CS 16"
    ];

    private static SequenceStep[] Iec103Steps(IReadOnlyDictionary<int, string> frames) =>
    [
        new("t0",  "复位 FCB / 复位 CU（固定帧）", "控制域 0x40：PRM=1，FC=0 复位", false, FrameOf(frames, 0)),
        new("t1",  "确认",                        "控制域 0x00：PRM=0，FC=0 确认", true,  FrameOf(frames, 1)),
        new("t2",  "总召唤命令 C_IGI_NA_3",        "控制域 0x5B：PRM=1，FC=11 总召", false, FrameOf(frames, 2)),
        new("t3",  "总召唤确认 M_CON_NA_3",        "固定帧确认，ACD=0", true,  FrameOf(frames, 3)),
        new("t4",  "召唤一级数据 C_PL1_NA_3",      "控制域 0x7A：FC=10 召唤 1 级", false, FrameOf(frames, 4)),
        new("t5",  "数据响应（ASDU 1/9 等）",      "TypeID=1 遥信 或 9 遥测，COT=20", true,  FrameOf(frames, 5)),
        new("t6",  "无数据响应",                   "从站无更多一级数据", true,  FrameOf(frames, 6)),
        new("t7",  "总召唤终止 M_TGI_NA_3",        "TypeID=8 总召终止", true,  FrameOf(frames, 7)),
        new("t8",  "时钟同步命令 C_SYN_TA_3",      "TypeID=6，主站下发时标", false, FrameOf(frames, 8)),
        new("t9",  "时钟同步确认",                 "固定帧确认", true,  FrameOf(frames, 9)),
        new("t10", "召唤二级数据 C_PL2_NA_3",      "控制域 0x5B：FC=11 召唤 2 级", false, FrameOf(frames, 10)),
        new("t11", "二级数据响应（遥测值）",       "TypeID=9，COT=20", true,  FrameOf(frames, 11)),
        new("t12", "响应帧中置 ACD=1",             "控制域 0x01：ACD=1，有 1 级数据", true,  FrameOf(frames, 12)),
        new("t13", "立即召唤一级数据",             "主站收到 ACD=1 后立即召唤", false, FrameOf(frames, 13)),
        new("t14", "突发数据帧",                   "TypeID=1，COT=3 自发", true,  FrameOf(frames, 14))
    ];

    private static SequenceStep[] Ft12Steps(string payload, IReadOnlyDictionary<int, string> frames) =>
    [
        new("t0", "请求 / 命令", $"主站发固定帧请求 1/2 级数据，或下发{payload}命令", false,
            FrameOf(frames, 0, "10 0B A CS 16")),
        new("t1", $"{payload}应答", "从站回送可变帧 ASDU；控制域 C 的 DIR=1", true,
            FrameOf(frames, 1, "68 L L 68 88 A ASDU CS 16")),
        new("t2", "E5 确认", "主站收到用户数据后用单字符 E5 肯定确认", false,
            FrameOf(frames, 2, "E5"))
    ];

    private static SequenceStep[] Iec104Steps(IReadOnlyDictionary<int, string> frames) =>
    [
        new("t0", "TCP SYN（端口 2404）", "主站向从站发起 TCP 连接", false, FrameOf(frames, 0)),
        new("t1", "TCP SYN-ACK", "从站应答连接请求", true, FrameOf(frames, 1)),
        new("t2", "TCP ACK", "主站完成三次握手", false, FrameOf(frames, 2)),
        new("t3", "U帧：STARTDT act", "请求启动数据传输", false, FrameOf(frames, 3)),
        new("t4", "U帧：STARTDT con", "从站确认，应用层数据通信激活", true, FrameOf(frames, 4)),
        new("t5", "I帧 总召唤 C_IC_NA_1（TypeID=100, COT=6）", "主站激活总召唤", false, FrameOf(frames, 5)),
        new("t6", "I帧 激活确认（COT=7）", "从站确认总召唤已启动", true, FrameOf(frames, 6)),
        new("t7", "I帧 数据上送（COT=20，遥测/遥信）", "从站上送当前全量数据", true, FrameOf(frames, 7)),
        new("t8", "I帧 激活结束（COT=10）", "从站报告总召唤结束", true, FrameOf(frames, 8)),
        new("t9", "S帧 确认", "主站只确认接收序号，不带 ASDU", false, FrameOf(frames, 9)),
        new("t10", "I帧 突发数据（COT=3）", "从站主动上送变化数据", true, FrameOf(frames, 10)),
        new("t11", "S帧 确认", "主站确认突发数据的接收序号", false, FrameOf(frames, 11)),
        new("t12", "U帧 TESTFR act（空闲测试）", "主站检测链路是否存活", false, FrameOf(frames, 12)),
        new("t13", "U帧 TESTFR con", "从站返回测试确认", true, FrameOf(frames, 13)),
        new("t14", "U帧 STOPDT act", "主站请求停止数据传输", false, FrameOf(frames, 14)),
        new("t15", "U帧 STOPDT con", "从站确认停止", true, FrameOf(frames, 15)),
        new("t16", "TCP FIN", "主站发起 TCP 断开", false, FrameOf(frames, 16)),
        new("t17", "TCP FIN-ACK", "从站确认断开", true, FrameOf(frames, 17))
    ];

    private static readonly string[] Dlt645Frames =
    [
        "FE FE FE FE",
        "68 A0..A5 68 11 04 DI3 DI2 DI1 DI0 CS 16",
        "68 A0..A5 68 91 L DATA(+0x33) CS 16",
        "68 ... 68 11 04 DI... CS 16",
        "68 ... 68 91 L DATA CS 16",
        "68 A0..A5 68 D1 L ERR CS 16",
        "68 A0..A5 68 11 04 DI... CS 16"
    ];

    private static SequenceStep[] Dlt645Steps(IReadOnlyDictionary<int, string> frames) =>
    [
        new("t0", "发送唤醒前导符（可选）",      "FE FE FE FE：唤醒处于休眠状态的电能表", false, FrameOf(frames, 0)),
        new("t1", "读数据请求帧（控制码 0x11）", "DI3 DI2 DI1 DI0 = 数据标识，如读 A 相电流 02 02 01 00", false, FrameOf(frames, 1)),
        new("t2", "正常应答帧（控制码 0x91）",   "数据域每字节需减 0x33 还原", true,  FrameOf(frames, 2)),
        new("t3", "读下一项数据（如电压、功率）", "主站按需逐条抄读", false, FrameOf(frames, 3)),
        new("t4", "对应数据应答",                "从站回送该数据标识的值", true,  FrameOf(frames, 4)),
        new("t5", "异常应答帧（控制码 0xD1）",   "数据域包含错误码", true,  FrameOf(frames, 5)),
        new("t6", "重发请求帧",                  "主站未收到应答或校验错时重发", false, FrameOf(frames, 6))
    ];

    private static SequenceStep[] Dlt698Steps(IReadOnlyDictionary<int, string> frames) =>
    [
        new("t0", "建立 TCP 连接（端口 6980）", "客户机（主站）连接服务器（采集终端/电表）的 TCP 服务端口", false, FrameOf(frames, 0)),
        new("t1", "链路管理心跳（功能码 1，LINK-Request 01H）", "PIID-ACD + 请求类型 01（心跳）+ 心跳周期 00 B4（180s）+ 10 字节 date_time，链路管理请求 C=81H", false, FrameOf(frames, 1)),
        new("t2", "GET-Request 读对象（APDU 05 01）", "05=GET 服务标签，01=Normal 单对象子类型，PIID 服务序号，OAD=0000/02/00，末尾 00 表示无时间标签", false, FrameOf(frames, 2)),
        new("t3", "GET-Response 读对象应答（APDU 85 01）", "控制域 C=C3H（DIR=1 PRM=1），PIID-ACD 回显，01 表示 Get-Result 携带 Data，组合有功电能按大端编码，末尾 00 00", true, FrameOf(frames, 3)),
        new("t4", "SET-Request 设置对象（APDU 06 01）", "向电压对象 2000/02/00 写入 long-unsigned 值（220.0V 按换算 -1 编码为 12 08 98），末尾 00 无时间标签", false, FrameOf(frames, 4)),
        new("t5", "SET-Response 设置对象应答（APDU 86 01）", "回显 PIID-ACD 与 OAD，DAR=00 表示成功，随后 00 00 表示无跟随上报与时间标签", true, FrameOf(frames, 5)),
        new("t6", "系统对时（SET 日期时间对象 OI=4000）", "OAD=4000/02/00，Data 为 1C + 年(2 字节大端) + 月日时分秒（date_time_s 共 7 字节值）", false, FrameOf(frames, 6)),
        new("t7", "对时应答（SET-Response 86）", "回显 PIID 与 OAD 4000/02/00，DAR=00 对时成功", true, FrameOf(frames, 7)),
        new("t8", "事件上报 REPORT-Notification（服务标签 88H）", "服务器主动发起（DIR=1 PRM=0，C=83H），列表个数 01，携带 OAD 与 A-XDR 数据", true, FrameOf(frames, 8))
    ];

    private static readonly string[] Dlt667Frames =
    [
        "10 40 01 41 16",
        "10 20 01 21 16",
        "10 7A 01 7B 16",
        "68 L L 68 08 01 05 01 03 01 00 00 00 CS 16",
        "68 09 09 68 73 01 07 01 09 01 FF 00 00 CS 16",
        "10 20 01 21 16",
        "10 7A 01 7B 16",
        "68 L L 68 08 01 01 81 09 01 AC 01 02 5A A0 09 0F 00 CS 16",
        "08 00 01 09 16",
        "68 L L 68 08 01 08 01 0A 01 FF 00 00 CS 16",
        "10 5B 01 5C 16",
        "68 L L 68 08 01 09 01 14 01 00 00 00 CS 16",
        "10 20 01 21 16",
        "10 7A 01 7B 16",
        "68 L L 68 08 01 01 01 03 01 00 00 00 CS 16",
        "10 5B 01 5C 16",
        "08 00 01 09 16"
    ];

    private static SequenceStep[] Dlt667Steps(IReadOnlyDictionary<int, string> frames) =>
    [
        new("t0",  "复位通信单元 CU",       "控制域 0x40：PRM=1，FC=0 复位", false, FrameOf(frames, 0)),
        new("t1",  "确认（ACD=1）",          "控制域 0x20：PRM=0，ACD=1 有 1 级数据", true,  FrameOf(frames, 1)),
        new("t2",  "召唤一级数据",           "控制域 0x7A：FC=10 召唤 1 级", false, FrameOf(frames, 2)),
        new("t3",  "厂家设备标志 ASDU 5",    "TypeID=5，COT=3", true,  FrameOf(frames, 3)),
        new("t4",  "总召唤命令 C_IGI_NA_3",  "TypeID=7，COT=9", false, FrameOf(frames, 4)),
        new("t5",  "确认（ACD=1）",          "固定帧确认，仍有 1 级数据", true,  FrameOf(frames, 5)),
        new("t6",  "召唤一级数据",           "主站轮询一级数据，直到收到终止帧", false, FrameOf(frames, 6)),
        new("t7",  "数据响应（ASDU 1/9 等）", "TypeID=1，COT=9；有总召数据", true,  FrameOf(frames, 7)),
        new("t8",  "无数据响应（ACD=0）",    "从站无更多数据", true,  FrameOf(frames, 8)),
        new("t9",  "总召唤终止 ASDU 8",      "TypeID=8，COT=10", true,  FrameOf(frames, 9)),
        new("t10", "召唤二级数据",           "控制域 0x5B：FC=11 召唤 2 级", false, FrameOf(frames, 10)),
        new("t11", "二级数据响应（遥测 ASDU 9）", "TypeID=9，COT=20", true,  FrameOf(frames, 11)),
        new("t12", "响应帧中置 ACD=1",       "控制域 0x20：ACD=1，有 1 级数据待取", true,  FrameOf(frames, 12)),
        new("t13", "立即召唤一级数据",       "主站收到 ACD=1 后立即召唤", false, FrameOf(frames, 13)),
        new("t14", "突发数据帧（ASDU 1 保护动作）", "TypeID=1，COT=3 自发", true,  FrameOf(frames, 14)),
        new("t15", "周期召唤二级数据",       "控制域 0x5B：FC=11 召唤 2 级", false, FrameOf(frames, 15)),
        new("t16", "响应（ACD=0）",          "667 无 TESTFR，靠持续轮询维持", true,  FrameOf(frames, 16))
    ];

    private static readonly string[] Dlt719Frames =
    [
        "10 49 01 4A 16",
        "0B 01 0C 16",
        "10 40 01 41 16",
        "E5",
        "68 L L 68 53 01 78 01 06 01 00 0F CS 16",
        "68 L L 68 08 01 78 01 07 01 00 0F CS 16",
        "10 5B 01 5C 16",
        "68 L L 68 08 01 02 01 05 01 00 0F [累计量+时标] CS 16",
        "10 29 01 2A 16",
        "68 L L 68 08 01 78 01 0A 01 00 0F CS 16",
        "10 5B 01 5C 16",
        "10 29 01 2A 16"
    ];

    private static SequenceStep[] Dlt719Steps(IReadOnlyDictionary<int, string> frames) =>
    [
        new("t0",  "请求链路状态",                 "控制域 0x49：FC=9 请求链路状态", false, FrameOf(frames, 0)),
        new("t1",  "链路状态响应",                 "控制域 0x0B：FC=11 链路状态", true,  FrameOf(frames, 1)),
        new("t2",  "复位远方链路",                 "控制域 0x40：FC=0 复位", false, FrameOf(frames, 2)),
        new("t3",  "复位确认",                     "E5 单字符肯定确认", true,  FrameOf(frames, 3)),
        new("t4",  "读命令 C_CI_NA_2",             "TypeID=120，COT=6；记录地址=15（15 分钟间隔）", false, FrameOf(frames, 4)),
        new("t5",  "激活确认（COT=7）",            "TypeID=120，COT=7", true,  FrameOf(frames, 5)),
        new("t6",  "召唤二级数据（或一级，视 ACD）", "控制域 0x5B：FC=11 召唤 2 级", false, FrameOf(frames, 6)),
        new("t7",  "电能量累计量数据（COT=5）",    "TypeID=2，COT=5 请求被请求；带累计量 + 时标", true,  FrameOf(frames, 7)),
        new("t8",  "无数据响应",                   "ACD=0，从站无更多数据", true,  FrameOf(frames, 8)),
        new("t9",  "激活结束（COT=10）",           "TypeID=120，COT=10", true,  FrameOf(frames, 9)),
        new("t10", "周期召唤二级数据",             "控制域 0x5B：FC=11 召唤 2 级", false, FrameOf(frames, 10)),
        new("t11", "响应（ACD=0）",                "719 无 TESTFR，靠持续轮询维持", true,  FrameOf(frames, 11))
    ];

    private static SequenceStep[] ModbusSteps(IReadOnlyDictionary<int, string> frames) =>
    [
        new("t0", "读请求", "主站 PDU：功能码 + 起始地址 + 数量", false,
            FrameOf(frames, 0, "01 03 00 00 00 02")),
        new("t1", "读应答", "从站 PDU：功能码 + 字节数 + 寄存器/线圈数据", true,
            FrameOf(frames, 1, "01 03 04 …")),
        new("t2", "写请求", "FC05/06 写单点，FC0F/10 写多点", false,
            FrameOf(frames, 2, "01 06 00 00 00 01")),
        new("t3", "写应答", "从站原样回送功能码、地址与写入值", true,
            FrameOf(frames, 3, "01 06 00 00 00 01")),
        new("t4", "异常应答", "功能码最高位置 1，并给出异常码（如 83 02）", true,
            FrameOf(frames, 4, "01 83 02"))
    ];

    private static SequenceStep[] RawSerialSteps(IReadOnlyDictionary<int, string> frames) =>
    [
        new("t0", "发送原始帧", "主站按设备私有约定发出 ASCII/HEX 字节", false,
            FrameOf(frames, 0, "TEMP=23.5 0D 0A")),
        new("t1", "可选应答", "裸串口不规定应答；从站按约定返回，帧边界靠 CR/LF 或静默", true,
            FrameOf(frames, 1, "由设备定义"))
    ];

    // ---------------------------------------------------------------- 阶段分组

    private static IReadOnlyList<SequencePhase> BuildPhases(
        string protocolKey, IReadOnlyList<SequenceStep> steps)
    {
        List<(string Title, int Start, int Count)> ranges = protocolKey switch
        {
            "iec101" =>
            [
                ("阶段1：链路初始化", 0, 4),
                ("阶段2：总召唤", 4, 6),
                ("阶段3：时钟同步（总召后必需）", 10, 2),
                ("阶段4：正常轮询", 12, 2),
                ("若有突发（一级数据），从站响应中置 ACD=1", 14, 3)
            ],
            "iec102" =>
            [
                ("阶段1：链路初始化（102 必需，104 无此步）", 0, 4),
                ("阶段2：读取电能累计量（请求-响应循环）", 4, 6),
                ("阶段3：链路维持（102 无突发上送，无 TESTFR）", 10, 2)
            ],
            "iec103" =>
            [
                ("阶段1：链路初始化（103 必需，104 无此步）· 从站可能以 ASDU 5 上送厂家信息（ACD=1）", 0, 2),
                ("阶段2：总召唤（103 核心流程）", 2, 6),
                ("阶段3：时钟同步 + 正常轮询", 8, 4),
                ("阶段4：突发（ACD 机制，非主动上送）", 12, 3)
            ],
            "dlt667" =>
            [
                ("阶段1：链路初始化（667 必需，104 无此步）", 0, 4),
                ("阶段2：总召唤（667 核心流程）", 4, 6),
                ("阶段3：正常轮询 + ACD 机制（对应 104 的突发阶段）· 667 没有“主动突发”，只有 ACD 标志", 10, 5),
                ("阶段4：链路维持（667 无 TESTFR，靠持续轮询维持）", 15, 2)
            ],
            "dlt719" =>
            [
                ("阶段1：链路初始化（719 必需，104 无此步）", 0, 4),
                ("阶段2：读取电能量累计量（核心流程）", 4, 6),
                ("阶段3：链路维持（719 无 TESTFR）", 10, 2)
            ],
            "iec104" =>
            [
                ("阶段1：TCP 连接与 STARTDT 握手", 0, 5),
                ("阶段2：总召唤", 5, 5),
                ("阶段3：突发上送与链路测试", 10, 4),
                ("阶段4：停止与断开", 14, 4)
            ],
            "dlt645" =>
            [
                ("阶段1：唤醒与链路准备（645 特有，104 无）", 0, 1),
                ("阶段2：读数据请求（对应 104 的总召/读取）", 1, 2),
                ("阶段3：连续抄读（对应 104 的轮询/监视）· 从站没有 ACD 标志，不会“通知”主站有变化", 3, 2),
                ("阶段4：异常与重试（645 的可靠性机制）", 5, 2)
            ],
            "dlt698" =>
            [
                ("阶段1：TCP 连接与链路心跳", 0, 2),
                ("阶段2：GET 读对象（OAD 抄读）", 2, 2),
                ("阶段3：SET 设置对象", 4, 2),
                ("阶段4：对时与事件上报", 6, 3)
            ],
            "modbustcp" or "modbusrtu" =>
            [
                ("阶段1：读请求", 0, 1),
                ("阶段2：读应答", 1, 1),
                ("阶段3：写请求", 2, 1),
                ("阶段4：写应答", 3, 1),
                ("阶段5：异常应答", 4, 1)
            ],
            "rawserial" =>
            [
                ("阶段1：发送原始帧", 0, 1),
                ("阶段2：可选应答", 1, 1)
            ],
            _ => []
        };

        return ranges
            .Select(r => new SequencePhase(r.Title, steps.Skip(r.Start).Take(r.Count).ToList()))
            .ToList();
    }

    // ---------------------------------------------------------------- 帧工具

    private static string FrameOf(IReadOnlyDictionary<int, string> frames, int index) =>
        FrameOf(frames, index, string.Empty);

    private static string FrameOf(IReadOnlyDictionary<int, string> frames, int index, string fallback) =>
        frames.TryGetValue(index, out string? frame) && !string.IsNullOrWhiteSpace(frame) ? frame : fallback;

    private static string Ft12Fixed(byte control, int address)
    {
        byte a = (byte)Math.Clamp(address, 0, 255);
        byte cs = (byte)(control + a);
        return Hex([0x10, control, a, cs, 0x16]);
    }

    /// <summary>把示例帧的控制域改成从站用户数据（DIR=1, PRM=0, FC=8），并重算 CS。</summary>
    private static string Ft12SlaveResponse(string? sample)
    {
        const string fallback = "68 L L 68 88 A ASDU CS 16";
        if (string.IsNullOrWhiteSpace(sample)) return fallback;
        string clean = new string(sample.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
        if (clean.Length < 16 || clean.Length % 2 != 0) return fallback;

        byte[] bytes = Convert.FromHexString(clean);
        if (bytes.Length < 8) return fallback;
        bytes[4] = 0x88;
        byte cs = 0;
        for (int i = 4; i < bytes.Length - 2; i++) cs += bytes[i];
        bytes[^2] = cs;
        return Hex(bytes);
    }

    private static string ModbusTcp(byte[] pdu)
    {
        int length = pdu.Length; // 单元号 + PDU
        byte[] frame =
        [
            0x00, 0x01, 0x00, 0x00,
            (byte)(length >> 8), (byte)length,
            .. pdu
        ];
        return Hex(frame);
    }

    private static byte[] WithCrc(byte[] body)
    {
        ushort crc = 0xFFFF;
        foreach (byte b in body)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++)
                crc = (crc & 1) != 0 ? (ushort)((crc >> 1) ^ 0xA001) : (ushort)(crc >> 1);
        }
        return [.. body, (byte)(crc & 0xFF), (byte)(crc >> 8)];
    }

    private static string Hex(ReadOnlySpan<byte> bytes) =>
        string.Join(" ", bytes.ToArray().Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));

    private static string FormatHex(string raw)
    {
        string clean = new string(raw.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
        if (clean.Length == 0) return raw;
        if (clean.Length % 2 != 0) clean = clean[..^1];
        return string.Join(" ", Enumerable.Range(0, clean.Length / 2)
            .Select(i => clean.Substring(i * 2, 2)));
    }

    // ---------------------------------------------------------------- 当前帧定位

    /// <summary>把已解析的一帧映射到时序步骤，解析前返回 -1（不高亮）。</summary>
    private static int CurrentIndex(string protocolKey, IReadOnlyList<ParserField> fields)
    {
        if (fields.Count == 0) return -1;

        switch (protocolKey)
        {
            case "iec101":
                return Iec101CurrentIndex(fields);

            case "iec102":
                return Iec102CurrentIndex(fields);

            case "iec103":
                return Iec103CurrentIndex(fields);

            case "dlt667":
                return Dlt667CurrentIndex(fields);

            case "dlt719":
            {
                if (Field(fields, "单字符确认") is not null) return 3; // E5 复位确认
                if (!TryHexByte(Field(fields, "控制域 C")?.Value, out byte c)) return -1;

                int type = TypeIdOf(fields);
                int cot = CotOf(fields);
                bool fromSlave = (c & 0x80) != 0;

                if (!fromSlave)
                {
                    if (c is 0x53 or 0x63) return 4; // 用户数据帧 → 读命令
                    return c switch
                    {
                        0x49 => 0,
                        0x40 => 2,
                        0x5B => 6,
                        _ => -1
                    };
                }

                if (type == 120) return cot == 10 ? 9 : 5;
                if (type == 2) return 7;
                if ((c & 0x0F) == 11) return 1;
                if ((c & 0x0F) == 9) return 8;
                return -1;
            }

            case "iec104":
            {
                var u = Field(fields, "U 功能码");
                if (TryHexByte(u?.Value, out byte uc))
                {
                    return uc switch
                    {
                        Iec104Frame.StartDtAct => 3,
                        Iec104Frame.StartDtCon => 4,
                        Iec104Frame.TestFrAct => 12,
                        Iec104Frame.TestFrCon => 13,
                        Iec104Frame.StopDtAct => 14,
                        Iec104Frame.StopDtCon => 15,
                        _ => -1
                    };
                }
                string kind = Field(fields, "帧类型")?.Value ?? string.Empty;
                if (kind.Contains("S 帧", StringComparison.Ordinal)) return 9;
                if (kind.Contains("I 帧", StringComparison.Ordinal))
                {
                    if (Field(fields, "ASDU 类型") is null) return 5;
                    return CotOf(fields) switch
                    {
                        6 => 5,   // 总召唤激活
                        7 => 6,   // 激活确认
                        10 => 8,  // 激活结束
                        3 => 10,  // 突发数据
                        _ => 7    // 其他上送数据
                    };
                }
                return -1;
            }

            case "dlt645":
            {
                if (Field(fields, "前导字节 FE") is not null) return 0;
                if (!TryHexByte(Field(fields, "控制码 C")?.Value, out byte c)) return -1;
                if ((c & 0x40) != 0) return 5; // 异常应答 D6=1
                bool fromSlave = (c & 0x80) != 0;
                byte func = (byte)(c & 0x7F);
                if (!fromSlave) return func is 0x11 or 0x01 ? 1 : 3;
                return func is 0x91 or 0x81 ? 2 : 4;
            }

            case "dlt698":
            {
                if (!TryHexByte(Field(fields, "服务类型")?.Raw, out byte svc)) return -1;
                bool timeOi = (Field(fields, "对象 OI")?.Value ?? string.Empty)
                    .Contains("4000", StringComparison.OrdinalIgnoreCase);
                return svc switch
                {
                    0x01 or 0x81 => 1,              // 链路管理心跳/登录
                    0x05 => 2,                      // GET-Request
                    0x85 => 3,                      // GET-Response
                    0x06 => timeOi ? 6 : 4,         // SET-Request / 对时
                    0x86 => timeOi ? 7 : 5,         // SET-Response / 对时应答
                    0x88 => 8,                      // REPORT 上报
                    _ => -1
                };
            }

            case "modbustcp":
            case "modbusrtu":
            {
                if (!TryHexByte(Field(fields, "功能码")?.Value, out byte fc)) return -1;
                if ((fc & 0x80) != 0) return 4;
                bool request = (Field(fields, "方向推断")?.Value ?? string.Empty)
                    .Contains("请求", StringComparison.Ordinal);
                bool write = fc is 0x05 or 0x06 or 0x0F or 0x10;
                return request ? (write ? 2 : 0) : (write ? 3 : 1);
            }

            case "rawserial":
                return 0;

            default:
                return -1;
        }
    }

    private static ParserField? Field(IReadOnlyList<ParserField> fields, string name) =>
        fields.FirstOrDefault(f => f.Name == name);

    /// <summary>从「ACTIVATION (06)」这类文本里取出 COT，兼容十进制与括号内十六进制。</summary>
    private static byte CotOf(IReadOnlyList<ParserField> fields)
    {
        string value = Field(fields, "传送原因 COT")?.Value ?? string.Empty;
        int open = value.LastIndexOf('(');
        int close = value.LastIndexOf(')');
        if (open >= 0 && close > open)
        {
            string token = value[(open + 1)..close].Trim();
            if (byte.TryParse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte hex)) return hex;
            if (byte.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte dec)) return dec;
        }
        return byte.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte plain) ? plain : (byte)0;
    }

    /// <summary>101 附件流程定位：固定帧看 FC，可变帧看 TypeID + COT。</summary>
    private static int Iec101CurrentIndex(IReadOnlyList<ParserField> fields)
    {
        if (Field(fields, "单字符确认") is not null) return 3;
        if (!TryHexByte(Field(fields, "控制域 C")?.Value, out byte c)) return -1;

        int type = TypeIdOf(fields);
        int cot = CotOf(fields);
        bool fromSlave = (c & 0x80) != 0;

        if (!fromSlave)
        {
            if (c == 0x63) return type is 9 or 11 ? 13 : 7; // 用户数据帧（FC=3）
            return c switch
            {
                0x49 => 0,
                0x40 => 2,
                0x7A => 6,
                0x5B => 12,
                0x53 => type == 103 ? 10 : 4,
                _ => -1
            };
        }

        if (c == 0x01) return 14; // ACD=1
        if (type == 100) return cot == 10 ? 9 : 5;
        if (type == 103) return 11;
        if (type == 9) return 13;
        if (type == 1) return cot == 3 ? 16 : 7;
        if ((c & 0x0F) == 11) return 1; // 链路状态响应
        if ((c & 0x0F) == 0) return 3;  // 确认 / 无数据响应
        return -1;
    }

    /// <summary>102 附件流程定位：固定帧看 FC，可变帧看 TypeID + COT。</summary>
    private static int Iec102CurrentIndex(IReadOnlyList<ParserField> fields)
    {
        if (Field(fields, "单字符确认") is not null) return 3;
        if (!TryHexByte(Field(fields, "控制域 C")?.Value, out byte c)) return -1;

        int type = TypeIdOf(fields);
        int cot = CotOf(fields);
        bool fromSlave = (c & 0x80) != 0;

        if (!fromSlave)
        {
            if (c == 0x63) return 7; // 用户数据帧（FC=3）→ 累计量数据阶段
            return c switch
            {
                0x49 => 0,
                0x40 => 2,
                0x7A => 6,
                0x5B => 10,
                0x53 => type == 104 ? 4 : -1,
                _ => -1
            };
        }

        if (type == 104) return cot == 10 ? 9 : 5;
        if (type == 11 && cot == 5) return 7;
        if ((c & 0x0F) == 11) return 1;
        if ((c & 0x0F) == 0) return 3;
        return -1;
    }

    /// <summary>103 附件流程定位：固定帧看 FC，可变帧看 TypeID + COT。</summary>
    private static int Iec103CurrentIndex(IReadOnlyList<ParserField> fields)
    {
        if (Field(fields, "单字符确认") is not null) return 1;
        if (!TryHexByte(Field(fields, "控制域 C")?.Value, out byte c)) return -1;

        int type = TypeIdOf(fields);
        int cot = CotOf(fields);
        bool fromSlave = (c & 0x80) != 0;

        if (!fromSlave)
        {
            if (c == 0x63) return 5; // 用户数据帧（FC=3）→ 数据响应阶段
            return c switch
            {
                0x40 => 0,
                0x5B => 2,
                0x7A => 4,
                0x53 => 8,
                _ => -1
            };
        }

        if (c == 0x01) return 12;
        if (type == 8) return 7;
        if (type is 1 or 9) return cot == 3 ? 14 : 5;
        if ((c & 0x0F) == 0) return 1;
        return -1;
    }

    /// <summary>667 附件流程定位：固定帧看 FC/ACD，可变帧看 TypeID + COT。</summary>
    private static int Dlt667CurrentIndex(IReadOnlyList<ParserField> fields)
    {
        if (Field(fields, "单字符确认") is not null) return 1;
        if (!TryHexByte(Field(fields, "控制域 C")?.Value, out byte c)) return -1;

        int type = TypeIdOf(fields);
        int cot = CotOf(fields);
        bool fromSlave = (c & 0x80) != 0;

        if (!fromSlave)
        {
            if (c is 0x63 or 0x73) return 4; // 用户数据帧 → 总召唤命令
            return c switch
            {
                0x40 => 0,
                0x7A => 2,
                0x5B => 10,
                _ => -1
            };
        }

        if (c == 0x20) return 1; // 确认（ACD=1）
        if (type == 5) return 3;
        if (type == 8) return 9;
        if (type == 1) return cot == 3 ? 14 : 7;
        if (type == 9) return 11;
        if ((c & 0x0F) == 0) return 8;
        return -1;
    }

    private static int TypeIdOf(IReadOnlyList<ParserField> fields) =>
        HexInParentheses(Field(fields, "ASDU 类型")?.Value);

    private static int HexInParentheses(string? value)
    {
        if (string.IsNullOrEmpty(value)) return 0;
        int open = value.LastIndexOf('(');
        int close = value.LastIndexOf(')');
        if (open < 0 || close <= open) return 0;
        string token = value[(open + 1)..close].Trim();
        if (byte.TryParse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte hex)) return hex;
        return byte.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte dec) ? dec : 0;
    }

    private static bool TryHexByte(string? text, out byte value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string clean = text.Replace("0x", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
        if (clean.Length == 1) clean = "0" + clean;
        return byte.TryParse(clean, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
    }
}
