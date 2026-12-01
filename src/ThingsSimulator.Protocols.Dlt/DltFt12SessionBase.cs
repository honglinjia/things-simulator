using System.IO;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Core.Services;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.IEC60870;

namespace ThingsSimulator.Protocols.Dlt;

/// <summary>
/// DL/T 719/667 共用会话基类：点位快照、状态、事件、报文日志、FT1.2 链路建立。
/// 与 IecSessionBase 的区别：ASDU 走原始字节，由派生类用 Iec102Spec/Iec103Spec 解析。
/// </summary>
public abstract class DltFt12SessionBase : IProtocolSession
{
    private readonly object _gate = new();
    private readonly Dictionary<int, PointItem> _points = new();
    private LinkState _state = LinkState.Offline;
    private readonly List<IecFt12Link> _links = [];
    private Iec101TcpServer? _server;
    private Iec101TcpClient? _client;
    private SerialPort? _serial;

    protected DltFt12SessionBase(SessionConfig config)
    {
        Config = config;
        SeedDemoPoints();
    }

    protected IReadOnlyList<IecFt12Link> Links { get { lock (_links) return _links.ToList(); } }
    protected abstract int AddressLength { get; }
    protected abstract int OwnAddress { get; }
    protected abstract int PeerAddress { get; }
    protected abstract bool SingleCharAck { get; }
    protected abstract int Port { get; }
    protected abstract string Host { get; }
    protected abstract string LocalAddress { get; }
    protected abstract TransportMode Transport { get; }
    protected abstract bool IsSerial { get; }

    public string Id => Config.Id;
    public SessionConfig Config { get; }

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

