using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Dlt;
using ThingsSimulator.Protocols.IEC60870;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.Protocols;

/// <summary>会话级策略测试：698 主从端到端、重复请求去重与重连；104 命令去重与主站重连恢复。</summary>
public class SessionPolicyTests
{
    private static Dlt698Config Master698(int port, bool autoPoll = false, int reconnectDelayMs = 150) => new()
    {
        Protocol = ProtocolKind.Dlt698_45,
        Role = StationRole.Master,
        Transport = TransportMode.Tcp,
        Host = "127.0.0.1",
        Port = port,
        ClientAddress = "01",
        LogicAddress = "02",
        AutoPoll = autoPoll,
        PollIntervalMs = 200,
        ResponseTimeoutMs = 400,
        AutoReconnect = true,
        ReconnectDelayMs = reconnectDelayMs,
        SimEnabled = false,
        TickMs = 10000
    };

    private static Dlt698Config Slave698(int port) => new()
    {
        Protocol = ProtocolKind.Dlt698_45,
        Role = StationRole.Slave,
        Transport = TransportMode.Tcp,
        LocalAddress = "127.0.0.1",
        Port = port,
        ClientAddress = "01",
        LogicAddress = "02",
        SimEnabled = false,
        TickMs = 10000
    };

    [Fact]
    public async Task Dlt698_MasterReadsWritesAndSyncsTime_OverStandardFrames()
    {
        int port = Iec104TestHarness.FreePort();
        using var slave = new Dlt698SlaveSession(Slave698(port));
        using var master = new Dlt698MasterSession(Master698(port));
        var commands = new ConcurrentQueue<CommandReceived>();
        slave.CommandReceived += (_, c) => commands.Enqueue(c);
        await slave.StartAsync();
        await master.StartAsync();
        await WaitHelper.AssertUntilAsync(() => master.IsLinkUp, "698 主站应连接成功");

        await master.ReadObjectAsync(0x2000);
        await WaitHelper.AssertUntilAsync(
            () => master.Points.FirstOrDefault(p => p.IoA == 0x2000)?.Value == "220.5",
            "GET-Response 应把标准电压对象（OI=2000）220.5 V 写回主站点表");

        await master.WriteObjectAsync(0x2000, "221.5");
        await WaitHelper.AssertUntilAsync(
            () => slave.Points.FirstOrDefault(p => p.IoA == 0x2000)?.Value == "221.5",
            "SET-Request 应把 221.5 写入从站");
        await WaitHelper.AssertUntilAsync(() => commands.Any(c => c.Kind == "写对象"), "从站应产生写对象命令事件");

        await master.SyncTimeAsync();
        await WaitHelper.AssertUntilAsync(() => commands.Any(c => c.Kind == "对时"), "从站应产生对时命令事件");
    }

    [Fact]
    public async Task Dlt698_DuplicateRequest_ReplaysCachedResponseWithoutReexecuting()
    {
        int port = Iec104TestHarness.FreePort();
        using var slave = new Dlt698SlaveSession(Slave698(port));
        int writes = 0;
        slave.CommandReceived += (_, c) => { if (c.Kind == "写对象") Interlocked.Increment(ref writes); };
        await slave.StartAsync();

        using var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", port);
        var stream = client.GetStream();
        var oad = Dlt698Framing.BuildOad(0x2000);
        var data = Dlt698Framing.EncodeValue(0x2000, "222.2");
        var request = Dlt698Framing.BuildRequest("02", 0x01, Dlt698Service.SetRequest, 0x21, oad, data);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await stream.WriteAsync(request, cts.Token);
        await stream.FlushAsync(cts.Token);
        var first = await Dlt698Link.ReadFrameAsync(stream, cts.Token);
        Assert.NotNull(first);
        Assert.Equal((byte)0x86, first.Service);
        Assert.Equal((byte)0x21, first.Piid);
        Assert.True(first.Success);

        // 主站未收到应答时以相同 PIID 重发同一请求：从站命中缓存，只回放应答不重复执行
        await stream.WriteAsync(request, cts.Token);
        await stream.FlushAsync(cts.Token);
        var second = await Dlt698Link.ReadFrameAsync(stream, cts.Token);
        Assert.NotNull(second);
        Assert.Equal(first.Raw, second.Raw);
        Assert.Equal(1, Volatile.Read(ref writes));
        await WaitHelper.AssertUntilAsync(
            () => slave.Points.FirstOrDefault(p => p.IoA == 0x2000)?.Value == "222.2",
            "从站点位应被写入一次");
    }

    [Fact]
    public async Task Dlt698_Master_ReconnectsAfterSlaveRestart_AndResumesPolling()
    {
        int port = Iec104TestHarness.FreePort();
        using var slave1 = new Dlt698SlaveSession(Slave698(port));
        using var master = new Dlt698MasterSession(Master698(port, autoPoll: true));
        var notices = new ConcurrentQueue<string>();
        master.Notification += (_, text) => notices.Enqueue(text);
        await slave1.StartAsync();
        await master.StartAsync();
        await WaitHelper.AssertUntilAsync(() => master.IsLinkUp, "首次连接应成功");

        await slave1.StopAsync();
        await WaitHelper.AssertUntilAsync(() => !master.IsLinkUp,
            "从站停止后主站应通过读失败感知断线并进入重连", 4000);
        await WaitHelper.AssertUntilAsync(() => notices.Any(n => n.Contains("重连")),
            "应记录重连退避日志");

        int successBefore = notices.Count(n => n.Contains("成功"));
        using var slave2 = new Dlt698SlaveSession(Slave698(port));
        await slave2.StartAsync();
        await WaitHelper.AssertUntilAsync(() => master.IsLinkUp, "从站恢复后主站应自动重连", 5000);
        await WaitHelper.AssertUntilAsync(() => notices.Count(n => n.Contains("成功")) > successBefore,
            "重连后周期轮询应恢复并成功收到应答", 5000);
    }

