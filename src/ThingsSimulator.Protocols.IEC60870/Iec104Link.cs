using System.Net;
using System.Net.Sockets;

namespace ThingsSimulator.Protocols.IEC60870;

public enum Iec104FrameKind { I, S, U }

/// <summary>APCI 帧：I（带序号的数据帧）/ S（确认帧）/ U（控制帧）。</summary>
public sealed record Iec104Frame(Iec104FrameKind Kind, int SendSeq, int RecvSeq, byte UFunction, byte[] Asdu)
{
    public const byte StartDtAct = 0x07;
    public const byte StartDtCon = 0x0B;
    public const byte StopDtAct = 0x13;
    public const byte StopDtCon = 0x17;
    public const byte TestFrAct = 0x43;
    public const byte TestFrCon = 0x83;

    public static Iec104Frame Data(int sendSeq, int recvSeq, byte[] asdu) =>
        new(Iec104FrameKind.I, sendSeq, recvSeq, 0, asdu);

    public static Iec104Frame Ack(int recvSeq) =>
        new(Iec104FrameKind.S, 0, recvSeq, 0, []);

    public static Iec104Frame Control(byte function) =>
        new(Iec104FrameKind.U, 0, 0, function, []);

    /// <summary>序列化为完整 APDU（含 68 头、长度、4 字节控制域）。</summary>
    public byte[] Encode()
    {
        var ctrl = new byte[4];
        switch (Kind)
        {
            case Iec104FrameKind.I:
                ctrl[0] = (byte)((SendSeq << 1) & 0xFF);
                ctrl[1] = (byte)((SendSeq >> 7) & 0xFF);
                ctrl[2] = (byte)((RecvSeq << 1) & 0xFF);
                ctrl[3] = (byte)((RecvSeq >> 7) & 0xFF);
                break;
            case Iec104FrameKind.S:
                ctrl[0] = 0x01;
                ctrl[1] = 0x00;
                ctrl[2] = (byte)((RecvSeq << 1) & 0xFF);
                ctrl[3] = (byte)((RecvSeq >> 7) & 0xFF);
                break;
            default:
                // U 帧控制域 = 功能码 + 3 个 0（如 STARTDT ACT = 07 00 00 00）
                ctrl[0] = UFunction;
                ctrl[1] = 0;
                ctrl[2] = 0;
                ctrl[3] = 0;
                break;
        }
        // APDU = 68 | Length(1B) | 控制域(4B) | ASDU；Length = 4 + ASDU 字节数。
        int length = 4 + Asdu.Length;
        var frame = new byte[2 + length];
        frame[0] = 0x68;
        frame[1] = (byte)length;
        ctrl.CopyTo(frame, 2);
        Asdu.CopyTo(frame, 6);
        return frame;
    }

    /// <summary>从完整帧解析；返回 null 表示控制域非法。</summary>
    public static Iec104Frame? Decode(byte[] frame)
    {
        if (frame.Length < 6 || frame[0] != 0x68) return null;
        var c = frame.AsSpan(2, 4);
        // I 帧控制域首字节最低位恒为 0；S/U 帧首字节最低位恒为 1。
        if ((c[0] & 0x01) == 0)
        {
            int ns = (c[0] >> 1) | (c[1] << 7);
            int nr = (c[2] >> 1) | (c[3] << 7);
            return Data(ns, nr, frame.AsSpan(6).ToArray());
        }
        if (c[0] == 0x01 && c[1] == 0x00)
            return Ack((c[2] >> 1) | (c[3] << 7));
        if (c[1] == 0x00 && c[2] == 0x00 && c[3] == 0x00)
            return Control(c[0]);
        return null;
    }
}

/// <summary>APCI 参数（t0–t3、k/w）。秒。默认符合 IEC 60870-5-104。</summary>
public sealed record Iec104ApciParameters(int T0 = 30, int T1 = 15, int T2 = 10,
    int T3 = 20, int K = 12, int W = 8);

