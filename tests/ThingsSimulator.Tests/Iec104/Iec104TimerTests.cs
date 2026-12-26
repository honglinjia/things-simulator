using ThingsSimulator.Protocols.IEC60870;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.Iec104;

public class Iec104TimerTests
{
    [Fact]
    public async Task T1_Timeout_ClosesLink_WithoutRetransmit()
    {
        await using var h = new Iec104TestHarness(t1: 1, t2: 10, t3: 10);
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        await Iec104TestHarness.ActivateRawAsync(stream);

        var link = h.AcceptedLinks.Single();
        int closed = 0;
        link.Closed += () => Interlocked.Increment(ref closed);
        link.SendAsdu(Iec104TestHarness.MakeAsdu());

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        var first = await Iec104TestHarness.ReadFrameAsync(stream, cts.Token);
        Assert.NotNull(first);
        Assert.Equal(Iec104FrameKind.I, first.Kind);

        // 不确认：t1 超时后按 IEC 60870-5-104 关闭 TCP 连接，且不重传该 I 帧
        await WaitHelper.AssertUntilAsync(() => Volatile.Read(ref closed) == 1 && !link.IsConnected,
            "t1 超时后应关闭链路", 4000);
        Assert.Contains(h.ServerNotices, n => n.Contains("t1 超时"));
        Assert.Single(h.ServerRawSent, b => Iec104Frame.Decode(b)?.Kind == Iec104FrameKind.I);
    }

    [Fact]
    public async Task T2_SendsMissingAckAfterReceive()
    {
        await using var h = new Iec104TestHarness(t1: 10, t2: 1, t3: 10, w: 8);
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        await Iec104TestHarness.ActivateRawAsync(stream);

        var asdu = Iec104TestHarness.MakeAsdu().Encode(h.App);
        await stream.WriteAsync(Iec104Frame.Data(0, 0, asdu).Encode());
        await stream.FlushAsync();

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var ack = await Iec104TestHarness.ReadFrameAsync(stream, cts.Token);
        Assert.NotNull(ack);
        Assert.Equal(Iec104FrameKind.S, ack.Kind);
        Assert.Equal(1, ack.RecvSeq);
    }

    [Fact]
    public async Task T3_KeepAliveWithTestFrActAndCon()
    {
        await using var h = new Iec104TestHarness(t1: 10, t2: 10, t3: 1);
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        await Iec104TestHarness.ActivateRawAsync(stream);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var keepAlive = await Iec104TestHarness.ReadFrameAsync(stream, cts.Token);
        Assert.NotNull(keepAlive);
        Assert.Equal(Iec104FrameKind.U, keepAlive.Kind);
        Assert.Equal(Iec104Frame.TestFrAct, keepAlive.UFunction);

        await stream.WriteAsync(Iec104Frame.Control(Iec104Frame.TestFrCon).Encode());
        await stream.FlushAsync();
        Assert.True(h.AcceptedLinks.Single().IsActive, "TESTFR CON 不应中断链路");
        Assert.DoesNotContain(h.ServerNotices, n => n.Contains("失败"));
    }

    [Fact]
    public async Task TestFrConTimeout_ClosesLink()
    {
        await using var h = new Iec104TestHarness(t1: 1, t2: 10, t3: 1);
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        await Iec104TestHarness.ActivateRawAsync(stream);
        var link = h.AcceptedLinks.Single();
        int closed = 0;
        link.Closed += () => Interlocked.Increment(ref closed);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        var keepAlive = await Iec104TestHarness.ReadFrameAsync(stream, cts.Token);
        Assert.NotNull(keepAlive);
        Assert.Equal(Iec104Frame.TestFrAct, keepAlive.UFunction);

        // 不回复 TESTFR CON：t1 超时后关闭链路
        await WaitHelper.AssertUntilAsync(() => Volatile.Read(ref closed) == 1, "未收到 TESTFR CON 应在 t1 后断链", 4000);
        Assert.Contains(h.ServerNotices, n => n.Contains("TESTFR CON"));
    }

    [Fact]
    public async Task StartDtAndStopDt_HandshakeRoundTrip()
    {
        await using var h = new Iec104TestHarness(t1: 10, t2: 10, t3: 10);
        var link = await h.ConnectAsync();
        using var obs = new LinkObserver(link);

        link.SendControl(Iec104Frame.StartDtAct);
        await WaitHelper.AssertUntilAsync(() => link.IsActive && obs.ActivatedCount == 1, "STARTDT CON 应激活链路");
        Assert.Contains(obs.Sent, b => Iec104Frame.Decode(b)?.UFunction == Iec104Frame.StartDtAct);

        link.SendControl(Iec104Frame.StopDtAct);
        await WaitHelper.AssertUntilAsync(() => !link.IsActive, "STOPDT CON 应停用数据传输");
        Assert.Contains(h.ServerRawSent, b => Iec104Frame.Decode(b)?.UFunction == Iec104Frame.StopDtCon);
        link.Dispose();
    }
}
