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
            if ((c[2] & 0x01) != 0) return null; // I 帧 N(R) 最低位必须为 0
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
/// 单条 104 TCP 链路：负责 APDU 流式切帧、I/S/U 帧收发、序号校验、k/w 流控与 send 缓存。
/// 严格语义（IEC 60870-5-104）：
/// - 未激活（STARTDT 未确认）时不发送也不接收 I 帧，发送请求进入有界待发缓存；
/// - 发送方未确认 I 帧达到 k 时停止取新帧，确认推进后自动续发；待发缓存超出上限时丢弃最旧帧；
/// - 接收方：Ns 等于期望值则交付；Ns 为已接收过的旧序号视为重复帧，丢弃并重发 S 确认；
///   Ns 跳跃/越界、或确认号 N(R) 不在 [V(A), V(S)] 区间内（确认未发送帧或回退确认）视为协议错误，关闭链路；
/// - t1 为发送 I 帧后等待确认、或发出 TESTFR ACT 后等待 TESTFR CON 的超时，超时关闭链路（不重传）；
/// - t2 为收到 I 帧后延迟确认的上限，t3 为链路空闲发送 TESTFR ACT 的周期。
/// </summary>
public sealed class Iec104Link : IDisposable
{
    private const int SeqMod = 32768;

    private readonly TcpClient _client;
    private readonly Stream _stream;
    private readonly Iec104ApciParameters _par;
    private readonly IecAppParameters _app;
    private readonly List<byte> _rx = [];
    private readonly List<(int Seq, byte[] Frame, long SentTicks)> _unconfirmed = [];
    private readonly Queue<byte[]> _pending = new();
    private readonly object _sendGate = new();
    private readonly object _writeGate = new();
    private readonly object _lifeGate = new();
    private CancellationTokenSource _cts = new();
    private Task? _receiveTask;
    private Task? _timerTask;
    private int _sendSeq;
    private int _recvSeq;
    private int _ackedSeq;
    private int _lastAckSent;
    private bool _active;
    private bool _disposed;
    private bool _pendingFullNotified;
    private long _lastReceiveTicks = DateTime.UtcNow.Ticks;
    private long _lastIFrameTicks = DateTime.UtcNow.Ticks;
    private long _testFrSentTicks;

    public event Action<byte[]>? RawReceived;
    public event Action<byte[]>? RawSent;
    public event Action<Iec104Frame, IecAsdu?>? AsduReceived;
    public event Action<string>? Notice;
    public event Action? Activated;
    public event Action? Closed;

    /// <summary>发送方最大未确认 I 帧数 k（参数非法时钳制到 1..32767）。</summary>
    public int K { get; }

    /// <summary>接收方最迟确认窗口 w（不超过 k）。</summary>
    public int W { get; }

    /// <summary>等待发送的 ASDU 条数（未激活或 k 窗口已满时缓存）。</summary>
    public int PendingCount { get { lock (_sendGate) return _pending.Count; } }

    /// <summary>已发送但尚未确认的 I 帧数。</summary>
    public int UnconfirmedCount { get { lock (_sendGate) return _unconfirmed.Count; } }

    /// <summary>待发缓存上限，超出后丢弃最旧帧。</summary>
    public int MaxPending { get; set; } = 256;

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
        K = Math.Clamp(par.K, 1, SeqMod - 1);
        W = Math.Clamp(par.W, 1, K);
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

    /// <summary>
    /// 发送 ASDU（I 帧）。链路未激活或未确认帧已达 k 时进入有界待发缓存，
    /// 激活或收到确认后由发送逻辑自动续发。
    /// </summary>
    public void SendAsdu(IecAsdu asdu)
    {
        var bytes = asdu.Encode(_app);
        if (bytes.Length > 249)
        {
            Notice?.Invoke($"ASDU 过长（{bytes.Length} 字节 > 249），已丢弃");
            return;
        }
        lock (_sendGate)
        {
            if (_disposed) return;
            if (!_active)
            {
                EnqueuePendingLocked(bytes);
                return;
            }
            if (_unconfirmed.Count >= K)
            {
                EnqueuePendingLocked(bytes);
                return;
            }
            SendDataLocked(bytes);
        }
    }