/// <summary>
/// 单条 104 TCP 链路：负责 APDU 流式切帧、I/S/U 帧收发、序号窗口与握手。
/// 通过事件把 ASDU、原始帧、链路状态交给会话层，会话层无需知道协议字节细节。
/// </summary>
public sealed class Iec104Link : IDisposable
{
    private readonly TcpClient _client;
    private readonly Stream _stream;
    private readonly Iec104ApciParameters _par;
    private readonly IecAppParameters _app;
    private readonly List<byte> _rx = [];
    private readonly List<(int Seq, byte[] Frame, long SentTicks)> _unconfirmed = [];
    private readonly object _sendGate = new();
    private CancellationTokenSource _cts = new();
    private Task? _receiveTask;
    private Task? _timerTask;
    private int _sendSeq;
    private int _recvSeq;
    private int _ackedSeq;
    private int _lastAckSent;
    private bool _active;
    private bool _disposed;
    private long _lastReceiveTicks = DateTime.UtcNow.Ticks;

    public event Action<byte[]>? RawReceived;
    public event Action<byte[]>? RawSent;
    public event Action<Iec104Frame, IecAsdu?>? AsduReceived;
    public event Action<string>? Notice;
    public event Action? Activated;
    public event Action? Closed;

    public bool IsActive => _active;
    public bool IsConnected => !_disposed && _client.Connected;
    public string Peer { get; }

    private Iec104Link(TcpClient client, Iec104ApciParameters par, IecAppParameters app, string peer)
    {
        _client = client;
        _stream = client.GetStream();
        _par = par;
        _app = app;
        Peer = peer;
    }

