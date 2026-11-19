using System.Globalization;
using System.Text;
using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Core.Services;

/// <summary>带行号的点表 CSV 解析错误，方便直接定位到 Excel 中的那一行。</summary>
public sealed class PointCsvException : Exception
{
    public PointCsvException(int line, string message) : base($"第 {line} 行：{message}") => Line = line;

    public int Line { get; }
}

/// <summary>
/// 点表 CSV 读写。列头固定但顺序可乱，缺省列使用默认值；
/// 用 UTF-8 BOM 保存，Excel 双击打开不乱码。
/// </summary>
public static class PointCsv
{
    private static readonly string[] Columns =
    [
        "IOA", "名称", "类型", "当前值", "品质", "分组", "自动变化",
        "变化模式", "周期ms", "幅值", "最小", "最大", "时标", "来源"
    ];

    private static readonly (string Key, string Alias)[] Aliases =
    [
        ("IOA", "地址"), ("名称", "Name"), ("类型", "Kind"), ("当前值", "值"),
        ("当前值", "Value"), ("品质", "Good"), ("分组", "Group"),
        ("自动变化", "AutoChange"), ("变化模式", "Mode"),
        ("周期ms", "周期"), ("周期ms", "PeriodMs"), ("幅值", "Amplitude"),
        ("最小", "Min"), ("最大", "Max"), ("时标", "时间"), ("时标", "Time"),
        ("来源", "Source")
    ];

    /// <summary>Excel 可直接打开的列头。</summary>
    public static string Header => string.Join(',', Columns);

    public static string Export(IEnumerable<PointItem> points)
    {
        var sb = new StringBuilder();
        sb.AppendLine(Header);
        foreach (var p in points)
        {
            sb.Append(p.IoA).Append(',');
            Append(sb, p.Name);
            sb.Append(',').Append(p.Kind.Display()).Append(',');
            Append(sb, p.Value);
            sb.Append(',').Append(p.Good ? "是" : "否");
            sb.Append(',').Append(p.Group);
            sb.Append(',').Append(p.AutoChange ? "是" : "否");
            sb.Append(',').Append(p.Mode).Append(',');
            sb.Append(p.PeriodMs).Append(',')
              .Append(p.Amplitude.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(p.Min.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(p.Max.ToString(CultureInfo.InvariantCulture)).Append(',');
            Append(sb, p.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            sb.Append(',');
            Append(sb, p.Source);
            sb.AppendLine();
        }
        return sb.ToString();
    }

    private static void Append(StringBuilder sb, string? value)
    {
        var s = value ?? string.Empty;
        if (s.Contains(',') || s.Contains('"') || s.Contains('\n') || s.Contains('\r'))
        {
            sb.Append('"').Append(s.Replace("\"", "\"\"")).Append('"');
        }
        else sb.Append(s);
    }

    public static void Save(string path, IEnumerable<PointItem> points)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, Export(points), new UTF8Encoding(true));
    }

    public static IReadOnlyList<PointItem> Load(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException($"找不到点表文件：{path}", path);
        return Parse(File.ReadAllText(path, Encoding.UTF8));
    }

    public static IReadOnlyList<PointItem> Parse(string csv)
    {
        var lines = csv.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0) throw new PointCsvException(1, "文件为空，至少需要一行列头。");

        var header = ParseLine(lines[0], 1).Select(Normalize).ToArray();
        if (!header.Contains("IOA"))
            throw new PointCsvException(1, "缺少列头 IOA，请使用「导出 CSV」生成的表头格式。");

        var result = new List<PointItem>();
        for (int i = 1; i < lines.Length; i++)
        {
            int lineNo = i + 1;
            var fields = ParseLine(lines[i], lineNo);
            if (fields.All(string.IsNullOrWhiteSpace)) continue;

            string Get(string key, string fallback = "")
            {
                int idx = Array.IndexOf(header, key);
                return idx >= 0 && idx < fields.Count ? fields[idx].Trim() : fallback;
            }

            var ioa = ParseInt(Get("IOA"), "IOA", lineNo, 0);
            var name = Get("名称");
            if (string.IsNullOrWhiteSpace(name)) throw new PointCsvException(lineNo, "名称不能为空。");

            var point = new PointItem
            {
                IoA = ioa,
                Name = name,
                Kind = ParseKind(Get("类型", "单点遥信"), lineNo),
                Value = Get("当前值", "0"),
                Good = ParseBool(Get("品质", "是"), lineNo, "品质"),
                Group = ParseInt(Get("分组", "1"), "分组", lineNo, 1),
                AutoChange = ParseBool(Get("自动变化", "否"), lineNo, "自动变化"),
                Mode = ParseMode(Get("变化模式", "RandomWalk"), lineNo),
                PeriodMs = ParseInt(Get("周期ms", "3000"), "周期ms", lineNo, 3000),
                Amplitude = ParseDouble(Get("幅值", "5"), "幅值", lineNo, 5),
                Min = ParseDouble(Get("最小", "-50"), "最小", lineNo, -50),
                Max = ParseDouble(Get("最大", "50"), "最大", lineNo, 50),
                Source = Get("来源", "CSV 导入")
            };

            var time = Get("时标");
            point.Time = ParseTime(time, lineNo);
            if (result.Any(p => p.IoA == point.IoA))
                throw new PointCsvException(lineNo, $"IOA {point.IoA} 重复。");
            result.Add(point);
        }

        if (result.Count == 0) throw new PointCsvException(1, "没有解析出任何点位。");
        return result;
    }

