using ThingsSimulator.Protocols.IEC60870;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.Iec104;

public class Iec104SequenceTests
{
    [Fact]
    public void SequenceModulo32768_EncodeDecodeBoundary()
    {
        var asdu = new byte[] { 0x01, 0x02 };
        var last = Iec104Frame.Data(32767, 32767, asdu);
        var next = Iec104Frame.Data(0, 0, asdu);

        var dLast = Iec104Frame.Decode(last.Encode());
        var dNext = Iec104Frame.Decode(next.Encode());
        Assert.NotNull(dLast);
        Assert.NotNull(dNext);
        Assert.Equal(32767, dLast.SendSeq);
        Assert.Equal(32767, dLast.RecvSeq);
        Assert.Equal(0, dNext.SendSeq);
        Assert.Equal(0, dNext.RecvSeq);
        Assert.Equal(new byte[] { 0xFE, 0xFF, 0xFE, 0xFF }, last.Encode().AsSpan(2, 4).ToArray());
        Assert.Equal(new byte[] { 0x00, 0x00, 0x00, 0x00 }, next.Encode().AsSpan(2, 4).ToArray());
        // 伪造的 I 帧 N(R) 最低位为 1 时不是合法控制域
        Assert.Null(Iec104Frame.Decode(new byte[] { 0x68, 0x04, 0x00, 0x00, 0x03, 0x00 }));
    }

    [Fact]
    public async Task OutOfOrderIFrame_IsProtocolError_ClosesLinkAndDropsAsdu()
    {
        await using var h = new Iec104TestHarness(t1: 10, t2: 10, t3: 10, k: 12);
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        await Iec104TestHarness.ActivateRawAsync(stream);
        var link = h.AcceptedLinks.Single();
        int closed = 0;
        link.Closed += () => Interlocked.Increment(ref closed);

        var asdu = Iec104TestHarness.MakeAsdu().Encode(h.App);
        await stream.WriteAsync(Iec104Frame.Data(5, 0, asdu).Encode()); // 期望 0，收到 5：序号跳跃
        await stream.FlushAsync();

        await WaitHelper.AssertUntilAsync(() => Volatile.Read(ref closed) == 1, "序号跳跃应关闭链路", 3000);
        Assert.Contains(h.ServerNotices, n => n.Contains("I 帧序号错误"));
        Assert.Empty(h.ServerFrames); // 乱序帧不得交付应用层
        Assert.False(link.IsActive);
    }

    [Fact]
    public async Task DuplicateIFrame_WithinK_IsDiscardedAndReAcknowledged()
    {
        await using var h = new Iec104TestHarness(t1: 10, t2: 10, t3: 10, k: 3, w: 8);
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        await Iec104TestHarness.ActivateRawAsync(stream);
        var link = h.AcceptedLinks.Single();

        var asdu = Iec104TestHarness.MakeAsdu().Encode(h.App);
        var frame0 = Iec104Frame.Data(0, 0, asdu).Encode();
        await stream.WriteAsync(frame0);
        await stream.FlushAsync();
        await WaitHelper.AssertUntilAsync(() => h.ServerFrames.Count == 1, "首帧应被接收");

        // 重发同一个 Ns=0：落在接收窗口 k=3 内的旧序号，判定为重复帧
        await stream.WriteAsync(frame0);
        await stream.FlushAsync();

        await WaitHelper.AssertUntilAsync(
            () => h.ServerRawSent.Any(b => Iec104Frame.Decode(b) is { Kind: Iec104FrameKind.S, RecvSeq: 1 }),
            "重复帧应触发 S(1) 确认");
        Assert.Single(h.ServerFrames); // 重复帧不交付应用层
        Assert.True(link.IsActive);
        Assert.Contains(h.ServerNotices, n => n.Contains("重复 I 帧"));
    }