    public IReadOnlyList<PointItem> Points
    {
        get { lock (_gate) return _points.Values.OrderBy(x => x.IoA).Select(Clone).ToList(); }
    }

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
        try { StopAsync().GetAwaiter().GetResult(); } catch { }
        GC.SuppressFinalize(this);
    }

    protected void SetState(LinkState state) => State = state;
    protected void Notify(string message) => Notification?.Invoke(this, message);

    protected void Log(FrameDirection direction, string text, byte[]? bytes = null) =>
        FrameLogged?.Invoke(this, new FrameLog(DateTime.Now, direction, text,
            bytes is null ? string.Empty : Convert.ToHexString(bytes)));

    protected void ApplyPoint(PointItem point)
    {
        lock (_gate) _points[point.IoA] = Clone(point);
        PointChanged?.Invoke(this, Clone(point));
    }

    protected void ApplyPoints(IEnumerable<PointItem> points)
    {
        foreach (var p in points) ApplyPoint(p);
    }

    protected PointItem? FindPoint(int ioa)
    {
        lock (_gate) return _points.TryGetValue(ioa, out var p) ? Clone(p) : null;
    }

    protected void SetLocalValue(int ioa, string value, DateTime? time = null)
    {
        var p = FindPoint(ioa);
        if (p is null) return;
        p.Value = value;
        p.Time = time ?? DateTime.Now;
        p.Source = "规约上送";
        ApplyPoint(p);
    }

    protected bool RemoveLocalPoint(int ioa)
    {
        bool removed;
        lock (_gate) removed = _points.Remove(ioa);
        if (removed) PointRemoved?.Invoke(this, ioa);
        return removed;
    }

    protected void ClearLocalPoints()
    {
        lock (_gate) _points.Clear();
        PointsCleared?.Invoke(this, EventArgs.Empty);
    }

    private void SeedDemoPoints() => ApplyPoints(CreateSeedPoints());

    /// <summary>按规约给出常用点表：719 用累计量，667 用 FUN/INF 保护测控点。</summary>
    protected virtual List<PointItem> CreateSeedPoints() => Config switch
    {
        Dlt719Config => PointTableFactory.CreateEnergyTotals(),
        Dlt667Config => PointTableFactory.CreateProtection(Dlt667Spec.MakeIoa),
        _ => PointTableFactory.CreateDefault()
    };

    // ---------------------------------------------------------------- 链路建立

    /// <summary>主站：建立到从站的链路（TCP 虚拟串口或物理串口）。</summary>
    protected async Task<IecFt12Link?> ConnectAsMasterAsync()
    {
        Stream stream;
        if (IsSerial)
        {
            var serial = new SerialPort
            {
                PortName = SerialPortName,
                BaudRate = SerialBaudRate,
                DataBits = SerialDataBits,
                StopBits = SerialStopBits == 2 ? System.IO.Ports.StopBits.Two : System.IO.Ports.StopBits.One,
                Parity = SerialParity switch
                {
                    "Even" => System.IO.Ports.Parity.Even,
                    "Odd" => System.IO.Ports.Parity.Odd,
                    _ => System.IO.Ports.Parity.None
                },
                ReadTimeout = 2000,
                WriteTimeout = 2000
            };
            try { serial.Open(); }
            catch (Exception ex) { Notify($"串口打开失败：{ex.Message}"); return null; }
            _serial = serial;
            stream = serial.BaseStream;
        }
        else
        {
            Iec101TcpClient tcp;
            try { tcp = new Iec101TcpClient(Host, Port, ConnectTimeoutSec); }
            catch (Exception ex) { Notify($"连接失败：{ex.Message}"); return null; }
            _client = tcp;
            stream = tcp.Stream;
        }
        var link = CreateLink(stream, primary: true);
        WireLink(link);
        link.Start();
        await Task.Delay(80);
        State = LinkState.Online;
        return link;
    }

    /// <summary>从站：监听 TCP 虚拟串口或打开物理串口，等待主站连接。</summary>
    protected void StartAsSlave()
    {
        if (IsSerial)
        {
            var serial = new SerialPort
            {
                PortName = SerialPortName,
                BaudRate = SerialBaudRate,
                DataBits = SerialDataBits,
                StopBits = SerialStopBits == 2 ? System.IO.Ports.StopBits.Two : System.IO.Ports.StopBits.One,
                Parity = SerialParity switch
                {
                    "Even" => System.IO.Ports.Parity.Even,
                    "Odd" => System.IO.Ports.Parity.Odd,
                    _ => System.IO.Ports.Parity.None
                }
            };
            try { serial.Open(); }
            catch (Exception ex) { Notify($"串口打开失败：{ex.Message}"); return; }
            _serial = serial;
            State = LinkState.Online;
            var link = CreateLink(serial.BaseStream, primary: false);
            WireLink(link);
            link.Start();
            return;
        }

        var server = new Iec101TcpServer(IPAddress.Parse(LocalAddress), Port);
        server.ClientConnected += (stream, endpoint) =>
        {
            var link = CreateLink(stream, primary: false);
            WireLink(link);
            link.Start();
            State = LinkState.Online;
            Notify($"主站接入：{endpoint}");
            OnClientConnected(link);
        };
        server.Notice += Notify;
        try { server.Start(); }
        catch (Exception ex) { Notify($"监听失败：{ex.Message}"); return; }
        _server = server;
        State = LinkState.Online;
    }

    protected virtual void OnClientConnected(IecFt12Link link) { }

    private IecFt12Link CreateLink(Stream stream, bool primary)
    {
        var link = new IecFt12Link(stream, AddressLength,
            primary ? PeerAddress : OwnAddress, SingleCharAck, primary);
        lock (_links) _links.Add(link);
        return link;
    }

    private void WireLink(IecFt12Link link)
    {
        link.RawSent += raw => Log(FrameDirection.Tx, "FT1.2 原始帧", raw);
        link.RawReceived += raw => Log(FrameDirection.Rx, "FT1.2 原始帧", raw);
        link.Notice += msg => { Log(FrameDirection.Info, msg); Notify(msg); };
        link.AsduBytesReceived += OnAsdu;
    }

    protected abstract void OnAsdu(byte[] asdu);

    protected void CloseAllLinks()
    {
        lock (_links)
        {
            foreach (var l in _links) l.Dispose();
            _links.Clear();
        }
        _server?.Dispose(); _server = null;
        _client?.Dispose(); _client = null;
        try { _serial?.Close(); } catch { }
        _serial?.Dispose(); _serial = null;
        State = LinkState.Offline;
    }

    // ---------------------------------------------------------------- 配置字段（派生类覆盖）

    protected virtual string SerialPortName => "COM1";
    protected virtual int SerialBaudRate => 9600;
    protected virtual int SerialDataBits => 8;
    protected virtual int SerialStopBits => 1;
    protected virtual string SerialParity => "None";
    protected virtual int ConnectTimeoutSec => 5;

    protected static PointItem Clone(PointItem p) => new()
    {
        IoA = p.IoA, Name = p.Name, Kind = p.Kind, Value = p.Value, Good = p.Good,
        Time = p.Time, Source = p.Source, Group = p.Group, AutoChange = p.AutoChange,
        Mode = p.Mode, PeriodMs = p.PeriodMs, Min = p.Min, Max = p.Max, Amplitude = p.Amplitude
    };
}
