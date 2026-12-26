using System.Net;
using System.Net.Sockets;
using ThingsSimulator.Protocols.Dlt;
using ThingsSimulator.Protocols.IEC60870;
using ThingsSimulator.Protocols.Modbus;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.Robustness;

public class FragmentationTests
{
    [Fact]
    public async Task Iec104_ByteByByteFragmentation_Reassembles()
    {
        await using var h = new Iec104TestHarness();
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        var frame = GoldenSamples.Get("104-start-dt-act");
        foreach (var b in frame)
        {
            await stream.WriteAsync(new byte[] { b });
            await stream.FlushAsync();
        }
        await WaitHelper.AssertUntilAsync(() => h.AcceptedLinks.Count == 1 && h.AcceptedLinks.Single().IsActive,
            "逐字节分片应重组出 STARTDT ACT");
    }

    [Fact]
    public async Task Iec104_StickyFrames_AllParsed()
    {
        await using var h = new Iec104TestHarness();
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        byte[] sticky =
        [
            .. GoldenSamples.Get("104-start-dt-act"),
            .. GoldenSamples.Get("104-test-fr-act"),
            .. GoldenSamples.Get("104-stop-dt-act")
        ];
        await stream.WriteAsync(sticky);
        await stream.FlushAsync();

        var observer = await WaitForObserverAsync(h);
        await WaitHelper.AssertUntilAsync(() => h.ServerRawReceived.Count >= 3, "3 帧粘连应全部收到");
        Assert.Equal(sticky.Length, h.ServerRawReceived.Sum(f => f.Length));
        Assert.Empty(observer.Frames); // U 帧不产生 ASDU 事件
    }

    [Fact]
    public async Task Iec104_MixedGarbageHalfFrameAndStickyFrames()
    {
        await using var h = new Iec104TestHarness();
        using var raw = await h.ConnectRawAsync();
        var stream = raw.GetStream();
        var start = GoldenSamples.Get("104-start-dt-act");
        var half = start.AsSpan(0, 3).ToArray();
        await stream.WriteAsync(half);
        await stream.WriteAsync(new byte[] { 0xAA, 0x55 });
        await stream.WriteAsync(start);
        await stream.FlushAsync();

        await WaitHelper.AssertUntilAsync(() => h.AcceptedLinks.Count == 1 && h.AcceptedLinks.Single().IsActive,
            "半帧 + 垃圾 + 合法帧混合应恢复并激活");
    }

    [Fact]
    public void Dlt645_StickyAndPartialFrames_ExtractInOrder()
    {
        var a = GoldenSamples.Get("645-read-di0");
        var b = GoldenSamples.Get("645-resp-di0");
        var shortFrame = a.AsSpan(0, 10).ToArray();

        Assert.False(Dlt645Framing.TryExtract(shortFrame, out _, out var partiallyConsumed));
        Assert.Equal(0, partiallyConsumed); // 帧头未收全时保留起点，consumed=0

        byte[] buffer = [.. a, .. b];
        Assert.True(Dlt645Framing.TryExtract(buffer, out var first, out var c1));
        Assert.True(Dlt645Framing.TryExtract(buffer.AsSpan(c1), out var second, out var c2));
        Assert.Equal(a.Length + b.Length, c1 + c2);
        Assert.Equal((byte)0x11, first.Control);
        Assert.Equal((byte)0x91, second.Control);
    }

    [Fact]
    public void Dlt698_StickyFrames_ExtractInOrder()
    {
        var a = GoldenSamples.Get("698-read-voltage");
        var b = GoldenSamples.Get("698-resp-voltage");
        byte[] buffer = [.. a, .. b];
        var first = Dlt698Framing.TryExtract(buffer, out var c1);
        var second = Dlt698Framing.TryExtract(buffer.AsSpan(c1), out var c2);
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(a.Length + b.Length, c1 + c2);
        Assert.False(first.FromSlave);
        Assert.True(second.FromSlave);
    }

    [Fact]
    public async Task ModbusRtu_ReadFrameAsync_HandlesStickyAndBadCrc()
    {
        var good1 = GoldenSamples.Get("modbus-rtu-read-req");
        var badCrc = good1.ToArray();
        badCrc[^1] ^= 0xFF;
        var good2 = GoldenSamples.Get("modbus-rtu-exception");

        var listener = new TcpListener(IPAddress.Loopback, Iec104TestHarness.FreePort());
        listener.Start();
        using var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port);
        using var server = await listener.AcceptTcpClientAsync();
        listener.Stop();

        var writer = server.GetStream();
        var sender = Task.Run(async () =>
        {
            await writer.WriteAsync(good1);
            await writer.FlushAsync();
            await Task.Delay(60); // 3.5 字符静默判帧
            await writer.WriteAsync(badCrc);
            await writer.FlushAsync();
            await Task.Delay(60);
            await writer.WriteAsync(good2);
            await writer.FlushAsync();
        });

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var first = await RtuLink.ReadFrameAsync(client.GetStream(), cts.Token);
        var second = await RtuLink.ReadFrameAsync(client.GetStream(), cts.Token);
        await sender;
        Assert.Equal(good1, first);
        Assert.Equal(good2, second);
    }

    private static async Task<LinkObserver> WaitForObserverAsync(Iec104TestHarness h)
    {
        await WaitHelper.AssertUntilAsync(() => h.AcceptedLinks.Count == 1, "应接受连接");
        return new LinkObserver(h.AcceptedLinks.Single());
    }
}
