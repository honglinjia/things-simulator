using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.UI.Controls;

/// <summary>
/// 协议图标：按「协议族 + 主/从」在 24×24 网格上绘制的线性图标。
/// <para>
/// 直接用 <see cref="DrawingContext"/> 画圆/线/圆角矩形，不依赖图标字体、几何字符串
/// 或运行时资源查找，因此 NativeAOT 裁剪下没有反射风险，也不增加任何依赖。
/// </para>
/// </summary>
public sealed class ProtocolGlyph : Control
{
    public static readonly StyledProperty<ProtocolVariant?> VariantProperty =
        AvaloniaProperty.Register<ProtocolGlyph, ProtocolVariant?>(nameof(Variant));

    /// <summary>线条颜色（十六进制字符串），通常与菜单项的强调色一致。</summary>
    public static readonly StyledProperty<string?> AccentProperty =
        AvaloniaProperty.Register<ProtocolGlyph, string?>(nameof(Accent), "#22D3EE");

    /// <summary>描边粗细，以 24 网格为单位。</summary>
    public static readonly StyledProperty<double> WeightProperty =
        AvaloniaProperty.Register<ProtocolGlyph, double>(nameof(Weight), 1.55);

    static ProtocolGlyph()
    {
        AffectsRender<ProtocolGlyph>(VariantProperty, AccentProperty, WeightProperty);
    }

    public ProtocolVariant? Variant
    {
        get => GetValue(VariantProperty);
        set => SetValue(VariantProperty, value);
    }

    public string? Accent
    {
        get => GetValue(AccentProperty);
        set => SetValue(AccentProperty, value);
    }

