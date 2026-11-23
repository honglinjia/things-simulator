using System.IO;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;

namespace ThingsSimulator.Protocols.IEC60870;

/// <summary>
/// IEC 60870-5-101 FT1.2 链路层：可变帧（68 L L 68 C A ASDU CS 16）、
/// 固定帧（10 C A CS 16）、单字符确认（E5）。承载可以是串口或 TCP 虚拟串口。
/// 自研实现，替代 lib60870 的 CS101Master / CS101Slave / 虚拟串口。
/// </summary>
public sealed class Iec101Link : IDisposable
{
    private readonly Stream _stream;
    private readonly IecAppParameters _app;
    private readonly int _addressLength;
    private readonly int _ownAddress;
    private readonly bool _singleCharAck;
    private readonly List<byte> _rx = [];
    private readonly Queue<IecAsdu> _class1Queue = new();
    private readonly object _sendGate = new();
    private CancellationTokenSource _cts = new();
    private Task? _receiveTask;
    private bool _disposed;
    private readonly bool _primary; // true=主站(PRM=1)

    public event Action<byte[]>? RawReceived;
    public event Action<byte[]>? RawSent;
    public event Action<IecAsdu>? AsduReceived;
    public event Action<string>? Notice;

    public Iec101Link(Stream stream, IecAppParameters app, int addressLength, int ownAddress,
        bool singleCharAck, bool primary)
    {
        _stream = stream;
        _app = app;
        _addressLength = Math.Clamp(addressLength, 0, 2);
        _ownAddress = ownAddress;
        _singleCharAck = singleCharAck;
        _primary = primary;
    }

    public void Start() => _receiveTask = Task.Run(ReceiveLoopAsync);

    /// <summary>发送用户数据（可变帧），C 域 PRM 由本端角色决定。</summary>
    public void SendAsdu(IecAsdu asdu, int destination, bool requireConfirm = false)
    {
        byte c = BuildControl(primary: _primary, function: requireConfirm ? 4 : 3);
        var frame = BuildVariableFrame(c, destination, asdu.Encode(_app));
        SendRaw(frame);
    }

    /// <summary>发送固定确认帧或单字符 E5。</summary>
    public void SendAck(int destination, bool positive = true)
    {
        if (_singleCharAck && positive)
        {
            SendRaw([0xE5]);
            return;
        }
        byte c = BuildControl(primary: false, function: positive ? 0 : 1);
        SendRaw(BuildFixedFrame(c, destination));
    }

    /// <summary>主站非平衡模式请求 2 级数据，从站以用户数据帧应答。</summary>
    public void RequestClass2(int destination)
    {
        byte c = BuildControl(primary: true, function: 10);
        SendRaw(BuildFixedFrame(c, destination));
    }

    public void RequestClass1(int destination)
    {
        byte c = BuildControl(primary: true, function: 11);
        SendRaw(BuildFixedFrame(c, destination));
    }

    public void EnqueueClass1(IecAsdu asdu)
    {
        lock (_class1Queue) _class1Queue.Enqueue(asdu);
    }

    public bool TryDequeueClass1(out IecAsdu? asdu)
    {
        lock (_class1Queue) return _class1Queue.TryDequeue(out asdu);
    }

    private static byte BuildControl(bool primary, int function)
    {
        // D7=DIR(0 主→从), D6=PRM, D5=FCB, D4=FCV, D1..D0=FC
        byte c = (byte)(primary ? 0x40 : 0x00);
        if (primary) c |= 0x20; // FCB 固定置位；简单链路不做 FCB 翻转校验
        return (byte)(c | (function & 0x0F));
    }

    private byte[] BuildVariableFrame(byte c, int address, byte[] asdu)
    {
        var body = new List<byte> { c };
        WriteAddress(body, address);
        body.AddRange(asdu);
        int length = body.Count; // C + 地址 + ASDU（不含 CS）
        var frame = new List<byte> { 0x68, (byte)length, (byte)length, 0x68 };
        frame.AddRange(body);
        frame.Add(Checksum(body.ToArray()));
        frame.Add(0x16);
        return frame.ToArray();
    }

    private byte[] BuildFixedFrame(byte c, int address)
    {
        var body = new List<byte> { c };
        WriteAddress(body, address);
        return [0x10, .. body, Checksum(body.ToArray()), 0x16];
    }

    private void WriteAddress(List<byte> bytes, int value)
    {
        for (int i = 0; i < _addressLength; i++)
            bytes.Add((byte)(value >> (8 * i)));
    }

    private static byte Checksum(ReadOnlySpan<byte> bytes)
    {
        byte sum = 0;
        foreach (var b in bytes) sum += b;
        return sum;
    }