    [Fact]
    public async Task RollbackBeyondK_IsProtocolError_ClosesLink()
    {
        await using var h = new Iec104TestHarness(t1: 10, t2: 10, t3: 10, k: 3, w: 8);
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        await Iec104TestHarness.ActivateRawAsync(stream);
        var link = h.AcceptedLinks.Single();
        int closed = 0;
        link.Closed += () => Interlocked.Increment(ref closed);

        var asdu = Iec104TestHarness.MakeAsdu().Encode(h.App);
        await stream.WriteAsync(Iec104Frame.Data(0, 0, asdu).Encode());
        await stream.WriteAsync(Iec104Frame.Data(1, 0, asdu).Encode());
        await stream.WriteAsync(Iec104Frame.Data(2, 0, asdu).Encode());
        await stream.FlushAsync();
        await WaitHelper.AssertUntilAsync(() => h.ServerFrames.Count == 3, "前 3 帧应被接收");

        // V(R)=3，收到 Ns=0：倒退 3 帧。k=3 时按重复帧处理；改发倒退超过 k 的 Ns=32767（倒退 4）
        await stream.WriteAsync(Iec104Frame.Data(32767, 0, asdu).Encode());
        await stream.FlushAsync();
        await WaitHelper.AssertUntilAsync(() => Volatile.Read(ref closed) == 1, "倒退超过 k 的序号应断链", 3000);
        Assert.Contains(h.ServerNotices, n => n.Contains("I 帧序号错误"));
        Assert.Equal(3, h.ServerFrames.Count);
    }

    [Fact]
    public async Task AckBeyondSent_ClosesLink()
    {
        await using var h = new Iec104TestHarness(t1: 10, t2: 10, t3: 10, k: 12);
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        await Iec104TestHarness.ActivateRawAsync(stream);
        var link = h.AcceptedLinks.Single();
        int closed = 0;
        link.Closed += () => Interlocked.Increment(ref closed);

        await stream.WriteAsync(Iec104Frame.Ack(5).Encode()); // V(S)=0，不存在 Ns=0..4
        await stream.FlushAsync();

        await WaitHelper.AssertUntilAsync(() => Volatile.Read(ref closed) == 1, "确认未发送帧应断链", 3000);
        Assert.Contains(h.ServerNotices, n => n.Contains("确认序号非法"));
    }

    [Fact]
    public async Task AckRollback_ClosesLink()
    {
        await using var h = new Iec104TestHarness(t1: 10, t2: 10, t3: 10, k: 12);
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        await Iec104TestHarness.ActivateRawAsync(stream);
        var link = h.AcceptedLinks.Single();
        int closed = 0;
        link.Closed += () => Interlocked.Increment(ref closed);

        for (int i = 0; i < 5; i++) link.SendAsdu(Iec104TestHarness.MakeAsdu(i + 1));
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        for (int i = 0; i < 5; i++)
            Assert.NotNull(await Iec104TestHarness.ReadFrameAsync(stream, cts.Token));

        await stream.WriteAsync(Iec104Frame.Ack(5).Encode());
        await stream.WriteAsync(Iec104Frame.Ack(2).Encode()); // 确认序号回退
        await stream.FlushAsync();

        await WaitHelper.AssertUntilAsync(() => Volatile.Read(ref closed) == 1, "确认回退应断链", 3000);
        Assert.Contains(h.ServerNotices, n => n.Contains("确认序号非法"));
    }

    [Fact]
    public async Task InvalidNrInIFrame_RejectedBeforeDelivery()
    {
        await using var h = new Iec104TestHarness(t1: 10, t2: 10, t3: 10, k: 12);
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        await Iec104TestHarness.ActivateRawAsync(stream);
        var link = h.AcceptedLinks.Single();
        int closed = 0;
        link.Closed += () => Interlocked.Increment(ref closed);

        var asdu = Iec104TestHarness.MakeAsdu().Encode(h.App);
        await stream.WriteAsync(Iec104Frame.Data(0, 3, asdu).Encode()); // Ns 正确但 N(R)=3 未发送
        await stream.FlushAsync();

        await WaitHelper.AssertUntilAsync(() => Volatile.Read(ref closed) == 1, "I 帧内非法 N(R) 应断链", 3000);
        Assert.Contains(h.ServerNotices, n => n.Contains("确认序号非法"));
        Assert.Empty(h.ServerFrames);
    }

    [Fact]
    public async Task IFrameBeforeStartDt_IsIgnored()
    {
        await using var h = new Iec104TestHarness(t1: 10, t2: 10, t3: 10, k: 12);
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        await WaitHelper.AssertUntilAsync(() => h.AcceptedLinks.Count == 1, "服务端应接受连接");
        var asdu = Iec104TestHarness.MakeAsdu().Encode(h.App);
        await stream.WriteAsync(Iec104Frame.Data(0, 0, asdu).Encode());
        await stream.FlushAsync();

        await WaitHelper.AssertUntilAsync(() => h.ServerNotices.Any(n => n.Contains("未激活")), "未激活链路应忽略 I 帧");
        Assert.Empty(h.ServerFrames);
        Assert.True(h.AcceptedLinks.Single().IsConnected);
    }
}
