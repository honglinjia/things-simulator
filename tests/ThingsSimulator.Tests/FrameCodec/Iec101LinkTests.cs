using ThingsSimulator.Protocols.IEC60870;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.FrameCodec;

public class Iec101LinkTests
{
    [Fact]
    public void Ft12_SendVariableFrame_MatchesGolden()
    {
        using var stream = new MemoryStream();
        using var link = new IecFt12Link(stream, 1, 1, singleCharAck: true, primary: true);
        var asdu = Hex.Parse("01 01 03 01 01 00 00 01");
        link.SendAsdu(asdu, 1);
        Assert.Equal(Hex.Parse("68 0A 0A 68 63 01 01 01 03 01 01 00 00 01 6C 16"), stream.ToArray());
    }

    [Fact]
    public void Ft12_SendFixedFrame_AndSingleCharAck()
    {
        using var stream = new MemoryStream();
        using var link = new IecFt12Link(stream, 1, 1, singleCharAck: true, primary: true);
        link.RequestClass2(1);
        Assert.Equal(Hex.Parse("10 6A 01 6B 16"), stream.ToArray());

        stream.SetLength(0);
        using var ackLink = new IecFt12Link(stream, 1, 1, singleCharAck: true, primary: false);
        ackLink.SendAck(1);
        Assert.Equal(new byte[] { 0xE5 }, stream.ToArray());

        stream.SetLength(0);
        using var negLink = new IecFt12Link(stream, 1, 1, singleCharAck: false, primary: false);
        negLink.SendAck(1, positive: false);
        Assert.Equal(Hex.Parse("10 01 01 02 16"), stream.ToArray());
    }

    [Fact]
    public async Task Ft12_ReceiveGolden_ExtractsAsduAndHandlesClassRequests()
    {
        var input = Hex.Parse(
            "68 0A 0A 68 03 01 01 01 03 01 01 00 00 01 0C 16 " +
            "10 6A 01 6B 16 " +
            "E5");
        using var stream = new DuplexTestStream(input);
        using var link = new IecFt12Link(stream, 1, 1, singleCharAck: true, primary: false);
        var asdus = new List<byte[]>();
        var classes = new List<int>();
        var rawCount = 0;
        link.AsduBytesReceived += b => asdus.Add(b);
        link.ClassRequestReceived += c => classes.Add(c);
        link.RawReceived += _ => rawCount++;
        link.Start();

        await WaitHelper.AssertUntilAsync(() => rawCount == 3, "应收到 3 帧 FT1.2 报文");

        Assert.Single(asdus);
        Assert.Equal(Hex.Parse("01 01 03 01 01 00 00 01"), asdus[0]);
        Assert.Equal([10], classes);
        // 从站收到 Class2 请求且队列为空时回 E5
        await WaitHelper.AssertUntilAsync(() => stream.Written.Length == 1, "应回写单字符确认 E5");
        Assert.Equal(new byte[] { 0xE5 }, stream.Written.ToArray());
    }

    [Fact]
    public async Task Ft12_ChecksumError_IsDiscardedAndNextFrameParsed()
    {
        var bad = Hex.Parse("68 0A 0A 68 03 01 01 01 03 01 01 00 00 01 00 16");
        var good = Hex.Parse("68 0A 0A 68 03 01 01 01 03 01 01 00 00 01 0C 16");
        using var stream = new DuplexTestStream([.. bad, .. good]);
        using var link = new IecFt12Link(stream, 1, 1, true, false);
        var notices = new List<string>();
        var asdus = new List<byte[]>();
        link.Notice += n => notices.Add(n);
        link.AsduBytesReceived += a => asdus.Add(a);
        link.Start();

        await WaitHelper.AssertUntilAsync(() => asdus.Count == 1, "坏帧之后应解析出后续合法帧");
        Assert.Contains(notices, n => n.Contains("校验和"));
    }

    [Fact]
    public async Task Ft12_FragmentedAndStickyFrames_ParsedCorrectly()
    {
        var frame1 = Hex.Parse("68 0A 0A 68 03 01 01 01 03 01 01 00 00 01 0C 16");
        var frame2 = Hex.Parse("10 6A 01 6B 16");
        var all = new byte[frame1.Length + frame2.Length];
        frame1.CopyTo(all, 0);
        frame2.CopyTo(all, frame1.Length);

        using var stream = new ChunkedReadStream(all, 3);
        using var link = new IecFt12Link(stream, 1, 1, true, false);
        var count = 0;
        link.RawReceived += _ => count++;
        link.Start();

        await WaitHelper.AssertUntilAsync(() => count == 2, "分片+粘连输入应还原 2 帧");
    }

    private sealed class ChunkedReadStream(byte[] data, int chunk) : DuplexTestStream(data)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var n = Math.Min(chunk, buffer.Length);
            var read = Read(buffer.Span[..n]);
            return ValueTask.FromResult(read);
        }
    }

    /// <summary>读输入报文、写输出报文分离的双工测试流，避免写回内容污染接收缓冲。</summary>
    private class DuplexTestStream(byte[] input) : Stream
    {
        private readonly MemoryStream _in = new(input);
        public MemoryStream Written { get; } = new();
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => _in.Length;
        public override long Position { get => _in.Position; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => _in.Read(buffer, offset, count);
        public override int Read(Span<byte> buffer) => _in.Read(buffer);
        public override void Write(byte[] buffer, int offset, int count) => Written.Write(buffer, offset, count);
        public override void Write(ReadOnlySpan<byte> buffer) => Written.Write(buffer);
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing) { _in.Dispose(); Written.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
