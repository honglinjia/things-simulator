using ThingsSimulator.Protocols.Dlt;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.FrameCodec;

public class Dlt719SpecTests
{
    [Fact]
    public void Golden_MItTa2_DecodesBcrAndCp40()
    {
        var bytes = GoldenSamples.Get("719-asdu-m-it-ta-2");
        var asdu = Dlt719Spec.Asdu.Decode(bytes);
        Assert.NotNull(asdu);
        Assert.Equal(2, asdu.Type);
        Assert.Equal(3, asdu.Cot);
        Assert.Equal(1, asdu.Ca);
        Assert.Single(asdu.Objects);
        Assert.Equal(1, asdu.Objects[0].Ioa);
        Assert.Equal(bytes, asdu.Encode());

        var counter = Dlt719Spec.Asdu.ParseCounter(asdu.Objects[0].Data);
        Assert.NotNull(counter);
        Assert.Equal(1000, counter.Value.Value);
        Assert.Equal(new DateTime(2024, 12, 27, 16, 45, 0), counter.Value.Time);
        Assert.Contains("累计量=1000", Dlt719Spec.Describe(bytes));
    }

    [Fact]
    public void BuildCounter_ParseCounter_AllFlags()
    {
        var time = new DateTime(2026, 6, 1, 8, 15, 0);
        var data = Dlt719Spec.Asdu.BuildCounter(500000, 9, true, false, true, time);
        var parsed = Dlt719Spec.Asdu.ParseCounter(data);
        Assert.NotNull(parsed);
        Assert.Equal(500000, parsed.Value.Value);
        Assert.Equal(9, parsed.Value.Seq);
        Assert.True(parsed.Value.Carry);
        Assert.False(parsed.Value.Adjusted);
        Assert.True(parsed.Value.Invalid);
        Assert.Equal(time, parsed.Value.Time);
    }

    [Fact]
    public void Cp40_RoundTrip()
    {
        var time = new DateTime(2025, 11, 30, 18, 20, 0);
        Assert.Equal(time, Dlt719Spec.DecodeCp40(Dlt719Spec.EncodeCp40(time)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("02 01 03 01 00")]
    [InlineData("02 01 03 01 00 01 00 E8 03 00 00")]
    public void Truncated_ReturnsNull(string hex)
    {
        Assert.Null(Dlt719Spec.Asdu.Decode(Hex.Parse(hex)));
    }
}