    /// <summary>主站主动连接。</summary>
    public static async Task<Iec104Link> ConnectAsync(string host, int port,
        Iec104ApciParameters par, IecAppParameters app)
    {
        var client = new TcpClient();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Max(1, par.T0)));
        await client.ConnectAsync(host, port, cts.Token);
        var link = new Iec104Link(client, par, app, $"{host}:{port}");
        link.Start();
        return link;
    }

    /// <summary>从站接受连接（不主动发 STARTDT）。</summary>
    public static Iec104Link Accept(TcpClient client, Iec104ApciParameters par, IecAppParameters app)
    {
        var link = new Iec104Link(client, par, app,
            client.Client.RemoteEndPoint?.ToString() ?? "unknown");
        link.Start();
        return link;
    }

    private void Start()
    {
        _receiveTask = Task.Run(ReceiveLoopAsync);
        _timerTask = Task.Run(TimerLoopAsync);
    }

    public void SendControl(byte function) => SendFrame(Iec104Frame.Control(function));

    /// <summary>发送 ASDU（I 帧）；超过 k 个未确认帧时由定时逻辑处理，此处仍发送。</summary>
    public void SendAsdu(IecAsdu asdu)
    {
        var bytes = asdu.Encode(_app);
        lock (_sendGate)
        {
            var frame = Iec104Frame.Data(_sendSeq++, _recvSeq, bytes);
            var raw = frame.Encode();
            _unconfirmed.Add((frame.SendSeq, raw, DateTime.UtcNow.Ticks));
            SendRaw(raw);
        }
    }

    private void SendFrame(Iec104Frame frame) => SendRaw(frame.Encode());

    private void SendRaw(byte[] raw)
    {
        if (_disposed) return;
        try
        {
            _stream.Write(raw, 0, raw.Length);
            _stream.Flush();
            RawSent?.Invoke(raw);
        }
        catch (Exception ex) { Notice?.Invoke($"发送失败：{ex.Message}"); }
    }

    private async Task ReceiveLoopAsync()
    {
        var buffer = new byte[4096];
        try
        {
            while (!_disposed)
            {
                int n = await _stream.ReadAsync(buffer, _cts.Token);
                if (n <= 0) break;
                _lastReceiveTicks = DateTime.UtcNow.Ticks;
                lock (_rx) _rx.AddRange(buffer.AsSpan(0, n).ToArray());
                DrainFrames();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Notice?.Invoke($"接收失败：{ex.Message}"); }
        finally { CloseCore(); }
    }

    private void DrainFrames()
    {
        while (true)
        {
            byte[] frame;
            lock (_rx)
            {
                int start = _rx.IndexOf((byte)0x68);
                if (start < 0) { _rx.Clear(); return; }
                if (start > 0) _rx.RemoveRange(0, start);
                if (_rx.Count < 6) return;
                int length = _rx[1]; // 104 长度字段仅 1 字节
                if (length < 4 || length > 253) { _rx.RemoveAt(0); continue; }
                int total = length + 2; // 68 + Length + Length 字节所覆盖的内容
                if (_rx.Count < total) return;
                frame = _rx.GetRange(0, total).ToArray();
                _rx.RemoveRange(0, total);
            }
            RawReceived?.Invoke(frame);
            var parsed = Iec104Frame.Decode(frame);
            if (parsed is null) { Notice?.Invoke("非法 APCI 控制域，丢弃帧"); continue; }
            HandleFrame(parsed);
        }
    }

    private void HandleFrame(Iec104Frame frame)
    {
        switch (frame.Kind)
        {
            case Iec104FrameKind.I:
                if (frame.SendSeq != _recvSeq)
                {
                    Notice?.Invoke($"I 帧序号异常：期望 {_recvSeq}，收到 {frame.SendSeq}");
                    // 仅警告不重置，避免演示链路因单次乱序中断；从下一帧继续按序接收。
                }
                _recvSeq = (frame.SendSeq + 1) % 32768;
                lock (_sendGate)
                {
                    _unconfirmed.RemoveAll(e => IsBefore(e.Seq, frame.RecvSeq));
                    _ackedSeq = frame.RecvSeq;
                }
                var asdu = IecAsdu.Decode(frame.Asdu, _app);
                AsduReceived?.Invoke(frame, asdu);
                if (Distance(_recvSeq, _lastAckSent) >= Math.Max(1, _par.W))
                    SendAck();
                break;

            case Iec104FrameKind.S:
                lock (_sendGate)
                {
                    _unconfirmed.RemoveAll(e => IsBefore(e.Seq, frame.RecvSeq));
                    _ackedSeq = frame.RecvSeq;
                }
                break;

            case Iec104FrameKind.U:
                HandleUFrame(frame.UFunction);
                break;
        }
    }

    private void HandleUFrame(byte function)
    {
        switch (function)
        {
            case Iec104Frame.StartDtAct:
                SendControl(Iec104Frame.StartDtCon);
                SetActive();
                break;
            case Iec104Frame.StartDtCon:
                SetActive();
                break;
            case Iec104Frame.StopDtAct:
                SendControl(Iec104Frame.StopDtCon);
                _active = false;
                break;
            case Iec104Frame.StopDtCon:
                _active = false;
                break;
            case Iec104Frame.TestFrAct:
                SendControl(Iec104Frame.TestFrCon);
                break;
            case Iec104Frame.TestFrCon:
                _lastReceiveTicks = DateTime.UtcNow.Ticks;
                break;
        }
    }

    private void SetActive()
    {
        if (_active) return;
        _active = true;
        Notice?.Invoke("STARTDT 已确认，数据传输就绪");
        Activated?.Invoke();
    }

    public void SendAck()
    {
        SendFrame(Iec104Frame.Ack(_recvSeq));
        _lastAckSent = _recvSeq;
    }

    private async Task TimerLoopAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(200));
        try
        {
            while (await timer.WaitForNextTickAsync(_cts.Token))
            {
                if (_disposed) break;
                var now = DateTime.UtcNow.Ticks;
                // t1：按每个未确认 I 帧自身的发送时刻计时，S 帧/TESTFR 不应刷新它。
                // 只重发已超时的帧（最多 k 帧），并重发后更新其时间戳避免风暴。
                var t1 = TimeSpan.FromSeconds(Math.Max(1, _par.T1));
                lock (_sendGate)
                {
                    int retransmitted = 0;
                    for (int idx = 0; idx < _unconfirmed.Count && retransmitted < Math.Max(1, _par.K); idx++)
                    {
                        var e = _unconfirmed[idx];
                        if (TimeSpan.FromTicks(now - e.SentTicks) < t1) continue;
                        SendRaw(e.Frame);
                        _unconfirmed[idx] = (e.Seq, e.Frame, DateTime.UtcNow.Ticks);
                        retransmitted++;
                    }
                }
                // t2：收到 I 帧后超过 t2 未确认则补发 S 帧
                if (Distance(_recvSeq, _lastAckSent) > 0 &&
                    TimeSpan.FromTicks(now - _lastReceiveTicks).TotalSeconds >= Math.Max(1, _par.T2))
                    SendAck();
                // t3：链路空闲时发 TESTFR 保活
                if (Distance(_recvSeq, _lastAckSent) == 0 && _unconfirmed.Count == 0 &&
                    TimeSpan.FromTicks(now - _lastReceiveTicks).TotalSeconds >= Math.Max(1, _par.T3))
                {
                    SendControl(Iec104Frame.TestFrAct);
                    _lastReceiveTicks = now;
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private static int Distance(int next, int last)
    {
        int d = next - last;
        return d >= 0 ? d : d + 32768;
    }

    private static bool IsBefore(int seq, int ack) => Distance(ack, seq) > 0;

    private void CloseCore()
    {
        if (_disposed) return;
        _disposed = true;
        _active = false;
        try { _cts.Cancel(); } catch { }
        try { _stream.Dispose(); } catch { }
        try { _client.Dispose(); } catch { }
        Closed?.Invoke();
    }

    public void Dispose() => CloseCore();
}

/// <summary>104 从站 TCP 服务端：接受多个主站连接，广播 ASDU 到已激活链路。</summary>
public sealed class Iec104Server : IDisposable
{
    private readonly TcpListener _listener;
    private readonly Iec104ApciParameters _par;
    private readonly IecAppParameters _app;
    private readonly List<Iec104Link> _clients = [];
    private CancellationTokenSource _cts = new();
    private bool _disposed;

    public event Action<Iec104Link>? ClientConnected;
    public event Action<string>? Notice;

    public Iec104Server(IPAddress address, int port, Iec104ApciParameters par, IecAppParameters app)
    {
        _listener = new TcpListener(address, port);
        _par = par;
        _app = app;
    }

    public void Start()
    {
        _listener.Start();
        _ = Task.Run(AcceptLoopAsync);
    }

    private async Task AcceptLoopAsync()
    {
        try
        {
            while (!_disposed)
            {
                var client = await _listener.AcceptTcpClientAsync(_cts.Token);
                var link = Iec104Link.Accept(client, _par, _app);
                link.Notice += text => Notice?.Invoke(text);
                link.Closed += () => { lock (_clients) _clients.Remove(link); };
                lock (_clients) _clients.Add(link);
                ClientConnected?.Invoke(link);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Notice?.Invoke($"监听失败：{ex.Message}"); }
    }

    public int ActiveCount { get { lock (_clients) return _clients.Count(c => c.IsActive); } }

    /// <summary>向所有已激活主站上送 ASDU。</summary>
    public void Enqueue(IecAsdu asdu)
    {
        List<Iec104Link> targets;
        lock (_clients) targets = _clients.Where(c => c.IsActive).ToList();
        foreach (var link in targets) link.SendAsdu(asdu);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _cts.Cancel(); } catch { }
        try { _listener.Stop(); } catch { }
        lock (_clients)
        {
            foreach (var c in _clients) c.Dispose();
            _clients.Clear();
        }
    }
}
