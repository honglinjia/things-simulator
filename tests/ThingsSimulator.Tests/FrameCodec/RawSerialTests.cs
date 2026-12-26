using System.Text;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.RawSerial;
using Xunit;

namespace ThingsSimulator.Tests.FrameCodec;

public class RawSerialTests
{
    [Theory]
    [InlineData("UTF8", "CRLF", "HELLO", "48454C4C4F0D0A", "HELLO")]
    [InlineData("ASCII", "LF", "AT+CMD", "41542B434D440A", "AT+CMD")]
    [InlineData("ASCII", "CR", "OK", "4F4B0D", "OK")]
    [InlineData("ASCII", "None", "RAW", "524157", "RAW")]
    [InlineData("Hex", "None", "01 0A 0D FF", "010A0DFF", "010A0DFF")]
    public void EncodeDecode_RoundTrip(string encoding, string delimiter, string input, string expectedHex, string expectedText)
    {
        var session = new ProbeSession(new RawSerialConfig { Encoding = encoding, FrameDelimiter = delimiter });
        var encoded = session.PublicEncode(input);
        Assert.Equal(expectedHex, Convert.ToHexString(encoded));
        Assert.Equal(expectedText, session.PublicDecode(encoded));
    }

    [Fact]
    public void Encode_Hex_IgnoresOddTrailingNibble()
    {
        var session = new ProbeSession(new RawSerialConfig { Encoding = "Hex", FrameDelimiter = "None" });
        Assert.Equal(new byte[] { 0x01, 0xAB }, session.PublicEncode("01 ABA"));
    }

    [Fact]
    public async Task ReadFrameAsync_DelimiterSplitsStickyFrames()
    {
        var data = Encoding.ASCII.GetBytes("A\nB\nC\n");
        using var stream = new MemoryStream(data);
        var session = new ProbeSession(new RawSerialConfig { Encoding = "ASCII", FrameDelimiter = "LF" });
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));

        var frames = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            var frame = await session.PublicReadFrameAsync(stream, cts.Token);
            Assert.NotNull(frame);
            frames.Add(session.PublicDecode(frame));
        }
        Assert.Equal(["A", "B", "C"], frames);
    }

    [Fact]
    public async Task ReadFrameAsync_NoDelimiter_ReturnsAvailableBytes()
    {
        using var stream = new MemoryStream([0x01, 0x02, 0x03]);
        var session = new ProbeSession(new RawSerialConfig { Encoding = "Hex", FrameDelimiter = "None" });
        var frame = await session.PublicReadFrameAsync(stream, CancellationToken.None);
        Assert.Equal(new byte[] { 0x01, 0x02, 0x03 }, frame);
    }

    private sealed class ProbeSession : SerialSessionBase
    {
        public ProbeSession(SessionConfig config) : base(config) { }
        public byte[] PublicEncode(string text) => Encode(text);
        public string PublicDecode(byte[] bytes) => Decode(bytes);
        public Task<byte[]?> PublicReadFrameAsync(Stream stream, CancellationToken token) => ReadFrameAsync(stream, token);
        public override Task StartAsync() => Task.CompletedTask;
        public override Task StopAsync() => Task.CompletedTask;
    }
}
