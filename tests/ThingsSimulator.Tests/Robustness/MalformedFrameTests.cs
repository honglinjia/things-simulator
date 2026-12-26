using ThingsSimulator.Protocols.Dlt;
using ThingsSimulator.Protocols.IEC60870;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.Robustness;

public class MalformedFrameTests
{
    [Fact]
    public async Task Iec104_InvalidControlDomain_DiscardedAndResync()
    {
        await using var h = new Iec104TestHarness();
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        await stream.WriteAsync(Hex.Parse("68 04 03 01 00 00")); // 非法控制域
        await stream.WriteAsync(GoldenSamples.Get("104-start-dt-act"));
        await stream.FlushAsync();

        await WaitHelper.AssertUntilAsync(() => h.AcceptedLinks.Count == 1, "应接受连接");
        var link = h.AcceptedLinks.Single();
        await WaitHelper.AssertUntilAsync(() => link.IsActive, "非法帧后应恢复 STARTDT 握手");
        Assert.Contains(h.ServerNotices, n => n.Contains("非法 APCI"));
    }

    [Theory]
    [InlineData("68 02 00 00")]
    [InlineData("68 FF 00 00")]
    public async Task Iec104_InvalidLengthField_ResyncsToNextFrame(string badHex)
    {
        await using var h = new Iec104TestHarness();
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        await stream.WriteAsync(Hex.Parse(badHex));
        await stream.WriteAsync(GoldenSamples.Get("104-start-dt-act"));
        await stream.FlushAsync();

        await WaitHelper.AssertUntilAsync(() => h.AcceptedLinks.Count == 1, "应接受连接");
        await WaitHelper.AssertUntilAsync(() => h.AcceptedLinks.Single().IsActive, "非法长度后应恢复同步");
    }

    [Fact]
    public async Task Iec104_GarbagePrefixAndInterleavedBytes_Resyncs()
    {
        await using var h = new Iec104TestHarness();
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        byte[] junk = [0x00, 0x11, 0x22, 0x33];
        await stream.WriteAsync(junk);
        await stream.WriteAsync(GoldenSamples.Get("104-start-dt-act"));
        await stream.FlushAsync();

        await WaitHelper.AssertUntilAsync(() => h.AcceptedLinks.Count == 1, "应接受连接");
        await WaitHelper.AssertUntilAsync(() => h.AcceptedLinks.Single().IsActive, "垃圾字节后应恢复同步");
    }

    [Fact]
    public async Task Ft12_BadSecondLengthByteOrEndByte_Discarded()
    {
        var badLen = Hex.Parse("68 0A 0B 68 03 01 01 01 03 01 01 00 00 01 0C 16");
        var badEnd = Hex.Parse("68 0A 0A 68 03 01 01 01 03 01 01 00 00 01 0C 00");
        var good = GoldenSamples.Get("101-var-resp");
        byte[] all = [.. badLen, .. badEnd, .. good];
        using var stream = new MemoryStream(all);
        using var link = new IecFt12Link(stream, 1, 1, true, false);
        var count = 0;
        link.RawReceived += _ => count++;
        link.Start();

        await WaitHelper.AssertUntilAsync(() => count == 1, "仅合法帧应通过");
        Assert.Equal(Hex.Parse("01 01 03 01 01 00 00 01"),
            GoldenSamples.Get("101-var-resp").AsSpan(6, 8).ToArray());
    }

    [Fact]
    public void Dlt698_AbnormalResponse_ParsesDar()
    {
        var frame = Dlt698Framing.BuildResponse("02", 0x01, Dlt698Service.GetRequest, 0x07,
            Dlt698Framing.BuildOad(0x2000), dar: 4);
        Assert.NotNull(Dlt698Framing.TryExtract(frame, out var used));
        Assert.Equal(frame.Length, used);
        var parsed = Dlt698Framing.TryExtract(frame, out _)!;
        Assert.True(parsed.FromSlave);
        Assert.True(parsed.IsResponse);
        Assert.Equal((byte)0xC3, parsed.Control);
        Assert.False(parsed.Success);
        Assert.Equal((byte)4, parsed.Dar);
        Assert.Equal("对象未定义", parsed.DarText);
        Assert.Equal((byte)0x07, parsed.Piid);
        Assert.Equal("2000/02/00", parsed.OadText);
        Assert.Empty(parsed.Data);
        Assert.Equal("拒绝读写", Dlt698Framing.DarText(3));
        Assert.Equal("类型不匹配", Dlt698Framing.DarText(7));
    }

    [Fact]
    public void Dlt645_AbnormalErrorCodes_AllMapped()
    {
        for (byte code = 1; code <= 7; code++)
        {
            var frame = Dlt645Framing.Build("123456789012", 0xD1, [code]);
            Assert.True(Dlt645Framing.TryParse(frame, out var parsed));
            Assert.True(parsed.Abnormal);
            Assert.DoesNotContain("未知错误", Dlt645Framing.ErrorText(parsed.Data[0]));
        }
        Assert.Contains("未知错误", Dlt645Framing.ErrorText(0x7F));
    }
}
