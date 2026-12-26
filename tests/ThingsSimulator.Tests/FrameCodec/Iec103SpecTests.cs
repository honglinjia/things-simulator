using ThingsSimulator.Protocols.IEC60870;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.FrameCodec;

public class Iec103SpecTests
{
    [Fact]
    public void Golden_MeiNa3_DecodesFunInfAndValue()
    {
        var asdu = Iec103Spec.Asdu.Decode(GoldenSamples.Get("103-asdu-m-mei-na-3"));
        Assert.NotNull(asdu);
        Assert.Equal(3, asdu.Type);
        Assert.Equal(1, asdu.Cot);
        Assert.Equal(1, asdu.Ca);
        Assert.Equal(0x20, asdu.Fun);
        Assert.Equal(0x01, asdu.Inf);
        Assert.Equal(0x2001, Iec103Spec.MakeIoa(asdu.Fun, asdu.Inf));
        var mei = Iec103Spec.ParseMei(asdu.Data);
        Assert.NotNull(mei);
        Assert.Equal(220.5, mei.Value.Value, 2);
        Assert.Contains("值=220.50", Iec103Spec.Describe(GoldenSamples.Get("103-asdu-m-mei-na-3")));
    }

    [Fact]
    public void Asdu_EncodeDecode_RoundTrip()
    {
        var asdu = Iec103Spec.Asdu.Create(7, 6, 1, 0xFF, 0x00);
        Assert.Equal(Hex.Parse("07 81 06 01 FF 00"), asdu.Encode());
        var decoded = Iec103Spec.Asdu.Decode(asdu.Encode());
        Assert.NotNull(decoded);
        Assert.Equal(7, decoded.Type);
        Assert.Equal(0xFF, decoded.Fun);
        Assert.Equal(0, decoded.Inf);
    }

    [Fact]
    public void InformationElements_RoundTrip()
    {
        var mei = Iec103Spec.BuildMei(-12.34, 0x80);
        Assert.Equal((-12.34, (byte)0x80), Iec103Spec.ParseMei(mei));

        var meIeee = Iec103Spec.BuildMeIeee(123.45f, 0x01);
        Assert.Equal((123.45f, (byte)0x01), Iec103Spec.ParseMeIeee(meIeee));

        var time = new DateTime(2024, 12, 27, 16, 2, 19, 260);
        var ttm = Iec103Spec.BuildTtm(true, time);
        Assert.Equal(8, ttm.Length);
        var parsedTtm = Iec103Spec.ParseTtm(ttm);
        Assert.NotNull(parsedTtm);
        Assert.True(parsedTtm.Value.On);
        Assert.Equal(time.Year, parsedTtm.Value.Time.Year);
        Assert.Equal(time.Second, parsedTtm.Value.Time.Second);

        var cmd = Iec103Spec.BuildCommand("合闸", "100");
        Assert.Equal(((byte)1, 100), Iec103Spec.ParseCommand(cmd));
        Assert.Equal(((byte)0, 0), Iec103Spec.ParseCommand(Iec103Spec.BuildCommand("分闸", "0")));
        Assert.Equal(((byte)2, 42), Iec103Spec.ParseCommand(Iec103Spec.BuildCommand("设点", "42")));
    }

    [Fact]
    public void ShortInformationElements_ReturnNull()
    {
        Assert.Null(Iec103Spec.ParseMei([0x01]));
        Assert.Null(Iec103Spec.ParseMeIeee([0x01, 0x02]));
        Assert.Null(Iec103Spec.ParseTtm([0x01]));
        Assert.Null(Iec103Spec.ParseCommand([0x01]));
        Assert.Null(Iec103Spec.Asdu.Decode([0x01, 0x02, 0x03]));
    }
}
