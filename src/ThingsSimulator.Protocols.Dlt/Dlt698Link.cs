using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Protocols.Dlt;

/// <summary>698 链路抽象：帧承载在 TCP 虚拟串口或物理串口上，分帧按 68…16 + 长度 + CS。</summary>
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

    /// <summary>按 L 长度切帧，不依赖字节间静默；对残帧按字节滑动丢弃。</summary>
    public static async Task<Dlt698Frame?> ReadFrameAsync(Stream stream, CancellationToken token)
    {
        var buffer = new List<byte>(256);
        var chunk = new byte[256];
        try
        {
            while (!token.IsCancellationRequested)
            {
                int read = await stream.ReadAsync(chunk, token);
                if (read <= 0) break;
                buffer.AddRange(chunk.AsSpan(0, read).ToArray());
                if (buffer.Count > 2048) buffer.RemoveRange(0, buffer.Count - 2048);

                var frame = Dlt698Framing.TryExtract(buffer.ToArray(), out int consumed);
                if (frame is not null) return frame;
                if (consumed > 0) buffer.RemoveRange(0, Math.Min(consumed, buffer.Count));
            }
        }
        catch (OperationCanceledException) { }
        catch { /* ignore */ }
        return null;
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