    private static string Normalize(string raw)
    {
        var s = raw.Trim().Trim('\uFEFF');
        foreach (var (key, alias) in Aliases)
            if (string.Equals(s, key, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s, alias, StringComparison.OrdinalIgnoreCase)) return key;
        return s;
    }

    /// <summary>最小 CSV 行解析：支持引号包裹、"" 转义、字段内逗号。</summary>
    private static List<string> ParseLine(string line, int lineNo)
    {
        var fields = new List<string>();
        var current = new StringBuilder();
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else inQuotes = !inQuotes;
            }
            else if (c == ',' && !inQuotes)
            {
                fields.Add(current.ToString());
                current.Clear();
            }
            else current.Append(c);
        }
        if (inQuotes) throw new PointCsvException(lineNo, "引号未闭合。");
        fields.Add(current.ToString());
        return fields;
    }

    private static int ParseInt(string s, string field, int line, int fallback)
    {
        if (string.IsNullOrWhiteSpace(s)) return fallback;
        if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v))
            throw new PointCsvException(line, $"{field} 不是整数：{s}");
        return v;
    }

    private static double ParseDouble(string s, string field, int line, double fallback)
    {
        if (string.IsNullOrWhiteSpace(s)) return fallback;
        if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
            throw new PointCsvException(line, $"{field} 不是数字：{s}");
        return v;
    }

    private static bool ParseBool(string s, int line, string field)
    {
        if (string.IsNullOrWhiteSpace(s)) return false;
        return s.Trim().ToLowerInvariant() switch
        {
            "1" or "true" or "yes" or "y" or "是" or "有效" or "合" or "开" => true,
            "0" or "false" or "no" or "n" or "否" or "无效" or "分" or "关" => false,
            _ => throw new PointCsvException(line, $"{field} 无法识别：{s}（填 是/否 或 1/0）")
        };
    }

    private static PointKind ParseKind(string s, int line)
    {
        if (Enum.TryParse<PointKind>(s, true, out var kind)) return kind;
        foreach (var k in Enum.GetValues<PointKind>())
            if (string.Equals(k.Display(), s, StringComparison.OrdinalIgnoreCase)) return k;
        throw new PointCsvException(line, $"类型无法识别：{s}（如 单点遥信 / Boolean）");
    }

    private static ChangeMode ParseMode(string s, int line)
    {
        if (Enum.TryParse<ChangeMode>(s, true, out var mode)) return mode;
        throw new PointCsvException(line, $"变化模式无法识别：{s}（RandomWalk / Sine / Toggle / Increment）");
    }

    private static DateTime ParseTime(string s, int line)
    {
        if (string.IsNullOrWhiteSpace(s)) return DateTime.Now;
        string[] formats = ["yyyy-MM-dd HH:mm:ss", "yyyy/MM/dd HH:mm:ss", "HH:mm:ss"];
        if (DateTime.TryParseExact(s, formats, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var t)) return t;
        if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return t;
        throw new PointCsvException(line, $"时标无法识别：{s}");
    }
}
