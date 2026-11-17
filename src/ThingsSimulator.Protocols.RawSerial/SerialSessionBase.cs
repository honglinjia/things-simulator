using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.RawSerial;

/// <summary>
/// 裸串口会话公共部分：帧分隔/编码、链路（TCP 虚拟串口或物理串口）、事件与日志。
/// </summary>
public abstract class SerialSessionBase : IProtocolSession
{
    private LinkState _state = LinkState.Offline;
    protected TcpListener? Listener;
    protected TcpClient? Client;
    protected SerialPort? Port;
    protected Stream? Link;
    protected CancellationTokenSource? Cts;
    protected bool Running;

    protected SerialSessionBase(SessionConfig config) { Config = config; }

    public string Id => Config.Id;
    public SessionConfig Config { get; }
    public RawSerialConfig Cfg => (RawSerialConfig)Config;

    public LinkState State
    {
        get => _state;
        protected set
        {
            if (_state == value) return;
            _state = value;
            StateChanged?.Invoke(this, value);
        }
    }

    public IReadOnlyList<PointItem> Points => [];

    public event EventHandler<LinkState>? StateChanged;
    public event EventHandler<PointItem>? PointChanged;
    public event EventHandler<int>? PointRemoved;
    public event EventHandler? PointsCleared;
    public event EventHandler<FrameLog>? FrameLogged;
    public event EventHandler<string>? Notification;

    public abstract Task StartAsync();
    public abstract Task StopAsync();

    public void Dispose()
    {
        try { StopAsync().GetAwaiter().GetResult(); } catch { /* ignore */ }
        GC.SuppressFinalize(this);
    }

    protected void SetState(LinkState state) => State = state;
    protected void Notify(string msg) => Notification?.Invoke(this, msg);

    // 裸串口没有点位模型，但保留通知入口，便于后续把帧映射为点位展示。
    protected void RaisePointChanged(PointItem point) => PointChanged?.Invoke(this, point);
    protected void RaisePointRemoved(int addr) => PointRemoved?.Invoke(this, addr);
    protected void RaisePointsCleared() => PointsCleared?.Invoke(this, EventArgs.Empty);

    protected void LogRx(string text, byte[] bytes) =>
        FrameLogged?.Invoke(this, new FrameLog(DateTime.Now, FrameDirection.Rx, text, $"[{Convert.ToHexString(bytes)}]"));
    protected void LogTx(string text, byte[] bytes) =>
        FrameLogged?.Invoke(this, new FrameLog(DateTime.Now, FrameDirection.Tx, text, $"[{Convert.ToHexString(bytes)}]"));
    protected void LogInfo(string text) =>
        FrameLogged?.Invoke(this, new FrameLog(DateTime.Now, FrameDirection.Info, text, string.Empty));

    // ---------------------------------------------------------------- 编码/分隔

    protected byte[] Encode(string text)
    {
        if (Cfg.Encoding == "Hex") return HexDecode(text);
        var enc = Cfg.Encoding == "ASCII" ? Encoding.ASCII : Encoding.UTF8;
        var body = enc.GetBytes(text);
        var delim = GetDelimiterBytes();
        if (delim.Length == 0) return body;
        return body.Concat(delim).ToArray();
    }

    protected string Decode(byte[] bytes)
    {
        // 去掉尾部分隔符后解码
        var delim = GetDelimiterBytes();
        int len = bytes.Length;
        if (delim.Length > 0 && len >= delim.Length && bytes.AsSpan(len - delim.Length).SequenceEqual(delim))
            len -= delim.Length;
        if (Cfg.Encoding == "Hex") return Convert.ToHexString(bytes.AsSpan(0, len));
        var enc = Cfg.Encoding == "ASCII" ? Encoding.ASCII : Encoding.UTF8;
        return enc.GetString(bytes, 0, len);
    }

    private byte[] GetDelimiterBytes() => Cfg.FrameDelimiter?.ToUpperInvariant() switch
    {
        "LF" => [0x0A],
        "CR" => [0x0D],
        "CRLF" => [0x0D, 0x0A],
        _ => []
    };

    private static byte[] HexDecode(string text)
    {
        var clean = new string(text.Where(Uri.IsHexDigit).ToArray());
        if (clean.Length % 2 != 0) clean = clean[..^1];
        var result = new byte[clean.Length / 2];
        for (int i = 0; i < result.Length; i++)
            result[i] = Convert.ToByte(clean.Substring(i * 2, 2), 16);
        return result;
    }

    /// <summary>按配置的分隔符从流中读取一帧。若无分隔符则读取当前可用字节。</summary>
    protected async Task<byte[]?> ReadFrameAsync(Stream stream, CancellationToken token)
    {
        var buf = new List<byte>(256);
        var one = new byte[1];
        var delim = GetDelimiterBytes();
        try
        {
            while (!token.IsCancellationRequested)
            {
                using var timeout = new CancellationTokenSource(500);
                int read;
                try { read = await stream.ReadAsync(one, timeout.Token); }
                catch (OperationCanceledException) { read = 0; }

                if (read > 0)
                {
                    buf.Add(one[0]);
                    if (delim.Length > 0 && EndsWith(buf, delim))
                        return buf.ToArray();
                    if (buf.Count >= 4096) return buf.ToArray();
                    continue;
                }

                // 超时：无分隔符模式下把已收字节作为一帧
                if (buf.Count > 0 && delim.Length == 0)
                    return buf.ToArray();
                if (buf.Count > 0 && delim.Length > 0)
                    buf.Clear(); // 半个帧超时丢弃
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!token.IsCancellationRequested) Notify($"接收异常：{ex.Message}"); }
        return null;
    }

    private static bool EndsWith(List<byte> buf, byte[] delim)
    {
        if (buf.Count < delim.Length) return false;
        for (int i = 0; i < delim.Length; i++)
            if (buf[buf.Count - delim.Length + i] != delim[i]) return false;
        return true;
    }

    // ---------------------------------------------------------------- 链路

    protected static Parity ParseParity(string p) => p?.ToUpperInvariant() switch
    {
        "EVEN" or "E" => Parity.Even,
        "ODD" or "O" => Parity.Odd,
        _ => Parity.None
    };
    protected static StopBits ParseStopBits(int bits) => bits == 2 ? StopBits.Two : StopBits.One;

    protected void OpenServerLink()
    {
        Listener = new TcpListener(IPAddress.Parse(Cfg.LocalAddress), Cfg.Port);
        Listener.Start();
    }

    protected void OpenSerialLink()
    {
        Port = new SerialPort(Cfg.SerialPort, Cfg.BaudRate, ParseParity(Cfg.Parity), Cfg.DataBits, ParseStopBits(Cfg.StopBits));
        Port.Open();
        Link = Port.BaseStream;
    }

    protected async Task<bool> ConnectClientLinkAsync()
    {
        try
        {
            Client = new TcpClient();
            await Client.ConnectAsync(Cfg.Host, Cfg.Port);
            Link = Client.GetStream();
            return true;
        }
        catch (Exception ex) { Notify($"连接失败：{ex.Message}"); return false; }
    }

    protected void CloseLink()
    {
        try { Link?.Dispose(); } catch { /* ignore */ }
        try { Client?.Dispose(); } catch { /* ignore */ }
        try { Listener?.Stop(); } catch { /* ignore */ }
        try { Port?.Dispose(); } catch { /* ignore */ }
        Link = null; Client = null; Listener = null; Port = null;
    }
}
