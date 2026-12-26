using ThingsSimulator.Protocols.Dlt;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.FrameCodec;

public class Dlt667SpecTests
{
    [Fact]
    public void Golden_MeiNa3_DecodesAndDescribes()
    {
        var bytes = GoldenSamples.Get("667-asdu-m-mei-na-3");
        var asdu = Dlt667Spec.Asdu.Decode(bytes);
        Assert.NotNull(asdu);
        Assert.Equal(3, asdu.Type);
        Assert.Equal(0x20, asdu.Fun);
        Assert.Equal(0x01, asdu.Inf);
        Assert.Equal("测量值 I", Dlt667Spec.TypeName(asdu.Type));
        var mei = Dlt667Spec.ParseMei(asdu.Data);
        Assert.NotNull(mei);
        Assert.Equal(220.5, mei.Value.Value, 2);
        Assert.Contains("值=220.50", Dlt667Spec.Describe(bytes));
    }

    [Fact]
    public void Golden_Ttm_TimestampDecodes()
    {
        var asdu = Dlt667Spec.Asdu.Decode(GoldenSamples.Get("667-asdu-m-tm-ta-3"));
        Assert.NotNull(asdu);
        var ttm = Dlt667Spec.ParseTtm(asdu.Data);
        Assert.NotNull(ttm);
        Assert.True(ttm.Value.On);
        Assert.Equal(2024, ttm.Value.Time.Year);
        Assert.Equal(12, ttm.Value.Time.Month);
    }

    [Fact]
    public void Asdu_EncodeDecode_RoundTrip()
    {
        var asdu = Dlt667Spec.Asdu.Create(3, 1, 1, 0x20, 0x02, Dlt667Spec.BuildMei(199.99));
        var bytes = asdu.Encode();
        Assert.Equal(0x81, bytes[1]);
        var decoded = Dlt667Spec.Asdu.Decode(bytes);
        Assert.NotNull(decoded);
        Assert.Equal(asdu.Data, decoded.Data);
        Assert.Equal(0x2002, Dlt667Spec.MakeIoa(decoded.Fun, decoded.Inf));
        Assert.Equal(0x20, Dlt667Spec.FunOf(0x2002));
        Assert.Equal(0x02, Dlt667Spec.InfOf(0x2002));
    }

    [Fact]
    public void Elements_RoundTrip()
    {
        Assert.Equal((-1.25, (byte)0x80), Dlt667Spec.ParseMei(Dlt667Spec.BuildMei(-1.25, 0x80)));
        Assert.Equal((45.5f, (byte)0x01), Dlt667Spec.ParseMeIeee(Dlt667Spec.BuildMeIeee(45.5f, 0x01)));
        Assert.Equal(((byte)1, 300), Dlt667Spec.ParseCommand(Dlt667Spec.BuildCommand("合闸", "300")));
        Assert.Equal(((byte)0, 0), Dlt667Spec.ParseCommand(Dlt667Spec.BuildCommand("分闸", "0")));
    }

    [Fact]
    public void Truncated_Inputs_Handled()
    {
        Assert.Null(Dlt667Spec.Asdu.Decode([1, 2, 3]));
        Assert.Null(Dlt667Spec.ParseMei([0x01]));
        Assert.Null(Dlt667Spec.ParseMeIeee([0x01, 0x02]));
        Assert.Null(Dlt667Spec.ParseTtm([0x01]));
        Assert.Null(Dlt667Spec.ParseCommand([0x01]));
        Assert.Contains("无法解析", Dlt667Spec.Describe([0x01, 0x02]));
    }
}