    public double Weight
    {
        get => GetValue(WeightProperty);
        set => SetValue(WeightProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        double side = Math.Min(Bounds.Width, Bounds.Height);
        if (side <= 2) return;

        var color = ParseColor(Accent);
        var stroke = new SolidColorBrush(color);
        var fill = new SolidColorBrush(color);
        var pen = new Pen(stroke, Weight, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

        double scale = side / 24.0;
        double dx = (Bounds.Width - side) / 2;
        double dy = (Bounds.Height - side) / 2;

        using var _ = context.PushTransform(
            Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(dx, dy));

        // 24×24 坐标系里的绘图工具
        void Line(double x1, double y1, double x2, double y2) =>
            context.DrawLine(pen, new Point(x1, y1), new Point(x2, y2));

        void Circle(double cx, double cy, double r) =>
            context.DrawEllipse(null, pen, new Point(cx, cy), r, r);

        void Dot(double cx, double cy, double r) =>
            context.DrawEllipse(fill, null, new Point(cx, cy), r, r);

        void Box(double x, double y, double w, double h, double r = 2) =>
            context.DrawRectangle(null, pen, new Rect(x, y, w, h), r, r);

        var kind = Variant?.Kind;
        bool isSlave = Variant?.Role == StationRole.Slave;

        switch (kind)
        {
            case ProtocolKind.Iec60870_104 when !isSlave:
                // 主站：控制器一对多（方形主节点 + 两条链路 + 两个终端）
                Box(2.0, 8.6, 6.6, 6.8, 1.8);
                Circle(18.6, 5.4, 2.3);
                Circle(18.6, 18.6, 2.3);
                Line(8.9, 11.2, 16.5, 6.6);
                Line(8.9, 12.8, 16.5, 17.4);
                break;

            case ProtocolKind.Iec60870_104:
                // 从站：单台设备（横向机箱 + 左侧单链路 + 运行指示灯）
                Line(1.2, 12.0, 5.2, 12.0);
                Box(5.2, 6.0, 13.6, 12.0, 2.2);
                Dot(8.6, 9.4, 1.2);
                Line(10.6, 14.6, 16.2, 14.6);
                break;

            case ProtocolKind.Iec60870_101 when !isSlave:
                // 主站：插头朝右插入插座（主叫端主动接入）
                Line(1.2, 12.0, 4.4, 12.0);
                Box(4.4, 8.2, 9.6, 7.6, 2.0);
                Line(14.0, 10.4, 16.6, 10.4);
                Line(14.0, 13.6, 16.6, 13.6);
                Line(17.6, 6.2, 21.6, 6.2);
                Line(21.6, 6.2, 21.6, 17.8);
                Line(21.6, 17.8, 17.6, 17.8);
                break;

            case ProtocolKind.Iec60870_101:
                // 从站：插座在左，插头自右侧接入（被叫端被动接入）
                Line(22.8, 12.0, 19.6, 12.0);
                Box(10.0, 8.2, 9.6, 7.6, 2.0);
                Line(10.0, 10.4, 7.4, 10.4);
                Line(10.0, 13.6, 7.4, 13.6);
                Line(6.4, 6.2, 2.4, 6.2);
                Line(2.4, 6.2, 2.4, 17.8);
                Line(2.4, 17.8, 6.4, 17.8);
                break;

            case ProtocolKind.ModbusTcp when !isSlave:
                // 主站：RJ45 水晶头（卡扣 + 触点）
                Box(3.2, 8.2, 17.6, 10.2, 2.2);
                Line(9.0, 8.2, 9.0, 4.8);
                Line(9.0, 4.8, 15.0, 4.8);
                Line(15.0, 4.8, 15.0, 8.2);
                Line(8.6, 11.2, 8.6, 15.2);
                Line(12.0, 11.2, 12.0, 15.2);
                Line(15.4, 11.2, 15.4, 15.2);
                break;

            case ProtocolKind.ModbusTcp:
                // 从站：立式机柜（3 层插槽 + 指示灯），轮廓为竖长形，与 104 从站的横向机箱拉开差异
                Box(7.2, 2.8, 9.6, 18.4, 2.2);
                Line(9.8, 7.0, 14.2, 7.0);
                Line(9.8, 11.2, 14.2, 11.2);
                Line(9.8, 15.4, 14.2, 15.4);
                Dot(12.0, 18.8, 1.0);
                break;

            case ProtocolKind.ModbusRtu when !isSlave:
                // 主站：芯片（RTU 裸帧由串口控制器收发）
                Box(5.8, 6.2, 12.4, 11.6, 2.2);
                Line(9.4, 3.2, 9.4, 6.2);
                Line(14.6, 3.2, 14.6, 6.2);
                Line(9.4, 17.8, 9.4, 20.8);
                Line(14.6, 17.8, 14.6, 20.8);
                Dot(12.0, 12.0, 1.4);
                break;

            case ProtocolKind.ModbusRtu:
                // 从站：两线差分总线（A/B 两端子）
                Box(2.6, 6.6, 5.2, 10.8, 1.4);
                Dot(5.2, 9.8, 1.0);
                Dot(5.2, 14.2, 1.0);
                Line(7.8, 9.8, 18.0, 9.8);
                Line(7.8, 14.2, 18.0, 14.2);
                Box(18.0, 8.4, 3.2, 2.8, 0.9);
                Box(18.0, 12.8, 3.2, 2.8, 0.9);
                break;

            case ProtocolKind.RawSerial when !isSlave:
                // 主站：终端提示符 >_
                Line(5.4, 7.0, 11.6, 12.0);
                Line(11.6, 12.0, 5.4, 17.0);
                Line(13.4, 17.0, 18.8, 17.0);
                break;

            case ProtocolKind.RawSerial:
                // 从站：方波（字符流回显）
                Line(2.4, 16.4, 7.0, 16.4);
                Line(7.0, 16.4, 7.0, 7.6);
                Line(7.0, 7.6, 12.0, 7.6);
                Line(12.0, 7.6, 12.0, 16.4);
                Line(12.0, 16.4, 17.0, 16.4);
                Line(17.0, 16.4, 17.0, 7.6);
                Line(17.0, 7.6, 21.6, 7.6);
                break;

            case ProtocolKind.Dlt645_2007 when !isSlave:
                // 主站：手持抄表机（天线 + 液晶窗 + 按键）
                Line(10.2, 2.4, 10.2, 5.4);
                Box(5.2, 5.4, 13.6, 16.0, 2.2);
                Line(7.6, 8.8, 16.4, 8.8);
                Line(7.6, 8.8, 7.6, 12.4);
                Line(16.4, 8.8, 16.4, 12.4);
                Line(7.6, 12.4, 16.4, 12.4);
                Dot(9.2, 16.6, 1.0);
                Dot(14.8, 16.6, 1.0);
                break;

            case ProtocolKind.Dlt645_2007:
                // 从站：电能表（方形表壳 + 液晶窗 + 字轮 + 脉冲灯）
                Box(3.4, 3.0, 17.2, 18.0, 2.4);
                Box(6.0, 5.8, 7.8, 5.0, 1.0);
                Line(6.0, 14.4, 11.6, 14.4);
                Line(6.0, 17.2, 11.6, 17.2);
                Dot(17.2, 8.4, 1.4);
                Dot(17.2, 15.8, 1.0);
                break;

            case ProtocolKind.Iec60870_102 when !isSlave:
                // 102 主站：集抄终端（天线 + 计算器 + 汇总条）
                Line(10.2, 2.4, 10.2, 5.4);
                Box(4.8, 5.4, 14.4, 16.6, 2.2);
                Line(7.4, 8.8, 16.6, 8.8);
                Line(7.4, 12.0, 14.6, 12.0);
                Line(7.4, 15.2, 14.6, 15.2);
                Line(7.4, 18.4, 12.0, 18.4);
                break;

            case ProtocolKind.Iec60870_102:
                // 102 从站：电能表（方表 + 字轮 + 脉冲灯）
                Box(3.6, 3.0, 16.8, 18.0, 2.4);
                Box(6.0, 5.8, 7.6, 5.0, 1.0);
                Line(6.0, 14.4, 12.0, 14.4);
                Line(6.0, 17.2, 12.0, 17.2);
                Dot(16.8, 8.4, 1.4);
                break;

            case ProtocolKind.Iec60870_103 when !isSlave:
                // 103 主站：保护管理机（显示器 + 查询箭头）
                Box(3.0, 4.4, 18.0, 12.0, 2.0);
                Line(6.0, 8.0, 12.0, 8.0);
                Line(12.0, 8.0, 10.4, 6.4);
                Line(12.0, 8.0, 10.4, 9.6);
                Line(6.0, 19.4, 18.0, 19.4);
                break;

            case ProtocolKind.Iec60870_103:
                // 103 从站：继电保护罩（梯形 + 触点）
                Line(12.0, 3.2, 19.0, 7.0);
                Line(19.0, 7.0, 19.0, 16.2);
                Line(19.0, 16.2, 12.0, 19.8);
                Line(12.0, 19.8, 5.0, 16.2);
                Line(5.0, 16.2, 5.0, 7.0);
                Line(5.0, 7.0, 12.0, 3.2);
                Dot(12.0, 11.4, 1.6);
                break;

            case ProtocolKind.Dlt719 when !isSlave:
                // 719 主站：三仓累计量汇总（独立竖表 + 汇总箭头）
                Box(2.8, 6.0, 5.2, 12.0, 1.4);
                Box(9.4, 6.0, 5.2, 12.0, 1.4);
                Box(16.0, 6.0, 5.2, 12.0, 1.4);
                Line(5.4, 9.4, 5.4, 14.6);
                Line(12.0, 9.4, 12.0, 14.6);
                Line(18.6, 9.4, 18.6, 14.6);
                break;

            case ProtocolKind.Dlt719:
                // 719 从站：单只脉冲电能表（圆表盘 + 累计脉冲）
                Circle(12.0, 11.2, 8.2);
                Line(12.0, 11.2, 15.8, 7.6);
                Line(7.8, 16.8, 16.2, 16.8);
                Dot(7.6, 7.6, 1.2);
                break;

            case ProtocolKind.Dlt667 when !isSlave:
                // 667 主站：定值管理终端（平板 + 定值条目）
                Box(3.0, 3.6, 18.0, 15.0, 2.2);
                Line(6.2, 7.4, 17.8, 7.4);
                Line(6.2, 11.4, 14.2, 11.4);
                Line(6.2, 15.4, 11.4, 15.4);
                Line(9.0, 21.2, 15.0, 21.2);
                break;

            case ProtocolKind.Dlt667:
                // 667 从站：保护装置（机箱 + 跳闸回路）
                Box(3.4, 5.2, 17.2, 13.6, 2.2);
                Line(7.0, 9.0, 12.0, 9.0);
                Line(12.0, 9.0, 12.0, 13.2);
                Line(12.0, 13.2, 17.0, 13.2);
                Dot(7.0, 16.0, 1.0);
                Dot(17.0, 8.4, 1.0);
                break;

            case ProtocolKind.Dlt698_45 when !isSlave:
                // 698 主站：对象目标（同心环 + 准星，主动选中 OAD）
                Circle(12.0, 12.0, 8.2);
                Circle(12.0, 12.0, 3.2);
                Dot(12.0, 12.0, 1.2);
                Line(12.0, 1.6, 12.0, 3.8);
                Line(12.0, 20.2, 12.0, 22.4);
                Line(1.6, 12.0, 3.8, 12.0);
                Line(20.2, 12.0, 22.4, 12.0);
                break;

            case ProtocolKind.Dlt698_45:
                // 698 从站：对象档案（方框 + 内部目标点 + 属性条目）
                Box(3.2, 3.2, 17.6, 17.6, 2.4);
                Circle(10.4, 11.4, 4.0);
                Dot(10.4, 11.4, 1.2);
                Line(16.4, 8.0, 18.2, 8.0);
                Line(16.4, 11.4, 18.2, 11.4);
                Line(16.4, 14.8, 18.2, 14.8);
                break;

            default:
                // 主页等无协议上下文时：房子
                Line(3.4, 11.6, 12.0, 4.4);
                Line(12.0, 4.4, 20.6, 11.6);
                Line(6.0, 10.4, 6.0, 19.6);
                Line(18.0, 10.4, 18.0, 19.6);
                Line(6.0, 19.6, 18.0, 19.6);
                context.DrawRectangle(null, pen, new Rect(10.2, 14.4, 3.6, 5.2), 1.2, 1.2);
                break;
        }
    }

    private static Color ParseColor(string? hex)
        => !string.IsNullOrWhiteSpace(hex) && Color.TryParse(hex, out var c) ? c : Color.Parse("#22D3EE");
}
