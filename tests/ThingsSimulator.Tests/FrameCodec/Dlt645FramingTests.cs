using ThingsSimulator.Protocols.Dlt;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.FrameCodec;

public class Dlt645FramingTests
{
    [Fact]
    public void Address_RoundTrip()
    {
        var bytes = Dlt645Framing.AddressToBytes("123456789012");
        Assert.Equal(Hex.Parse("12 90 78 56 34 12"), bytes);
        Assert.Equal("123456789012", Dlt645Framing.ParseAddress(bytes));
        Assert.Equal("000000000000", Dlt645Framing.ParseAddress(Dlt645Framing.AddressToBytes("")));
    }

    [Fact]
    public void DiIoA_RoundTrip()
    {
        var di = Dlt645Framing.IoAToDi(2010100);
        Assert.Equal(new byte[] { 0, 1, 1, 2 }, di);
        Assert.Equal(2010100, Dlt645Framing.DiToIoA(di[0], di[1], di[2], di[3]));
    }

    [Fact]
    public void Golden_ReadAndResponse_ParseAndBuild()
    {
        var req = GoldenSamples.Get("645-read-di0");
        Assert.True(Dlt645Framing.TryParse(req, out var parsedReq));
        Assert.Equal("123456789012", parsedReq.Address);
        Assert.Equal((byte)0x11, parsedReq.Control);
        Assert.Equal(0x11, parsedReq.Function);
        Assert.False(parsedReq.FromSlave);
        Assert.False(parsedReq.Abnormal);
        Assert.Equal(new byte[] { 0, 0, 0, 0 }, parsedReq.Data);
        Assert.Equal(req, Dlt645Framing.Build("123456789012", 0x11, [0, 0, 0, 0]));

        var resp = GoldenSamples.Get("645-resp-di0");
        Assert.True(Dlt645Framing.TryParse(resp, out var parsedResp));
        Assert.True(parsedResp.FromSlave);
        Assert.Equal(new byte[] { 0x00, 0x12, 0x34, 0x00 }, parsedResp.Data);
        Assert.Equal("1234.00", Dlt645Framing.DecodeValue(0, parsedResp.Data));
    }

    [Fact]
    public void Golden_AbnormalResponse_ParsesError()
    {
        Assert.True(Dlt645Framing.TryParse(GoldenSamples.Get("645-abnormal"), out var frame));
        Assert.True(frame.Abnormal);
        Assert.True(frame.FromSlave);
        Assert.Equal(new byte[] { 0x01 }, frame.Data);
        Assert.Equal("无此数据标识", Dlt645Framing.ErrorText(frame.Data[0]));
    }

    [Theory]
    [InlineData("645-read-di0")]
    [InlineData("645-resp-di0")]
    [InlineData("645-read-addr")]
    [InlineData("645-abnormal")]
    public void TryExtract_SingleFrame_ConsumesExactBytes(string sample)
    {
        var frame = GoldenSamples.Get(sample);
        Assert.True(Dlt645Framing.TryExtract(frame, out var parsed, out var consumed));
        Assert.Equal(frame.Length, consumed);
        Assert.Equal(frame[4..], parsed.Raw); // Raw 从第一个 68 起，不含 FE 前导
    }

    [Fact]
    public void TryExtract_StickyFrames_ExtractsBoth()
    {
        var a = GoldenSamples.Get("645-read-di0");
        var b = GoldenSamples.Get("645-resp-di0");
        var buffer = new byte[a.Length + b.Length];
        a.CopyTo(buffer, 0);
        b.CopyTo(buffer, a.Length);

        Assert.True(Dlt645Framing.TryExtract(buffer, out var first, out var consumed1));
        Assert.Equal(a.Length, consumed1);
        Assert.True(Dlt645Framing.TryExtract(buffer.AsSpan(consumed1), out var second, out var consumed2));
        Assert.Equal(b.Length, consumed2);
        Assert.Equal((byte)0x11, first.Control);
        Assert.Equal((byte)0x91, second.Control);
    }

    [Fact]
    public void TryExtract_Truncated_ReturnsFalseWithZeroConsumed()
    {
        var frame = GoldenSamples.Get("645-read-di0");
        for (int len = 12; len < frame.Length; len++)
        {
            Assert.False(Dlt645Framing.TryExtract(frame.AsSpan(0, len), out _, out var consumed));
            Assert.Equal(0, consumed);
        }
    }

    [Fact]
    public void TryExtract_GarbageBeforeStart_Skips()
    {
        var frame = GoldenSamples.Get("645-read-di0");
        byte[] buffer = [0x00, 0xAA, 0x55, .. frame];
        var offset = 0;
        while (offset < 3)
        {
            Assert.False(Dlt645Framing.TryExtract(buffer.AsSpan(offset), out _, out var consumed));
            Assert.Equal(1, consumed);
            offset += consumed;
        }
        Assert.True(Dlt645Framing.TryExtract(buffer.AsSpan(offset), out _, out _));
    }

    [Fact]
    public void TryParse_CorruptedChecksumOrEnd_Fails()
    {
        var frame = GoldenSamples.Get("645-read-di0");
        var badCs = frame.ToArray();
        badCs[^2] ^= 0x01;
        Assert.False(Dlt645Framing.TryParse(badCs, out _));

        var badEnd = frame.ToArray();
        badEnd[^1] = 0x00;
        Assert.False(Dlt645Framing.TryParse(badEnd, out _));
    }

    [Fact]
    public void Value_BcdEncodeDecode_RoundTrip()
    {
        var data = Dlt645Framing.EncodeValue(2010100, "220.5");
        Assert.Equal(new byte[] { 0x22, 0x05 }, data);
        Assert.Equal("220.5", Dlt645Framing.DecodeValue(2010100, data));
        Assert.Equal("BCD 非法", Dlt645Framing.DecodeValue(0, [0xAA]));
    }
}