    private void SendRaw(byte[] raw)
    {
        if (_disposed) return;
        try
        {
            lock (_sendGate)
            {
                _stream.Write(raw, 0, raw.Length);
                _stream.Flush();
            }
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
                lock (_rx) _rx.AddRange(buffer.AsSpan(0, n).ToArray());
                DrainFrames();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Notice?.Invoke($"接收失败：{ex.Message}"); }
    }

    private void DrainFrames()
    {
        while (true)
        {
            byte[] frame;
            lock (_rx)
            {
                if (_rx.Count == 0) return;
                // 单字符 ACK
                if (_rx[0] == 0xE5)
                {
                    _rx.RemoveAt(0);
                    RawReceived?.Invoke([0xE5]);
                    continue;
                }
                if (_rx[0] == 0x10)
                {
                    int fixedLen = 4 + _addressLength; // 10 C A CS 16
                    if (_rx.Count < fixedLen) return;
                    frame = _rx.GetRange(0, fixedLen).ToArray();
                    _rx.RemoveRange(0, fixedLen);
                }
                else if (_rx[0] == 0x68)
                {
                    if (_rx.Count < 6) return;
                    if (_rx[1] != _rx[2]) { _rx.RemoveAt(0); continue; }
                    int length = _rx[1];
                    int total = length + 6; // 68 L L 68 + (C+A+ASDU) + CS + 16
                    if (_rx.Count < total) return;
                    if (_rx[total - 1] != 0x16) { _rx.RemoveAt(0); continue; }
                    frame = _rx.GetRange(0, total).ToArray();
                    _rx.RemoveRange(0, total);
                }
                else { _rx.RemoveAt(0); continue; }
            }
            RawReceived?.Invoke(frame);
            HandleFrame(frame);
        }
    }

    private void HandleFrame(byte[] frame)
    {
        if (frame.Length >= 4 && frame[0] == 0x10)
        {
            // 固定帧：C + 地址 + CS + 16，可能是 ACK / 请求
            byte c = frame[1];
            int function = c & 0x0F;
            bool prm = (c & 0x40) != 0;
            if (prm && !_primary && function is 10 or 11)
            {
                // 主站请求 Class2/Class1，从站回一批数据
                if (TryDequeueClass1(out var queued) && queued is not null)
                    SendAsdu(queued, _ownAddress);
                else SendAck(_ownAddress);
            }
            return;
        }
        if (frame.Length < 8 || frame[0] != 0x68 || frame[3] != 0x68) return;
        int length = frame[1];
        if (frame.Length != length + 6 || frame[^1] != 0x16) return;
        var body = frame.AsSpan(4, length);
        if (Checksum(body) != frame[4 + length]) { Notice?.Invoke("FT1.2 校验和错误，丢弃帧"); return; }
        byte ctrl = body[0];
        bool fromPrimary = (ctrl & 0x40) != 0;
        int asduStart = 4 + 1 + _addressLength;
        if (asduStart >= frame.Length - 2) return;
        var asdu = IecAsdu.Decode(frame.AsSpan(asduStart, frame.Length - 2 - asduStart).ToArray(), _app);
        if (asdu is null) return;
        AsduReceived?.Invoke(asdu);
        // 用户数据帧按配置回确认
        if (!fromPrimary && _primary) SendAck(_ownAddress);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _cts.Cancel(); } catch { }
        try { _stream.Dispose(); } catch { }
    }
}

/// <summary>TCP 虚拟串口的服务端：监听端口，每个连接作为一个链路端点。</summary>
public sealed class Iec101TcpServer : IDisposable
{
    private readonly TcpListener _listener;
    private CancellationTokenSource _cts = new();
    private bool _disposed;

    public event Action<Stream, string>? ClientConnected;
    public event Action<string>? Notice;

    public Iec101TcpServer(IPAddress address, int port)
    {
        _listener = new TcpListener(address, port);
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
                _ = Task.Run(() =>
                {
                    var stream = client.GetStream();
                    ClientConnected?.Invoke(stream, client.Client.RemoteEndPoint?.ToString() ?? "unknown");
                });
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Notice?.Invoke($"TCP 虚拟串口监听失败：{ex.Message}"); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _cts.Cancel(); } catch { }
        try { _listener.Stop(); } catch { }
    }
}

/// <summary>TCP 虚拟串口的客户端：连接到服务端的链路端点。</summary>
public sealed class Iec101TcpClient : IDisposable
{
    private readonly TcpClient _client = new();

    public Stream Stream => _client.GetStream();

    public Iec101TcpClient(string host, int port, int timeoutSec)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Max(1, timeoutSec)));
        _client.ConnectAsync(host, port, cts.Token).GetAwaiter().GetResult();
    }

    public void Dispose() => _client.Dispose();
}