    private void EnqueuePendingLocked(byte[] asduBytes)
    {
        while (_pending.Count >= Math.Max(1, MaxPending))
        {
            _pending.Dequeue();
            if (!_pendingFullNotified)
            {
                _pendingFullNotified = true;
                Notice?.Invoke($"发送缓存已满（{MaxPending} 条），丢弃最旧的待发 ASDU");
            }
        }
        _pending.Enqueue(asduBytes);
    }

    private void SendDataLocked(byte[] asduBytes)
    {
        var frame = Iec104Frame.Data(_sendSeq, _recvSeq, asduBytes);
        var raw = frame.Encode();
        int seq = _sendSeq;
        _sendSeq = (_sendSeq + 1) % SeqMod;
        _unconfirmed.Add((seq, raw, DateTime.UtcNow.Ticks));
        SendRaw(raw);
    }

    /// <summary>确认推进或链路激活后，按 k 窗口余量续发缓存中的 ASDU（调用方须持有 _sendGate）。</summary>
    private void FlushPendingLocked()
    {
        if (!_active || _disposed) return;
        while (_unconfirmed.Count < K && _pending.Count > 0)
        {
            _pendingFullNotified = false;
            SendDataLocked(_pending.Dequeue());
        }
    }

    private void SendFrame(Iec104Frame frame) => SendRaw(frame.Encode());

