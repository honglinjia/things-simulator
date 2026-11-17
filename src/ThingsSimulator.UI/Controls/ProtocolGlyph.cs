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
        var tint = new SolidColorBrush(color, 0.16);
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

        void Slab(double x, double y, double w, double h, double r = 1.6) =>
            context.DrawRectangle(tint, pen, new Rect(x, y, w, h), r, r);

        var kind = Variant?.Kind;
        bool isSlave = Variant?.Role == StationRole.Slave;

        switch (kind)
        {
            case ProtocolKind.Iec60870_104 when !isSlave:
                // 主站：控制器一对多（方形主节点 + 两条链路 + 两个终端）
                Box(2.0, 9.2, 6.0, 6.0, 1.6);
                Circle(18.9, 5.6, 2.0);
                Circle(18.9, 18.4, 2.0);
                Line(8.4, 11.4, 16.9, 6.6);
                Line(8.4, 12.6, 16.9, 17.4);
                Dot(5.0, 12.2, 1.0);
                break;

            case ProtocolKind.Iec60870_104:
                // 从站：双机架（被控端设备）
                Slab(3.6, 4.0, 16.8, 6.2);
                Slab(3.6, 13.8, 16.8, 6.2);
                Dot(7.0, 7.1, 1.0);
                Dot(7.0, 16.9, 1.0);
                Line(14.6, 7.1, 16.9, 7.1);
                Line(14.6, 16.9, 16.9, 16.9);
                break;

            case ProtocolKind.Iec60870_101 when !isSlave:
                // 主站：串口插头插入插座（主叫端主动接入）
                Line(17.2, 6.0, 21.2, 6.0);
                Line(21.2, 6.0, 21.2, 18.0);
                Line(21.2, 18.0, 17.2, 18.0);
                Box(3.0, 8.0, 11.2, 8.0, 2.0);
                Line(14.2, 10.4, 17.0, 10.4);
                Line(14.2, 13.6, 17.0, 13.6);
                Line(0.9, 12.0, 3.0, 12.0);
                break;

            case ProtocolKind.Iec60870_101:
                // 从站：插座在左，插头自右侧接入（被叫端被动接入）
                Line(6.8, 6.0, 2.8, 6.0);
                Line(2.8, 6.0, 2.8, 18.0);
                Line(2.8, 18.0, 6.8, 18.0);
                Box(9.8, 8.0, 11.2, 8.0, 2.0);
                Line(9.8, 10.4, 7.0, 10.4);
                Line(9.8, 13.6, 7.0, 13.6);
                Line(21.0, 12.0, 23.1, 12.0);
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
                // 从站：机柜（两侧导轨 + 机箱 + 指示灯）
                Line(4.2, 5.6, 4.2, 18.4);
                Line(19.8, 5.6, 19.8, 18.4);
                Box(6.8, 3.6, 10.4, 16.8, 2.0);
                Line(8.9, 7.6, 15.1, 7.6);
                Line(8.9, 11.2, 15.1, 11.2);
                Line(8.9, 14.8, 15.1, 14.8);
                Dot(12.0, 17.6, 0.95);
                break;

            case ProtocolKind.ModbusRtu when !isSlave:
                // 主站：芯片（RTU 裸帧由串口控制器收发）
                Box(6.4, 6.4, 11.2, 11.2, 2.0);
                Line(9.2, 3.2, 9.2, 6.4);
                Line(12.0, 3.2, 12.0, 6.4);
                Line(14.8, 3.2, 14.8, 6.4);
                Line(9.2, 17.6, 9.2, 20.8);
                Line(12.0, 17.6, 12.0, 20.8);
                Line(14.8, 17.6, 14.8, 20.8);
                Dot(12.0, 12.0, 1.3);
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
                Line(6.5, 7.5, 12.2, 12.0);
                Line(12.2, 12.0, 6.5, 16.5);
                Line(13.8, 16.5, 18.6, 16.5);
                Dot(6.5, 7.5, 0.9);
                break;

            case ProtocolKind.RawSerial:
                // 从站：方波（字符流回显）
                Line(2.4, 15.6, 7.2, 15.6);
                Line(7.2, 15.6, 7.2, 8.4);
                Line(7.2, 8.4, 12.0, 8.4);
                Line(12.0, 8.4, 12.0, 15.6);
                Line(12.0, 15.6, 16.8, 15.6);
                Line(16.8, 15.6, 16.8, 8.4);
                Line(16.8, 8.4, 21.2, 8.4);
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