    [Fact]
    public async Task Iec104SlaveSession_DuplicateCommand_ExecutedOnceButAckedTwice()
    {
        int port = Iec104TestHarness.FreePort();
        var cfg = new Iec60870Config
        {
            Protocol = ProtocolKind.Iec60870_104,
            Role = StationRole.Slave,
            LocalAddress = "127.0.0.1",
            Port = port,
            SimEnabled = false,
            SendEndOfInit = false,
            CommonAddress = 1,
            SizeOfCa = 2,
            SizeOfIoa = 3,
            K = 12,
            W = 8,
            T1 = 5,
            T2 = 5,
            T3 = 10
        };
        using var slave = new Iec104SlaveSession(cfg);
        var commands = new ConcurrentQueue<CommandReceived>();
        slave.CommandReceived += (_, c) => commands.Enqueue(c);
        var notices = new ConcurrentQueue<string>();
        slave.Notification += (_, text) => notices.Enqueue(text);
        await slave.StartAsync();
        await WaitHelper.AssertUntilAsync(() => slave.State == LinkState.Online, "104 从站应开始监听");

        using var raw = new TcpClient();
        await raw.ConnectAsync("127.0.0.1", port);
        var stream = raw.GetStream();
        await Iec104TestHarness.ActivateRawAsync(stream);

        int ioa = slave.Points.First(p => p.Kind == PointKind.Boolean).IoA;
        var app = new IecAppParameters(2, 3, 1);
        var asdu = new IecAsdu(IecTypeId.C_SC_NA_1, IecCot.ACTIVATION, app, 1, 0);
        asdu.Add(ioa, IecElements.Single(true));
        var pdu = asdu.Encode(app);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await stream.WriteAsync(Iec104Frame.Data(0, 0, pdu).Encode(), cts.Token);
        await stream.WriteAsync(Iec104Frame.Data(1, 0, pdu).Encode(), cts.Token);
        await stream.FlushAsync(cts.Token);

        var ack1 = await Iec104TestHarness.ReadFrameAsync(stream, cts.Token);
        var ack2 = await Iec104TestHarness.ReadFrameAsync(stream, cts.Token);
        Assert.NotNull(ack1);
        Assert.NotNull(ack2);
        Assert.Equal(Iec104FrameKind.I, ack1.Kind);
        Assert.Equal(Iec104FrameKind.I, ack2.Kind);
        Assert.Equal(1, commands.Count(c => c.IoA == ioa)); // 第二次相同命令被去重
        await WaitHelper.AssertUntilAsync(() => notices.Any(n => n.Contains("去重")), "应记录命令去重日志");
    }

    [Fact]
    public async Task Iec104MasterSession_ReconnectsAfterServerCloses_AndReactivates()
    {
        int port = Iec104TestHarness.FreePort();
        var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        using var serverCts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        int accepts = 0;
        var serverTask = Task.Run(async () =>
        {
            try
            {
                for (int i = 0; i < 2; i++)
                {
                    using var client = await listener.AcceptTcpClientAsync(serverCts.Token);
                    Interlocked.Increment(ref accepts);
                    var stream = client.GetStream();
                    while (true)
                    {
                        var frame = await Iec104TestHarness.ReadFrameAsync(stream, serverCts.Token);
                        if (frame is null) break;
                        if (frame.Kind == Iec104FrameKind.U && frame.UFunction == Iec104Frame.StartDtAct)
                        {
                            await stream.WriteAsync(Iec104Frame.Control(Iec104Frame.StartDtCon).Encode(), serverCts.Token);
                            await stream.FlushAsync(serverCts.Token);
                            break;
                        }
                    }
                    if (i == 0)
                    {
                        await Task.Delay(80, serverCts.Token);
                        // 第一连接断开 → 主站应按退避自动重连
                    }
                    else
                    {
                        try { await Task.Delay(1500, serverCts.Token); } catch (OperationCanceledException) { }
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
        });

        var cfg = new Iec60870Config
        {
            Protocol = ProtocolKind.Iec60870_104,
            Role = StationRole.Master,
            Host = "127.0.0.1",
            Port = port,
            AutoInterrogation = false,
            AutoReconnect = true,
            ReconnectDelayMs = 150,
            T0 = 2,
            T1 = 3,
            T2 = 2,
            T3 = 5,
            SimEnabled = false
        };
        using var master = new Iec104MasterSession(cfg);
        var notices = new ConcurrentQueue<string>();
        int online = 0;
        master.Notification += (_, text) => notices.Enqueue(text);
        master.StateChanged += (_, state) => { if (state == LinkState.Online) Interlocked.Increment(ref online); };

        await master.StartAsync();
        await WaitHelper.AssertUntilAsync(() => Volatile.Read(ref online) >= 1, "首次连接应激活", 4000);
        await WaitHelper.AssertUntilAsync(() => Volatile.Read(ref accepts) >= 2 && Volatile.Read(ref online) >= 2,
            "服务端断开后主站应自动重连并再次激活", 6000);
        Assert.Contains(notices, n => n.Contains("重连"));
        Assert.Equal(LinkState.Online, master.State);

        await master.StopAsync();
        listener.Stop();
        try { await serverTask; } catch { /* ignore */ }
    }
}
