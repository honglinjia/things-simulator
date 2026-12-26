using ThingsSimulator.Protocols.IEC60870;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.FrameCodec;

public class Iec102SpecTests
{
    [Fact]
    public void Golden_MItTa2_DecodesBcrAndCp40()
    {
        var asdu = Iec102Spec.Asdu.Decode(GoldenSamples.Get("102-asdu-m-it-ta-2"));
        Assert.NotNull(asdu);
        Assert.Equal(2, asdu.Type);
        Assert.Equal(3, asdu.Cot);
        Assert.Equal(1, asdu.Ca);
        Assert.Single(asdu.Objects);
        Assert.Equal(1, asdu.Objects[0].Ioa);

        var counter = Iec102Spec.Asdu.ParseCounter(asdu.Objects[0].Data);
        Assert.NotNull(counter);
        Assert.Equal(1000, counter.Value.Value);
        Assert.Equal(0, counter.Value.Seq);
        Assert.False(counter.Value.Carry);
        Assert.False(counter.Value.Adjusted);
        Assert.False(counter.Value.Invalid);
        Assert.Equal(new DateTime(2024, 12, 27, 16, 45, 0), counter.Value.Time);
        Assert.Contains("累计量=1000", Iec102Spec.Describe(GoldenSamples.Get("102-asdu-m-it-ta-2")));
    }

    [Fact]
    public void BuildCounter_ParseCounter_AllQualityFlags()
    {
        var time = new DateTime(2025, 3, 8, 9, 30, 0);
        var data = Iec102Spec.Asdu.BuildCounter(123456789, 17, true, true, true, time);
        Assert.Equal(10, data.Length);
        var parsed = Iec102Spec.Asdu.ParseCounter(data);
        Assert.NotNull(parsed);
        Assert.Equal(123456789, parsed.Value.Value);
        Assert.Equal(17, parsed.Value.Seq);
        Assert.True(parsed.Value.Carry);
        Assert.True(parsed.Value.Adjusted);
        Assert.True(parsed.Value.Invalid);
        Assert.Equal(time, parsed.Value.Time);
    }

    [Fact]
    public void Cp40_RoundTrip()
    {
        var time = new DateTime(2026, 12, 26, 23, 59, 0);
        var bytes = Iec102Spec.EncodeCp40(time);
        Assert.Equal(5, bytes.Length);
        Assert.Equal(time, Iec102Spec.DecodeCp40(bytes));
    }

    [Fact]
    public void Asdu_EncodeDecode_CounterInterrogation()
    {
        var golden = GoldenSamples.Get("102-asdu-c-ci-na-2");
        var asdu = Iec102Spec.Asdu.Create(104, 6, 1);
        asdu.Objects.Add((0, [0x00]));
        Assert.Equal(golden, asdu.Encode());
        Assert.Equal(golden, Iec102Spec.Asdu.Decode(golden)!.Encode());
    }

    [Theory]
    [InlineData("")]
    [InlineData("02 01 03 01 00")]
    [InlineData("02 01 03 01 00 01 00 E8 03 00 00")]
    public void Asdu_Truncated_ReturnsNull(string hex)
    {
        Assert.Null(Iec102Spec.Asdu.Decode(Hex.Parse(hex)));
    }
}
