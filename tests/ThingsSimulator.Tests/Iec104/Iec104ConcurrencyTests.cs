using ThingsSimulator.Protocols.IEC60870;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.Iec104;

public class Iec104ConcurrencyTests
{
    [Fact]
    public async Task MultipleMasters_ActivateAndBroadcast()
    {
        await using var h = new Iec104TestHarness(t1: 10, t2: 10, t3: 10);
        var clients = new List<Iec104Link>();
        var observers = new List<LinkObserver>();
        for (int i = 0; i < 3; i++)
        {
            var link = await h.ConnectAsync();
            clients.Add(link);
            observers.Add(new LinkObserver(link));
            link.SendControl(Iec104Frame.StartDtAct);
        }

        await WaitHelper.AssertUntilAsync(() => h.Server.ActiveCount == 3, "3 个主站应全部激活");
        h.Server.Enqueue(Iec104TestHarness.MakeAsdu(42, 1));

        foreach (var obs in observers)
            await WaitHelper.AssertUntilAsync(() => obs.Asdus.Count >= 1, "每个主站都应收到广播 ASDU");
        Assert.All(observers, o => Assert.Single(o.Asdus));
        Assert.All(observers, o => Assert.Equal(42, o.Asdus.Single()!.Objects.Single().IoA));

        foreach (var c in clients) c.Dispose();
    }

    [Fact]
    public async Task OneMasterDisconnect_OthersContinueReceiving()
    {
        await using var h = new Iec104TestHarness(t1: 10, t2: 10, t3: 10);
        var first = await h.ConnectAsync();
        var second = await h.ConnectAsync();
        var third = await h.ConnectAsync();
        var obs2 = new LinkObserver(second);
        var obs3 = new LinkObserver(third);
        foreach (var c in new[] { first, second, third }) c.SendControl(Iec104Frame.StartDtAct);
        await WaitHelper.AssertUntilAsync(() => h.Server.ActiveCount == 3, "3 个主站应全部激活");

        first.Dispose();
        await WaitHelper.AssertUntilAsync(() => h.Server.ActiveCount == 2, "断开后应剩余 2 个激活主站");

        h.Server.Enqueue(Iec104TestHarness.MakeAsdu(77, 1));
        await WaitHelper.AssertUntilAsync(() => obs2.Asdus.Count >= 1 && obs3.Asdus.Count >= 1,
            "剩余主站仍应收到广播");
        second.Dispose();
        third.Dispose();
    }

    [Fact]
    public async Task ConcurrentSendAsdu_SendSequenceUniqueAndMonotonic()
    {
        await using var h = new Iec104TestHarness(t1: 10, t2: 10, t3: 10, k: 64, w: 64);
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        await Iec104TestHarness.ActivateRawAsync(stream);
        var link = h.AcceptedLinks.Single();

        const int threads = 4;
        const int perThread = 50;
        var tasks = Enumerable.Range(0, threads).Select(t => Task.Run(() =>
        {
            for (int i = 0; i < perThread; i++)
                link.SendAsdu(Iec104TestHarness.MakeAsdu(t * 100 + i, 1));
        })).ToArray();
        await Task.WhenAll(tasks);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var seqs = new List<int>();
        while (seqs.Count < threads * perThread)
        {
            var frame = await Iec104TestHarness.ReadFrameAsync(stream, cts.Token);
            Assert.NotNull(frame);
            if (frame.Kind == Iec104FrameKind.U) continue; // 忽略 t3/TESTFR 等控制帧
            Assert.Equal(Iec104FrameKind.I, frame.Kind);
            seqs.Add(frame.SendSeq);
            // k=64 窗口流控：读取方按批确认，窗口腾出后链路的待发缓存才会继续发出后续 I 帧
            if (seqs.Count % 16 == 0)
            {
                await stream.WriteAsync(Iec104Frame.Ack((frame.SendSeq + 1) % 32768).Encode());
                await stream.FlushAsync();
            }
        }
        Assert.Equal(threads * perThread, seqs.Distinct().Count());
        Assert.Equal(Enumerable.Range(0, threads * perThread), seqs.OrderBy(x => x).ToArray());
    }
}
