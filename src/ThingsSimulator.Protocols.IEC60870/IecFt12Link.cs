using System.IO;

namespace ThingsSimulator.Protocols.IEC60870;

/// <summary>
/// 通用 FT1.2 链路层（IEC 60870-5-101/102/103 共用）：
/// 可变帧 68 L L 68 C A ASDU CS 16、固定帧 10 C A CS 16、单字符 E5。
/// 与 Iec101Link 的区别：ASDU 以原始字节透传，供 102/103 自定义 ASDU 结构使用。
/// 全自研实现。
/// </summary>
public sealed class IecFt12Link : IDisposable
{
    private readonly Stream _stream;
    private readonly int _addressLength;
    private readonly int _ownAddress;
    private readonly bool _singleCharAck;
    private readonly bool _primary;
    private readonly List<byte> _rx = [];
    private readonly Queue<byte[]> _class1Queue = new();
    private readonly object _sendGate = new();
    private CancellationTokenSource _cts = new();
    private Task? _receiveTask;
    private bool _disposed;

    public event Action<byte[]>? RawReceived;
    public event Action<byte[]>? RawSent;
    /// <summary>收到的可变帧 ASDU 原始字节（已校验和、已剥离 C/A）。</summary>
    public event Action<byte[]>? AsduBytesReceived;
    /// <summary>收到主站的 Class1/Class2 请求，从站应排队上送数据。</summary>
    public event Action<int>? ClassRequestReceived;
    public event Action<string>? Notice;

    public IecFt12Link(Stream stream, int addressLength, int ownAddress,
        bool singleCharAck, bool primary)
    {
        _stream = stream;
        _addressLength = Math.Clamp(addressLength, 0, 2);
        _ownAddress = ownAddress;
        _singleCharAck = singleCharAck;
        _primary = primary;
    }

    public void Start() => _receiveTask = Task.Run(ReceiveLoopAsync);

    /// <summary>发送用户数据（可变帧），C 域 PRM 由本端角色决定。</summary>
    public void SendAsdu(byte[] asdu, int destination, bool requireConfirm = false)
    {
        byte c = BuildControl(primary: _primary, function: requireConfirm ? 4 : 3);
        SendRaw(BuildVariableFrame(c, destination, asdu));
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

    public void RequestClass2(int destination) =>
        SendRaw(BuildFixedFrame(BuildControl(true, 10), destination));

    public void RequestClass1(int destination) =>
        SendRaw(BuildFixedFrame(BuildControl(true, 11), destination));

    public void EnqueueClass1(byte[] asdu)
    {
        lock (_class1Queue) _class1Queue.Enqueue(asdu);
    }

    public bool TryDequeueClass1(out byte[]? asdu)
    {
        lock (_class1Queue) return _class1Queue.TryDequeue(out asdu);
    }

    private static byte BuildControl(bool primary, int function)
    {
        byte c = (byte)(primary ? 0x40 : 0x00);
        if (primary) c |= 0x20; // FCB
        return (byte)(c | (function & 0x0F));
    }

    private byte[] BuildVariableFrame(byte c, int address, byte[] asdu)
    {
        var body = new List<byte> { c };
        WriteAddress(body, address);
        body.AddRange(asdu);
        int length = body.Count; // C + A + ASDU（不含 CS）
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
                if (_rx[0] == 0xE5)
                {
                    _rx.RemoveAt(0);
                    RawReceived?.Invoke([0xE5]);
                    continue;
                }
                if (_rx[0] == 0x10)
                {
                    int fixedLen = 4 + _addressLength;
                    if (_rx.Count < fixedLen) return;
                    frame = _rx.GetRange(0, fixedLen).ToArray();
                    _rx.RemoveRange(0, fixedLen);
                }
                else if (_rx[0] == 0x68)
                {
                    if (_rx.Count < 6) return;
                    if (_rx[1] != _rx[2]) { _rx.RemoveAt(0); continue; }
                    int length = _rx[1];
                    int total = length + 6;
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
            byte c = frame[1];
            int function = c & 0x0F;
            bool prm = (c & 0x40) != 0;
            if (prm && !_primary && function is 10 or 11)
            {
                ClassRequestReceived?.Invoke(function);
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
        var asdu = frame.AsSpan(asduStart, frame.Length - 2 - asduStart).ToArray();
        AsduBytesReceived?.Invoke(asdu);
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
