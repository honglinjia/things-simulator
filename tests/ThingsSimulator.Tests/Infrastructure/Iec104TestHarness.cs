using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using ThingsSimulator.Protocols.IEC60870;
using Xunit;

namespace ThingsSimulator.Tests.Infrastructure;

/// <summary>104 真实 TCP 回环测试夹具：记录原始帧、解析帧、通知与状态事件。</summary>
public sealed class Iec104TestHarness : IAsyncDisposable
{
    public static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    public Iec104ApciParameters Apci { get; }
    public IecAppParameters App { get; } = new();
    public Iec104Server Server { get; }
    public int Port { get; }
    public ConcurrentQueue<byte[]> ServerRawSent { get; } = new();
    public ConcurrentQueue<byte[]> ServerRawReceived { get; } = new();
    public ConcurrentQueue<string> ServerNotices { get; } = new();
    public ConcurrentQueue<Iec104Frame> ServerFrames { get; } = new();
    public ConcurrentQueue<Iec104Link> AcceptedLinks { get; } = new();

    public Iec104TestHarness(int t1 = 1, int t2 = 1, int t3 = 2, int k = 12, int w = 8)
    {
        Apci = new Iec104ApciParameters(T0: 3, T1: t1, T2: t2, T3: t3, K: k, W: w);
        Port = FreePort();
        Server = new Iec104Server(IPAddress.Loopback, Port, Apci, App);
        Server.Notice += s => ServerNotices.Enqueue(s);
        Server.ClientConnected += link =>
        {
            AcceptedLinks.Enqueue(link);
            link.RawSent += b => ServerRawSent.Enqueue(b.ToArray());
            link.RawReceived += b => ServerRawReceived.Enqueue(b.ToArray());
            link.AsduReceived += (frame, _) => ServerFrames.Enqueue(frame);
        };
        Server.Start();
    }

    public Task<Iec104Link> ConnectAsync() => Iec104Link.ConnectAsync("127.0.0.1", Port, Apci, App);

    public async Task<TcpClient> ConnectRawAsync()
    {
        var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", Port);
        return client;
    }

    public static IecAsdu MakeAsdu(int ioa = 1, byte value = 1)
    {
        var asdu = new IecAsdu(IecTypeId.M_SP_NA_1, IecCot.SPONTANEOUS, new IecAppParameters(), 1);
        asdu.Add(ioa, [value]);
        return asdu;
    }

    public static async Task<Iec104Frame?> ReadFrameAsync(Stream stream, CancellationToken token = default)
    {
        var head = new byte[2];
        try { await stream.ReadExactlyAsync(head, token); }
        catch (EndOfStreamException) { return null; }
        var body = new byte[head[1]];
        try { await stream.ReadExactlyAsync(body, token); }
        catch (EndOfStreamException) { return null; }
        byte[] raw = [head[0], head[1], .. body];
        return Iec104Frame.Decode(raw);
    }

    public static async Task ActivateRawAsync(Stream stream, CancellationToken token = default)
    {
        await stream.WriteAsync(GoldenSamples.Get("104-start-dt-act"), token);
        await stream.FlushAsync(token);
        var con = await ReadFrameAsync(stream, token);
        Assert.NotNull(con);
        Assert.Equal(Iec104FrameKind.U, con.Kind);
        Assert.Equal(Iec104Frame.StartDtCon, con.UFunction);
    }

    public static async Task<int> CountFramesAsync(ConcurrentQueue<byte[]> queue, Func<byte[], bool> predicate, int expected, int timeoutMs = 3000)
    {
        await WaitHelper.UntilAsync(() => queue.Count(q => predicate(q)) >= expected, timeoutMs);
        return queue.Count(predicate);
    }

    public async ValueTask DisposeAsync()
    {
        Server.Dispose();
        foreach (var link in AcceptedLinks) link.Dispose();
        await Task.CompletedTask;
    }
}

/// <summary>客户端链路观测器，线程安全收集事件。</summary>
public sealed class LinkObserver : IDisposable
{
    public ConcurrentQueue<byte[]> Sent { get; } = new();
    public ConcurrentQueue<byte[]> Received { get; } = new();
    public ConcurrentQueue<Iec104Frame> Frames { get; } = new();
    public ConcurrentQueue<IecAsdu?> Asdus { get; } = new();
    public ConcurrentQueue<string> Notices { get; } = new();
    public int ActivatedCount;
    public int ClosedCount;

    public LinkObserver(Iec104Link link)
    {
        link.RawSent += b => Sent.Enqueue(b.ToArray());
        link.RawReceived += b => Received.Enqueue(b.ToArray());
        link.AsduReceived += (f, a) => { Frames.Enqueue(f); Asdus.Enqueue(a); };
        link.Notice += s => Notices.Enqueue(s);
        link.Activated += () => Interlocked.Increment(ref ActivatedCount);
        link.Closed += () => Interlocked.Increment(ref ClosedCount);
    }

    public void Dispose() { }
}
