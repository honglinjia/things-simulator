using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Protocols.Modbus;

/// <summary>
/// RTU 链路抽象：把 Modbus RTU 帧（地址+PDU+CRC）承载在 TCP 虚拟串口或物理串口上。
/// 主站用 NModbus RTU 传输直接读写这个 Stream；从站用静默判帧切出请求帧。
/// </summary>
public sealed class RtuLink : IDisposable
{
    private TcpListener? _listener;
    private TcpClient? _client;
    private SerialPort? _port;
    private Stream? _stream;

    public bool IsServer { get; private set; }
    public Stream Stream => _stream ?? throw new InvalidOperationException("RTU 链路未打开");
    public bool Connected => _stream is not null && (_client?.Connected ?? true);
    public TcpClient? Client => _client;

    public static SerialPort CreateSerialPort(ModbusConfig cfg)
    {
        var port = new SerialPort(
            cfg.SerialPort, cfg.BaudRate, ParseParity(cfg.Parity), cfg.DataBits, ParseStopBits(cfg.StopBits))
        {
            Handshake = ParseHandshake(cfg.Handshake)
        };
        // RTS/DTR 仅在无硬件流控时可直接控制（部分 USB-485 靠 RTS 切换收发方向）
        if (port.Handshake == Handshake.None)
        {
            try { port.RtsEnable = cfg.RtsEnable; } catch { /* 虚拟串口或不支持 RTS 时忽略 */ }
            try { port.DtrEnable = cfg.DtrEnable; } catch { /* 同上 */ }
        }
        return port;
    }

    /// <summary>枚举本机串口；非 Windows/异常时返回空列表。</summary>
    public static IReadOnlyList<string> GetPortNames()
    {
        try { return SerialPort.GetPortNames().OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList(); }
        catch { return Array.Empty<string>(); }
    }

    public static Handshake ParseHandshake(string? value) => value?.Trim().ToUpperInvariant() switch
    {
        "XONXOFF" or "XON/XOFF" or "SOFTWARE" => Handshake.XOnXOff,
        "REQUESTTOSEND" or "RTSCTS" or "HARDWARE" => Handshake.RequestToSend,
        _ => Handshake.None
    };

    /// <summary>
    /// RTU 帧间静默时间（ms）：3.5 字符时间 = 3.5 × (1 起始位 + 数据位 + 校验位 + 停止位) / 波特率。
    /// 按规范下限 1.75ms 兜底（19200 及以上波特率时规范允许固定 1.75ms）。
    /// </summary>
    public static double FrameSilenceMs(ModbusConfig cfg)
    {
        int baud = Math.Max(300, cfg.BaudRate);
        int dataBits = Math.Clamp(cfg.DataBits, 5, 8);
        int parityBits = ParseParity(cfg.Parity) == Parity.None ? 0 : 1;
        int stopBits = cfg.StopBits >= 2 ? 2 : 1;
        int bitsPerChar = 1 + dataBits + parityBits + stopBits;
        double ms = 3.5 * bitsPerChar * 1000.0 / baud;
        return Math.Max(1.75, ms);
    }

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

    public void OpenServer(ModbusConfig cfg)
    {
        IsServer = true;
        _listener = new TcpListener(IPAddress.Parse(cfg.LocalAddress), cfg.Port);
        _listener.Start();
    }

    public async Task<TcpClient?> AcceptAsync(CancellationToken token = default)
    {
        if (_listener is null) return null;
        try
        {
            _client = await _listener.AcceptTcpClientAsync(token);
            _stream = _client.GetStream();
            return _client;
        }
        catch { return null; }
    }

    public async Task<bool> ConnectAsync(ModbusConfig cfg)
    {
        IsServer = false;
        try
        {
            _client = new TcpClient { NoDelay = true };
            int timeout = Math.Clamp(cfg.ConnectTimeoutMs, 100, 60000);
            using var cts = new CancellationTokenSource(timeout);
            await _client.ConnectAsync(cfg.Host, cfg.Port, cts.Token);
            _stream = _client.GetStream();
            return true;
        }
        catch { return false; }
    }

    public void OpenSerial(ModbusConfig cfg)
    {
        _port = CreateSerialPort(cfg);
        _port.Open();
        _stream = _port.BaseStream;
    }

    /// <summary>清空接收缓冲，供 NModbus RTU 传输在发请求前丢弃残留字节。</summary>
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
    /// 从流中读取一帧完整 RTU。按 RTU 规范用字节间静默（3.5 字符时间，物理串口按波特率计算，默认 20ms）判帧边界：
    /// 收到首字节后持续读取，静默期满把累积字节作为一帧整体做 CRC 校验。
    /// </summary>
    public static async Task<byte[]?> ReadFrameAsync(Stream stream, CancellationToken token, int silenceMs = 20)
    {
        var frame = new List<byte>(64);
        try
        {
            var one = new byte[1];
            while (!token.IsCancellationRequested)
            {
                using var idle = new CancellationTokenSource(Math.Max(1, silenceMs));
                int read;
                try { read = await stream.ReadAsync(one, idle.Token); }
                catch (OperationCanceledException) { read = 0; }

                if (read > 0)
                {
                    frame.Add(one[0]);
                    continue;
                }

                if (frame.Count == 0) continue;
                var bytes = frame.ToArray();
                frame.Clear();
                if (bytes.Length >= 4 && ModbusFraming.TryParseRtu(bytes, out _, out _))
                    return bytes;
            }
        }
        catch (OperationCanceledException) { }
        catch { }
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
