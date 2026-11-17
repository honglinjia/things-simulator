using System.Globalization;
using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Core.Services;

/// <summary>
/// 默认点表工厂。点数、名称、类型、初值与自动模拟参数逐字段对齐
/// Iec104Simulator 的 PointTableFactory.CreateDefault()（共 31 点）：
/// 组 1 单点遥信 1-8、双点遥信 101-104；组 2 归一化遥测 1001-1004、
/// 标度化遥测 2001-2004、短浮点遥测 3001-3004；组 3 累计量 4001-4002；
/// 遥控/设点关联点 5000、5001、6000-6002。
/// 使用固定随机种子保证每次启动初值一致，便于主从联调。
/// </summary>
public static class PointTableFactory
{
    public const int Seed = 20261110;

    /// <summary>生成默认点表。字符串数值均使用不变文化格式。</summary>
    public static List<PointItem> CreateDefault()
    {
        var list = new List<PointItem>();
        var rnd = new Random(Seed);

        void Add(int ioa, string name, PointKind kind, int group, string value,
            bool autoChange = false, ChangeMode mode = ChangeMode.RandomWalk,
            int periodMs = 3000, double min = -50, double max = 50, double amplitude = 5)
        {
            list.Add(new PointItem
            {
                IoA = ioa,
                Name = name,
                Kind = kind,
                Group = group,
                Value = value,
                Good = true,
                Time = DateTime.Now,
                Source = "本地模拟",
                AutoChange = autoChange,
                Mode = mode,
                PeriodMs = periodMs,
                Min = min,
                Max = max,
                Amplitude = amplitude
            });
        }

        // 组 1：单点遥信 1-8  断路器 QF01..QF08
        for (int i = 1; i <= 8; i++)
            Add(i, $"断路器 QF{i:D2}", PointKind.Boolean, 1, i % 3 == 0 ? "合" : "分",
                autoChange: i <= 4, mode: ChangeMode.Toggle, periodMs: 3000 + i * 1000);

        // 组 1：双点遥信 101-104  隔离开关 QS01..QS04
        for (int i = 0; i < 4; i++)
            Add(101 + i, $"隔离开关 QS{i + 1:D2}", PointKind.Double, 1, i % 2 == 0 ? "合" : "分",
                autoChange: true, mode: ChangeMode.Toggle, periodMs: 6000 + i * 1500);

        // 组 2：归一化遥测 1001-1004  母线电压（初值 -0.8 ~ 0.8，正弦）
        for (int i = 0; i < 4; i++)
            Add(1001 + i, $"母线电压 U{i + 1} (归一化)", PointKind.Normalized, 2,
                (rnd.NextDouble() * 1.6 - 0.8).ToString("F4", CultureInfo.InvariantCulture),
                autoChange: true, mode: ChangeMode.Sine, periodMs: 4000,
                min: -1, max: 1, amplitude: 0.35);

        // 组 2：标度化遥测 2001-2004  线路电流（初值 -100 ~ 100，随机游走）
        for (int i = 0; i < 4; i++)
            Add(2001 + i, $"线路电流 I{i + 1} (标度化)", PointKind.Scaled, 2,
                rnd.Next(-100, 100).ToString(CultureInfo.InvariantCulture),
                autoChange: true, mode: ChangeMode.RandomWalk, periodMs: 2500,
                min: -500, max: 500, amplitude: 12);

        // 组 2：短浮点遥测 3001-3004  有功功率（初值 0 ~ 40，正弦）
        for (int i = 0; i < 4; i++)
            Add(3001 + i, $"有功功率 P{i + 1} (浮点)", PointKind.Float, 2,
                (rnd.NextDouble() * 40).ToString("F2", CultureInfo.InvariantCulture),
                autoChange: true, mode: ChangeMode.Sine, periodMs: 3500,
                min: 0, max: 100, amplitude: 15);

        // 组 3：累计量 4001-4002  电度表（递增）
        for (int i = 0; i < 2; i++)
            Add(4001 + i, $"电度表 Wh{i + 1}", PointKind.IntegratedTotal, 3,
                (10000 + i * 500).ToString(CultureInfo.InvariantCulture),
                autoChange: true, mode: ChangeMode.Increment, periodMs: 5000, amplitude: 1);

        // 遥控/设点关联点（不自动变化，由主站命令改变）
        Add(5000, "遥控单点 C_SC_NA_1", PointKind.Boolean, 1, "分");
        Add(5001, "遥控双点 C_DC_NA_1", PointKind.Double, 1, "分");
        Add(6000, "浮点设点 C_SE_NC_1", PointKind.Float, 2, "0");
        Add(6001, "标度化设点 C_SE_NB_1", PointKind.Scaled, 2, "0");
        Add(6002, "归一化设点 C_SE_NA_1", PointKind.Normalized, 2, "0");

        return list;
    }
}
