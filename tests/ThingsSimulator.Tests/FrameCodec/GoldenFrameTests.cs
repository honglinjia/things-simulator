using ThingsSimulator.Protocols.Dlt;
using ThingsSimulator.Protocols.IEC60870;
using ThingsSimulator.Protocols.Modbus;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.FrameCodec;

/// <summary>
/// Golden 样本总回归：新增 Golden/*.txt 样本会自动纳入 Theory 验证。
/// 样本来源：IEC 60870-5 / DL/T 标准报文与 Modbus Application Protocol 规范示例。
/// </summary>
public class GoldenFrameTests
{
    public static IEnumerable<object[]> Samples() => GoldenSamples.TheoryData();

    [Theory]
    [MemberData(nameof(Samples))]
    public void GoldenSample_DecodesByProtocol(string name, byte[] bytes)
    {
        Assert.NotEmpty(bytes);
        switch (name)
        {
            case var n when n.StartsWith("104-"):
                Assert.Equal(0x68, bytes[0]);
                Assert.Equal(bytes.Length - 2, bytes[1]);
                var f104 = Iec104Frame.Decode(bytes);
                Assert.NotNull(f104);
                if (f104.Kind == Iec104FrameKind.I)
                    Assert.NotNull(IecAsdu.Decode(f104.Asdu, new IecAppParameters()));
                break;

            case var n when n.StartsWith("101-var") || n.StartsWith("102-ft12") || n.StartsWith("103-ft12"):
                Assert.Equal(0x68, bytes[0]);
                Assert.Equal(bytes[1], bytes[2]);
                Assert.Equal(0x68, bytes[3]);
                Assert.Equal(0x16, bytes[^1]);
                Assert.Equal(bytes[1] + 6, bytes.Length);
                break;

            case var n when n.StartsWith("101-fixed") || n == "101-e5-ack":
                Assert.Equal(bytes[0] == 0xE5 ? 1 : 4 + 1, bytes.Length);
                break;

            case var n when n.StartsWith("102-asdu-"):
                Assert.NotNull(Iec102Spec.Asdu.Decode(bytes));
                break;

            case var n when n.StartsWith("103-asdu-"):
                Assert.NotNull(Iec103Spec.Asdu.Decode(bytes));
                break;

            case var n when n.StartsWith("645-"):
                Assert.True(Dlt645Framing.TryParse(bytes, out var f645));
                Assert.Equal(bytes, f645.Raw);
                break;

            case var n when n.StartsWith("698-"):
                var f698 = Dlt698Framing.TryExtract(bytes, out var used698);
                Assert.NotNull(f698);
                Assert.Equal(bytes.Length, used698);
                break;

            case var n when n.StartsWith("667-asdu-"):
                Assert.NotNull(Dlt667Spec.Asdu.Decode(bytes));
                break;

            case var n when n.StartsWith("719-asdu-"):
                Assert.NotNull(Dlt719Spec.Asdu.Decode(bytes));
                break;

            case var n when n.StartsWith("modbus-tcp-"):
                Assert.True(ModbusFraming.IsMbapComplete(bytes));
                Assert.Equal(bytes.Length, ModbusFraming.MbapLength(bytes));
                break;

            case var n when n.StartsWith("modbus-rtu-"):
                Assert.True(ModbusFraming.TryParseRtu(bytes, out _, out _));
                break;

            default:
                Assert.Fail($"未分类的 Golden 样本：{name}");
                break;
        }
    }

    [Fact]
    public void GoldenLibrary_CoversEveryProtocol()
    {
        var names = GoldenSamples.Names;
        foreach (var prefix in new[] { "104-", "101-", "102-", "103-", "645-", "667-", "698-", "719-", "modbus-tcp-", "modbus-rtu-" })
            Assert.Contains(names, n => n.StartsWith(prefix, StringComparison.Ordinal));
        Assert.True(names.Count >= 40);
    }
}
