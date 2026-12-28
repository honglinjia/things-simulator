using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Protocols.Modbus;

/// <summary>从站站号策略解析：单站号 / 多站号独立点表列表。</summary>
public static class ModbusUnits
{
    public const int MaxUnits = 8;

    /// <summary>主站号（从站配置的 SlaveId；0 按 1 处理）。</summary>
    public static int Primary(ModbusConfig cfg) => cfg.SlaveId is >= 1 and <= 247 ? cfg.SlaveId : 1;

    /// <summary>当前生效的站号列表：多站号模式解析 MultiUnitList（去重、1~247、最多 8 个，并自动补入主站号）。</summary>
    public static IReadOnlyList<int> Parse(ModbusConfig cfg)
    {
        int primary = Primary(cfg);
        var list = new List<int> { primary };
        if (!cfg.MultiUnitEnabled) return list;

        foreach (var part in (cfg.MultiUnitList ?? string.Empty)
                     .Split(new[] { ',', '，', ';', '；', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part.Trim(), out int id) || id is < 1 or > 247 || list.Contains(id)) continue;
            list.Add(id);
            if (list.Count >= MaxUnits) break;
        }
        return list;
    }

    /// <summary>把逗号分隔的站号文本规范化为去重后的列表文本（供界面回显）。</summary>
    public static string Normalize(string? text)
    {
        var list = new List<int>();
        foreach (var part in (text ?? string.Empty)
                     .Split(new[] { ',', '，', ';', '；', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part.Trim(), out int id) || id is < 1 or > 247 || list.Contains(id)) continue;
            list.Add(id);
            if (list.Count >= MaxUnits) break;
        }
        return string.Join(",", list);
    }
}
