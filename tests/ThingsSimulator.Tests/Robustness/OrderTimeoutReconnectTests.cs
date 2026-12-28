using ThingsSimulator.Protocols.IEC60870;
using ThingsSimulator.Protocols.Modbus;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.Robustness;

public class OrderTimeoutReconnectTests
{
    [Fact]
    public async Task Iec104_OutOfOrderIFrame_ClosesLink()
    {
        await using var h = new Iec104TestHarness();
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        await Iec104TestHarness.ActivateRawAsync(stream);
        var link = h.AcceptedLinks.Single();
        int closed = 0;
        link.Closed += () => Interlocked.Increment(ref closed);

        // NS=5 乱序，期望 0 → 严格语义：关闭链路，不交付
        var outOfOrder = Iec104Frame.Data(5, 0, GoldenSamples.Get("104-i-m-sp-na-1").AsSpan(6).ToArray());
        await stream.WriteAsync(outOfOrder.Encode());
        await stream.FlushAsync();

        await WaitHelper.AssertUntilAsync(() => Volatile.Read(ref closed) == 1, "乱序 I 帧应导致断链", 3000);
        Assert.Contains(h.ServerNotices, n => n.Contains("I 帧序号错误"));
        Assert.Empty(h.ServerFrames);
    }

    [Fact]
    public async Task Iec104_InvalidSFrameAck_ClosesLink()
    {
        await using var h = new Iec104TestHarness();
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        await Iec104TestHarness.ActivateRawAsync(stream);
        var link = h.AcceptedLinks.Single();
        int closed = 0;
        link.Closed += () => Interlocked.Increment(ref closed);

        await stream.WriteAsync(Iec104Frame.Ack(3).Encode()); // 未发送任何 I 帧却确认 N(R)=3
        await stream.FlushAsync();

        await WaitHelper.AssertUntilAsync(() => Volatile.Read(ref closed) == 1, "非法确认号应断链", 3000);
        Assert.Contains(h.ServerNotices, n => n.Contains("确认序号非法"));
    }

    [Fact]
    public async Task Iec104_DisconnectAndReconnect_Reactivates()
    {
        await using var h = new Iec104TestHarness();
        var first = await h.ConnectAsync();
        var obs1 = new LinkObserver(first);
        first.SendControl(Iec104Frame.StartDtAct);
        await WaitHelper.AssertUntilAsync(() => first.IsActive && Volatile.Read(ref obs1.ActivatedCount) == 1,
            "首次连接应激活并触发 Activated 事件");
        Assert.Equal(1, Volatile.Read(ref obs1.ActivatedCount));

        first.Dispose();
        await WaitHelper.AssertUntilAsync(() => obs1.ClosedCount == 1, "应触发 Closed 事件");
        await WaitHelper.AssertUntilAsync(() => h.Server.ActiveCount == 0, "服务端应移除断开链路");

        var second = await h.ConnectAsync();
        using var obs2 = new LinkObserver(second);
        second.SendControl(Iec104Frame.StartDtAct);
        await WaitHelper.AssertUntilAsync(() => second.IsActive && h.Server.ActiveCount == 1 &&
            Volatile.Read(ref obs2.ActivatedCount) == 1, "重连后应重新激活");
        Assert.Equal(1, Volatile.Read(ref obs2.ActivatedCount));
        second.Dispose();
    }

    [Fact]
    public async Task Iec104_IdleTimeout_T3SendsTestFrAct()
    {
        await using var h = new Iec104TestHarness(t1: 5, t2: 5, t3: 1);
        using var raw = await h.ConnectRawAsync();
        await raw.GetStream().WriteAsync(GoldenSamples.Get("104-start-dt-act"));
        await raw.GetStream().FlushAsync();

        await WaitHelper.AssertUntilAsync(() => h.ServerRawSent.Any(f => f.AsSpan(2, 4).SequenceEqual(new byte[] { 0x43, 0, 0, 0 })),
            "t3 空闲超时后应发送 TESTFR ACT", timeoutMs: 3000);
    }

    [Fact]
    public async Task ModbusRtu_FragmentedWithoutSilence_IsDiscarded()
    {
        var partial = GoldenSamples.Get("modbus-rtu-read-req").AsSpan(0, 3).ToArray();
        using var stream = new MemoryStream(partial);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(120));
        Assert.Null(await RtuLink.ReadFrameAsync(stream, cts.Token));
    }
}
