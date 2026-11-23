using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Protocols.Dlt645;

/// <summary>
/// 645 链路抽象：把帧承载在 TCP 虚拟串口或物理串口（默认 2400bps 8E1）上。
/// 主站用请求/应答方式收发；从站用静默判帧切出完整帧。
/// </summary>
public sealed class Dlt645Link : IDisposable
{
    private TcpListener? _listener;
    private TcpClient? _client;
    private SerialPort? _port;
    private Stream? _stream;

    public Stream Stream => _stream ?? throw new InvalidOperationException("645 链路未打开");
    public bool Connected => _stream is not null && (_client?.Connected ?? true);

    public static SerialPort CreateSerialPort(Dlt645Config cfg) => new(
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

    public void OpenServer(Dlt645Config cfg)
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

    public async Task<bool> ConnectAsync(Dlt645Config cfg)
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

    public void OpenSerial(Dlt645Config cfg)
    {
        _port = CreateSerialPort(cfg);
        _port.Open();
        _stream = _port.BaseStream;
    }

    /// <summary>发请求前丢弃线路上的残留字节，避免把上一帧残片当成应答。</summary>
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
    /// 从流中切出一帧 645。FE 前导只用于唤醒，收端直接丢弃；
    /// 字节间静默 30ms 视为一帧结束，再按 68…16 与 CS 校验确认。
    /// </summary>
    public static async Task<Dlt645Frame?> ReadFrameAsync(Stream stream, CancellationToken token)
    {
        var buffer = new List<byte>(64);
        var one = new byte[1];
        try
        {
            while (!token.IsCancellationRequested)
            {
                using var idle = new CancellationTokenSource(30);
                int read;
                try { read = await stream.ReadAsync(one, idle.Token); }
                catch (OperationCanceledException) { read = 0; }

                if (read > 0)
                {
                    byte b = one[0];
                    if (b == Dlt645Framing.Preamble && buffer.Count == 0) continue;
                    buffer.Add(b);
                    if (buffer.Count > 512) buffer.Clear();
                    continue;
                }

                while (buffer.Count > 0)
                {
                    if (Dlt645Framing.TryExtract(buffer.ToArray(), out var frame, out int consumed))
                        return frame;
                    if (consumed <= 0) break;
                    buffer.RemoveRange(0, Math.Min(consumed, buffer.Count));
                }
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
