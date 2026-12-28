using System.Globalization;
using System.Text;
using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Protocols.Modbus;

/// <summary>
/// Modbus 点表 CSV 导入/导出（按站号点表、四区与数据区中文名互换）。
/// 固定列：地址,名称,数据区,当前值,自动变化,周期(ms)。
/// 导入时首行可为表头；支持引号包裹与双引号转义；地址按 oneBased 参数解析为 PDU 地址。
/// </summary>
public static class ModbusPointCsv
{
    public const string Header = "地址,名称,数据区,当前值,自动变化,周期(ms)";

    public static string Export(IEnumerable<PointItem> points)
    {
        var sb = new StringBuilder();
        sb.Append(Header).Append("\r\n");
        foreach (var p in points.OrderBy(x => x.IoA))
        {
            sb.Append(p.IoA.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append(Escape(p.Name)).Append(',');
            sb.Append(AreaName(ModbusSessionBase.AreaOf(p.Kind))).Append(',');
            sb.Append(Escape(p.Value)).Append(',');
            sb.Append(p.AutoChange ? "是" : "否").Append(',');
            sb.Append(Math.Max(1, p.PeriodMs).ToString(CultureInfo.InvariantCulture));
            sb.Append("\r\n");
        }
        return sb.ToString();
    }

    public static bool TryParse(string? text, bool oneBased, out List<PointItem> points, out string error)
    {
        points = new List<PointItem>();
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "CSV 内容为空";
            return false;
        }

        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        bool first = true;
        var seen = new HashSet<int>();
        for (int lineNo = 1; lineNo <= lines.Length; lineNo++)
        {
            var line = lines[lineNo - 1];
            if (string.IsNullOrWhiteSpace(line)) continue;

            var fields = SplitLine(line);
            // 首行非数字地址视为表头
            if (first && fields.Count > 0 && !int.TryParse(fields[0].Trim(), out _))
            {
                first = false;
                continue;
            }
            first = false;

            if (fields.Count < 4)
            {
                error = $"第 {lineNo} 行字段不足（至少需要 地址,名称,数据区,当前值）";
                return false;
            }

            if (!int.TryParse(fields[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int inputAddr))
            {
                error = $"第 {lineNo} 行地址不是整数：{fields[0]}";
                return false;
            }

            var area = ParseArea(fields[2].Trim());
            if (area is null)
            {
                error = $"第 {lineNo} 行数据区无法识别：{fields[2]}（可选：线圈 / 离散输入 / 保持寄存器 / 输入寄存器）";
                return false;
            }

            if (!ModbusCodec.TryResolveAddress(inputAddr, area.Value, oneBased, out int pdu, out var addrError))
            {
                error = $"第 {lineNo} 行地址无效：{addrError}";
                return false;
            }
            if (!seen.Add(pdu))
            {
                error = $"第 {lineNo} 行地址重复：{fields[0]}（PDU {pdu}）";
                return false;
            }

            string name = fields[1].Trim();
            if (name.Length == 0) name = $"{AreaName(area.Value)} {pdu}";
            string value = fields[3].Trim();
            if (area.Value is MbArea.Coil or MbArea.DiscreteInput && value.Length == 0) value = "分";
            if (area.Value is MbArea.HoldingRegister or MbArea.InputRegister && value.Length == 0) value = "0";

            bool autoChange = false;
            if (fields.Count > 4 && fields[4].Trim().Length > 0)
            {
                switch (fields[4].Trim().ToLowerInvariant())
                {
                    case "1": case "true": case "yes": case "y": case "是": case "合": autoChange = true; break;
                    case "0": case "false": case "no": case "n": case "否": case "分": autoChange = false; break;
                    default:
                        error = $"第 {lineNo} 行自动变化应为 是/否：{fields[4]}";
                        return false;
                }
            }

            int period = 2000;
            if (fields.Count > 5 && fields[5].Trim().Length > 0 &&
                (!int.TryParse(fields[5].Trim(), out period) || period < 50 || period > 3_600_000))
            {
                error = $"第 {lineNo} 行周期(ms)应为 50~3600000 的整数：{fields[5]}";
                return false;
            }

            points.Add(new PointItem
            {
                IoA = pdu,
                Name = name,
                Value = value,
                Kind = KindOf(area.Value),
                Good = true,
                Time = DateTime.Now,
                Source = "CSV 导入",
                AutoChange = autoChange,
                Mode = ChangeMode.Toggle,
                PeriodMs = period,
                Min = 0,
                Max = 500
            });
        }

        if (points.Count == 0)
        {
            error = "CSV 中没有有效点位行";
            return false;
        }
        return true;
    }

    public static string AreaName(MbArea area) => area switch
    {
        MbArea.Coil => "线圈",
        MbArea.DiscreteInput => "离散输入",
        MbArea.InputRegister => "输入寄存器",
        _ => "保持寄存器"
    };

    public static MbArea? ParseArea(string text)
    {
        var t = text.Trim().ToLowerInvariant();
        return t switch
        {
            "线圈" or "coil" or "coils" or "0x" or "boolean" => MbArea.Coil,
            "离散输入" or "discrete" or "discreteinput" or "discrete input" or "1x" or "double" => MbArea.DiscreteInput,
            "保持寄存器" or "holding" or "holdingregister" or "holding register" or "4x" or "scaled" => MbArea.HoldingRegister,
            "输入寄存器" or "input" or "inputregister" or "input register" or "3x" or "integratedtotal" => MbArea.InputRegister,
            _ => null
        };
    }

    private static PointKind KindOf(MbArea area) => area switch
    {
        MbArea.Coil => PointKind.Boolean,
        MbArea.DiscreteInput => PointKind.Double,
        MbArea.InputRegister => PointKind.IntegratedTotal,
        _ => PointKind.Scaled
    };

    private static string Escape(string? text)
    {
        var s = text ?? string.Empty;
        if (s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0) return s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }

    private static List<string> SplitLine(string line)
    {
        var fields = new List<string>();
        var sb = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else quoted = false;
                }
                else sb.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { fields.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(c);
        }
        fields.Add(sb.ToString());
        return fields;
    }
}
