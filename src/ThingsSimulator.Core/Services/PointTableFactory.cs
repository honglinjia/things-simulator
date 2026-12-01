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

    /// <summary>
    /// IEC 60870-5-102 / DL/T 719 常用电能累计量点表：
    /// 正向/反向有功与无功的总、峰、平、谷及组合有功，全部为递增 BCR。
    /// </summary>
    public static List<PointItem> CreateEnergyTotals()
    {
        var defs = new (int IoA, string Name, string Value)[]
        {
            (1, "正向有功总 (kWh)", "125680"),
            (2, "正向有功峰 (kWh)", "36120"),
            (3, "正向有功平 (kWh)", "52340"),
            (4, "正向有功谷 (kWh)", "37220"),
            (5, "反向有功总 (kWh)", "1820"),
            (6, "正向无功总 (kvarh)", "28540"),
            (7, "反向无功总 (kvarh)", "960"),
            (8, "组合有功总 (kWh)", "127500")
        };
        return defs.Select(d => new PointItem
        {
            IoA = d.IoA,
            Name = d.Name,
            Kind = PointKind.IntegratedTotal,
            Group = 3,
            Value = d.Value,
            Good = true,
            Time = DateTime.Now,
            Source = "本地模拟",
            AutoChange = true,
            Mode = ChangeMode.Increment,
            PeriodMs = 5000,
            Amplitude = 1
        }).ToList();
    }

    /// <summary>
    /// IEC 60870-5-103 / DL/T 667 常用保护测控点表。
    /// FUN/INF 由各规约自己的 MakeIoa 计算，避免把 104 的 IOA 直接套到保护设备。
    /// </summary>
    public static List<PointItem> CreateProtection(Func<byte, byte, int> makeIoa)
    {
        var list = new List<PointItem>();

        void Add(byte fun, byte inf, string name, PointKind kind, string value, int group,
            bool autoChange = false, ChangeMode mode = ChangeMode.Toggle, int periodMs = 4000,
            double min = 0, double max = 100, double amplitude = 5)
        {
            list.Add(new PointItem
            {
                IoA = makeIoa(fun, inf),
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

        // 测控单元 FUN=0x20：断路器/隔离开关与保护动作信号
        Add(0x20, 0x01, "断路器 QF01 合位", PointKind.Boolean, "合", 1, autoChange: true, periodMs: 5000);
        Add(0x20, 0x02, "断路器 QF02 合位", PointKind.Boolean, "分", 1, autoChange: true, periodMs: 7000);
        Add(0x20, 0x03, "隔离开关 QS01 合位", PointKind.Boolean, "合", 1, autoChange: true, periodMs: 9000);
        Add(0x20, 0x04, "隔离开关 QS02 合位", PointKind.Boolean, "分", 1, autoChange: true, periodMs: 11000);
        Add(0x20, 0x05, "保护启动", PointKind.Boolean, "分", 1);
        Add(0x20, 0x06, "保护跳闸", PointKind.Boolean, "分", 1);
        Add(0x20, 0x07, "重合闸动作", PointKind.Boolean, "分", 1);
        Add(0x20, 0x08, "装置告警", PointKind.Boolean, "分", 1);

        // 测量值 FUN=0x20：电压/电流/功率，分别走 MEI(标度化) 与 MEII(浮点)
        Add(0x20, 0x21, "母线电压 Ua", PointKind.Float, "57.30", 2, true, ChangeMode.Sine, 4000, 50, 60, 2);
        Add(0x20, 0x22, "母线电压 Ub", PointKind.Float, "57.10", 2, true, ChangeMode.Sine, 4200, 50, 60, 2);
        Add(0x20, 0x23, "母线电压 Uc", PointKind.Float, "57.20", 2, true, ChangeMode.Sine, 4400, 50, 60, 2);
        Add(0x20, 0x24, "线路电流 Ia", PointKind.Scaled, "185", 2, true, ChangeMode.RandomWalk, 2500, 0, 600, 20);
        Add(0x20, 0x25, "线路电流 Ib", PointKind.Scaled, "182", 2, true, ChangeMode.RandomWalk, 2600, 0, 600, 20);
        Add(0x20, 0x26, "线路电流 Ic", PointKind.Scaled, "188", 2, true, ChangeMode.RandomWalk, 2700, 0, 600, 20);
        Add(0x20, 0x27, "有功功率 P", PointKind.Float, "120.50", 2, true, ChangeMode.Sine, 3500, -200, 200, 30);
        Add(0x20, 0x28, "无功功率 Q", PointKind.Float, "35.20", 2, true, ChangeMode.Sine, 4500, -100, 100, 15);

        // 常见保护功能：距离、过流、差动
        Add(0x01, 0x20, "距离 I 段动作", PointKind.Boolean, "分", 1);
        Add(0x01, 0x21, "距离 II 段动作", PointKind.Boolean, "分", 1);
        Add(0x02, 0x20, "过流 I 段动作", PointKind.Boolean, "分", 1);
        Add(0x04, 0x20, "差动保护动作", PointKind.Boolean, "分", 1);

        return list;
    }
}