    private void SendRaw(byte[] raw)
    {
        if (_disposed) return;
        try
        {
            lock (_writeGate)
            {
                if (_disposed) return;
                _stream.Write(raw, 0, raw.Length);
                _stream.Flush();
            }
            RawSent?.Invoke(raw);
        }
        catch (Exception ex)
        {
            Notice?.Invoke($"发送失败：{ex.Message}");
            CloseCore();
        }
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
            if (_disposed) return;
            byte[] frame;
            Iec104Frame? parsed;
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
                parsed = Iec104Frame.Decode(frame);
                if (parsed is null)
                {
                    // 伪 0x68 起始：只丢弃首字节重新同步，避免吞掉紧随其后的合法帧
                    _rx.RemoveAt(0);
                    RawReceived?.Invoke(frame);
                    Notice?.Invoke("非法 APCI 控制域，丢弃帧");
                    continue;
                }
                _rx.RemoveRange(0, total);
            }
            RawReceived?.Invoke(frame);
            HandleFrame(parsed);
        }
    }

    private void HandleFrame(Iec104Frame frame)
    {
        switch (frame.Kind)
        {
            case Iec104FrameKind.I:
                HandleIFrame(frame);
                break;
            case Iec104FrameKind.S:
                if (!_active)
                {
                    Notice?.Invoke("链路未激活，忽略 S 帧");
                    break;
                }
                if (!TryApplyAck(frame.RecvSeq, out var ackError))
                {
                    ProtocolError(ackError);
                }
                break;
            case Iec104FrameKind.U:
                HandleUFrame(frame.UFunction);
                break;
        }
    }

    private void HandleIFrame(Iec104Frame frame)
    {
        if (!_active)
        {
            Notice?.Invoke("链路未激活，忽略 I 帧");
            return;
        }

        int expected = _recvSeq;
        if (frame.SendSeq != expected)
        {
            // 已接收过的旧序号（落在接收窗口 k 之内）：判定为重复帧，丢弃且不交付，重新发送当前 V(R) 确认；
            // 超前（缺口）或倒退超过 k 的序号视为严重序号错误
            int back = Distance(expected, frame.SendSeq);
            if (back > 0 && back <= K)
            {
                Notice?.Invoke($"重复 I 帧 Ns={frame.SendSeq}（期望 {expected}），已丢弃并重发 S 确认");
                SendAck();
                return;
            }
            ProtocolError($"I 帧序号错误：期望 {expected}，收到 {frame.SendSeq}，按规范关闭链路");
            return;
        }

        // 先校验 N(R)，确认号非法则整帧不交付并断链
        if (!TryApplyAck(frame.RecvSeq, out var ackError))
        {
            ProtocolError(ackError);
            return;
        }

        _recvSeq = (frame.SendSeq + 1) % SeqMod;
        _lastIFrameTicks = DateTime.UtcNow.Ticks;
        var asdu = IecAsdu.Decode(frame.Asdu, _app);
        AsduReceived?.Invoke(frame, asdu);
        if (Distance(_recvSeq, _lastAckSent) >= W)
            SendAck();
    }

    /// <summary>
    /// 处理对端确认号 N(R)：必须位于 [V(A), V(S)]（模 32768 语义）。
    /// 越界（确认尚未发送的帧）或回退（小于当前 V(A)）均判定为协议错误。
    /// </summary>
    private bool TryApplyAck(int nr, out string error)
    {
        error = string.Empty;
        lock (_sendGate)
        {
            int outstanding = Distance(_sendSeq, _ackedSeq);
            int advance = Distance(nr, _ackedSeq);
            if (advance > outstanding)
            {
                error = $"确认序号非法：N(R)={nr}，当前 V(A)={_ackedSeq}，V(S)={_sendSeq}，按规范关闭链路";
                return false;
            }
            if (advance == 0) return true;
            _unconfirmed.RemoveAll(e => IsBefore(e.Seq, nr));
            _ackedSeq = nr;
            FlushPendingLocked();
            return true;
        }
    }

    private void ProtocolError(string message)
    {
        Notice?.Invoke(message);
        CloseCore();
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
                _testFrSentTicks = 0;
                SendControl(Iec104Frame.TestFrCon);
                break;
            case Iec104Frame.TestFrCon:
                _testFrSentTicks = 0;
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
        lock (_sendGate) FlushPendingLocked();
    }

    public void SendAck()
    {
        lock (_sendGate)
        {
            if (_disposed) return;
            SendFrame(Iec104Frame.Ack(_recvSeq));
            _lastAckSent = _recvSeq;
        }
    }

    private async Task TimerLoopAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(200));
        try
        {
            while (await timer.WaitForNextTickAsync(_cts.Token))
            {
                if (_disposed) break;
                long now = DateTime.UtcNow.Ticks;
                var t1 = TimeSpan.FromSeconds(Math.Max(1, _par.T1));
                var t2 = TimeSpan.FromSeconds(Math.Max(1, _par.T2));
                var t3 = TimeSpan.FromSeconds(Math.Max(1, _par.T3));

                // t1：最早一条未确认 I 帧超时（或 TESTFR ACT 等不到 CON）→ 关闭链路，不重传
                string? timeoutReason = null;
                lock (_sendGate)
                {
                    if (_unconfirmed.Count > 0 && TimeSpan.FromTicks(now - _unconfirmed[0].SentTicks) >= t1)
                        timeoutReason = $"t1 超时（Ns={_unconfirmed[0].Seq} 未收到确认）";
                }
                if (timeoutReason is null && _testFrSentTicks != 0 &&
                    TimeSpan.FromTicks(now - _testFrSentTicks) >= t1)
                    timeoutReason = "t1 超时（未收到 TESTFR CON）";
                if (timeoutReason is not null)
                {
                    Notice?.Invoke($"链路异常：{timeoutReason}，关闭连接");
                    CloseCore();
                    break;
                }

                // t2：收到 I 帧后超过 t2 仍未确认则补发 S 帧
                if (_active && Distance(_recvSeq, _lastAckSent) > 0 &&
                    TimeSpan.FromTicks(now - _lastIFrameTicks) >= t2)
                    SendAck();

                // t3：链路空闲且无未确认帧时发送 TESTFR ACT（等待 CON 期间不重复发送）
                if (_active && _testFrSentTicks == 0 &&
                    TimeSpan.FromTicks(now - _lastReceiveTicks) >= t3)
                {
                    lock (_sendGate)
                    {
                        if (_unconfirmed.Count == 0)
                        {
                            _testFrSentTicks = now;
                            SendControl(Iec104Frame.TestFrAct);
                        }
                    }
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private static int Distance(int next, int last)
    {
        int d = (next - last) % SeqMod;
        return d < 0 ? d + SeqMod : d;
    }

    private static bool IsBefore(int seq, int ack) => Distance(ack, seq) > 0;

    private void CloseCore()
    {
        lock (_lifeGate)
        {
            if (_disposed) return;
            _disposed = true;
        }
        _active = false;
        try { _cts.Cancel(); } catch { }
        try { _stream.Dispose(); } catch { }
        try { _client.Dispose(); } catch { }
        int dropped;
        lock (_sendGate)
        {
            dropped = _pending.Count;
            _pending.Clear();
            _unconfirmed.Clear();
        }
        if (dropped > 0) Notice?.Invoke($"链路关闭，丢弃 {dropped} 条待发 ASDU");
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
        List<Iec104Link> clients;
        lock (_clients)
        {
            clients = [.. _clients];
            _clients.Clear();
        }
        foreach (var c in clients) c.Dispose();
    }
}
