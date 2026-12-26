using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Protocols.Dlt;

/// <summary>698 链路抽象：帧承载在 TCP 虚拟串口或物理串口上，按标准帧 68 | L | C | SA | CA | HCS | APDU | FCS | 16 分帧。</summary>
public sealed class Dlt698Link : IDisposable
{
    private TcpListener? _listener;
    private TcpClient? _client;
    private SerialPort? _port;
    private Stream? _stream;

    public Stream Stream => _stream ?? throw new InvalidOperationException("698 链路未打开");
    public bool Connected => _stream is not null && (_client?.Connected ?? true);

    public static SerialPort CreateSerialPort(Dlt698Config cfg) => new(
        cfg.SerialPort, cfg.BaudRate, ParseParity(cfg.Parity), cfg.DataBits, ParseStopBits(cfg.StopBits));

    public static Parity ParseParity(string p) => p?.ToUpperInvariant() switch
    {
        "EVEN" or "E" => Parity.Even,
        "ODD" or "O" => Parity.Odd,
        _ => Parity.None
    };

    public static StopBits ParseStopBits(int bits) => bits switch
    {
        2 => StopBits.Two,
        1 => StopBits.One,
        _ => StopBits.One
    };

    public void OpenServer(Dlt698Config cfg)
    {
        _listener = new TcpListener(IPAddress.Parse(cfg.LocalAddress), cfg.Port);
        _listener.Start();
    }

    public async Task<TcpClient?> AcceptAsync(CancellationToken token = default)
    {
        if (_listener is null) return null;
        try
        {
            _client = await _listener.AcceptTcpClientAsync(token);
            _client.NoDelay = true;
            _stream = _client.GetStream();
            return _client;
        }
        catch { return null; }
    }

    public async Task<bool> ConnectAsync(Dlt698Config cfg)
    {
        try
        {
            _client = new TcpClient { NoDelay = true };
            await _client.ConnectAsync(cfg.Host, cfg.Port);
            _stream = _client.GetStream();
            return true;
        }
        catch { return false; }
    }

    public void OpenSerial(Dlt698Config cfg)
    {
        _port = CreateSerialPort(cfg);
        _port.Open();
        _stream = _port.BaseStream;
    }

    public void DiscardInput()
    {
        try
        {
            if (_port is not null) { _port.DiscardInBuffer(); return; }
            if (_stream is NetworkStream network)
            {
                var buffer = new byte[256];
                while (network.DataAvailable)
                    if (network.Read(buffer, 0, buffer.Length) <= 0) break;
            }
        }
        catch { /* ignore */ }
    }

    /// <summary>
    /// 按 L 长度切帧，不依赖字节间静默；对残帧按 consumed 滑动丢弃。
    /// onClosed 在远端关闭或读流异常时回调（超时取消不会触发）。
    /// </summary>
    public static async Task<Dlt698Frame?> ReadFrameAsync(Stream stream, CancellationToken token, Action? onClosed = null)
    {
        var buffer = new List<byte>(256);
        var chunk = new byte[256];
        try
        {
            while (!token.IsCancellationRequested)
            {
                int read = await stream.ReadAsync(chunk, token);
                if (read <= 0) { onClosed?.Invoke(); break; }
                buffer.AddRange(chunk.AsSpan(0, read).ToArray());
                if (buffer.Count > 8192) buffer.RemoveRange(0, buffer.Count - 8192);

                var frame = Dlt698Framing.TryExtract(buffer.ToArray(), out int consumed);
                if (frame is not null) return frame;
                if (consumed > 0) buffer.RemoveRange(0, Math.Min(consumed, buffer.Count));
            }
        }
        catch (OperationCanceledException) { }
        catch { onClosed?.Invoke(); }
        return null;
    }

    /// <summary>关闭当前客户端连接但保留监听（从站等待下一次主站接入）。</summary>
    public void DisconnectClient()
    {
        try { _stream?.Dispose(); } catch { /* ignore */ }
        try { _client?.Dispose(); } catch { /* ignore */ }
        _stream = null;
        _client = null;
    }

    public void Dispose()
    {
        try { _stream?.Dispose(); } catch { /* ignore */ }
        try { _client?.Dispose(); } catch { /* ignore */ }
        try { _listener?.Stop(); } catch { /* ignore */ }
        try { _port?.Dispose(); } catch { /* ignore */ }
        _stream = null;
    }
}
