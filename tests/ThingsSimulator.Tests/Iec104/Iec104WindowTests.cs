using ThingsSimulator.Protocols.IEC60870;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.Iec104;

public class Iec104WindowTests
{
    [Fact]
    public async Task KWindow_BlocksAtK_AndResumesOnAck()
    {
        await using var h = new Iec104TestHarness(t1: 10, t2: 10, t3: 10, k: 3, w: 8);
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        await Iec104TestHarness.ActivateRawAsync(stream);
        var link = h.AcceptedLinks.Single();
        Assert.Equal(3, link.K);
        Assert.Equal(3, link.W); // w 不超过 k

        for (int i = 0; i < 5; i++)
            link.SendAsdu(Iec104TestHarness.MakeAsdu(i + 1));

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var first = new List<Iec104Frame>();
        for (int i = 0; i < 3; i++)
            first.Add((await Iec104TestHarness.ReadFrameAsync(stream, cts.Token))!);

        Assert.All(first, f => Assert.Equal(Iec104FrameKind.I, f.Kind));
        Assert.Equal([0, 1, 2], first.Select(f => f.SendSeq).ToArray());
        Assert.Equal(3, link.UnconfirmedCount);
        Assert.Equal(2, link.PendingCount);
        Assert.False(stream.DataAvailable, "k 窗口满后不得继续发送未确认的 I 帧");

        // 确认前 3 帧后，k 窗口腾出空间，缓存中的 2 帧自动续发
        await stream.WriteAsync(Iec104Frame.Ack(3).Encode());
        await stream.FlushAsync();

        var second = new List<Iec104Frame>();
        for (int i = 0; i < 2; i++)
            second.Add((await Iec104TestHarness.ReadFrameAsync(stream, cts.Token))!);
        Assert.Equal([3, 4], second.Select(f => f.SendSeq).ToArray());
        Assert.All(second, f => Assert.Equal(Iec104FrameKind.I, f.Kind));
        Assert.Equal(0, link.PendingCount);
        Assert.Equal(2, link.UnconfirmedCount);
        Assert.True(link.IsActive);
    }

    [Fact]
    public async Task SendBeforeActivation_IsBufferedUntilStartDtCon()
    {
        await using var h = new Iec104TestHarness(t1: 10, t2: 10, t3: 10, k: 3, w: 3);
        using var raw = await h.ConnectRawAsync();
        await WaitHelper.AssertUntilAsync(() => h.AcceptedLinks.Count == 1, "服务端应接受连接");
        var link = h.AcceptedLinks.Single();

        link.SendAsdu(Iec104TestHarness.MakeAsdu(7));
        Assert.False(link.IsActive);
        Assert.Equal(1, link.PendingCount);
        Assert.Empty(h.ServerRawSent); // 未激活前不发 I 帧

        var stream = raw.GetStream();
        await Iec104TestHarness.ActivateRawAsync(stream);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        var frame = await Iec104TestHarness.ReadFrameAsync(stream, cts.Token);
        Assert.NotNull(frame);
        Assert.Equal(Iec104FrameKind.I, frame.Kind);
        Assert.Equal(0, frame.SendSeq);
        Assert.Equal(0, link.PendingCount);
        Assert.Equal(1, link.UnconfirmedCount);
    }

    [Fact]
    public async Task WWindow_AutoSackAfterWFrames()
    {
        await using var h = new Iec104TestHarness(t1: 10, t2: 10, t3: 10, k: 12, w: 3);
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        await Iec104TestHarness.ActivateRawAsync(stream);

        var asdu = Iec104TestHarness.MakeAsdu().Encode(h.App);
        for (int ns = 0; ns < 3; ns++)
            await stream.WriteAsync(Iec104Frame.Data(ns, 0, asdu).Encode());
        await stream.FlushAsync();

        await WaitHelper.AssertUntilAsync(
            () => h.ServerRawSent.Any(b => Iec104Frame.Decode(b) is { Kind: Iec104FrameKind.S, RecvSeq: 3 }),
            "收到 w=3 帧后应自动发送 S(3) 确认");
    }

    [Fact]
    public async Task SFrameAck_ClearsUnconfirmed_NoRetransmitOrClose()
    {
        await using var h = new Iec104TestHarness(t1: 1, t2: 10, t3: 10, k: 3, w: 8);
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        await Iec104TestHarness.ActivateRawAsync(stream);

        var link = h.AcceptedLinks.Single();
        for (int i = 0; i < 3; i++)
            link.SendAsdu(Iec104TestHarness.MakeAsdu(i + 1));

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        for (int i = 0; i < 3; i++)
            Assert.NotNull(await Iec104TestHarness.ReadFrameAsync(stream, cts.Token));
        Assert.Equal(3, link.UnconfirmedCount);

        await stream.WriteAsync(Iec104Frame.Ack(3).Encode());
        await stream.FlushAsync();
        await WaitHelper.AssertUntilAsync(() => link.UnconfirmedCount == 0, "确认后未确认队列应清空");
        await Task.Delay(1300); // 超过 t1

        Assert.True(link.IsActive, "已确认的帧不应触发 t1 断链");
        Assert.True(link.IsConnected);
        Assert.False(stream.DataAvailable, "已确认帧不应再被重发");
    }
}
