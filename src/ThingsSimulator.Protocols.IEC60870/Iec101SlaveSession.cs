using System.IO.Ports;
using System.IO;
using System.Net;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.IEC60870;

/// <summary>IEC 60870-5-101 从站（串口 / TCP 虚拟串口 + 模拟器，自研 FT1.2 栈）。</summary>
public sealed class Iec101SlaveSession : IecSessionBase, ISlaveSession
{
    private SerialPort? _port;
    private Iec101TcpServer? _tcpServer;
    private readonly List<Iec101Link> _links = [];
    private Task? _simTask;
    private bool _running;

    public Iec101SlaveSession(SessionConfig config) : base(config) { }

    public event EventHandler<CommandReceived>? CommandReceived;

    public override Task StartAsync()
    {
        try
        {
            if (Cfg.Transport == TransportMode.Tcp)
            {
                _tcpServer = new Iec101TcpServer(
                    string.IsNullOrWhiteSpace(Cfg.LocalAddress) || Cfg.LocalAddress == "0.0.0.0"
                        ? IPAddress.Any : IPAddress.Parse(Cfg.LocalAddress), Cfg.Port);
                _tcpServer.Notice += Notify;
                _tcpServer.ClientConnected += (stream, peer) =>
                {
                    var link = CreateLink(stream);
                    lock (_links) _links.Add(link);
                    Notify($"主站 {peer} 已接入");
                    SetState(LinkState.Online);
                };
                _tcpServer.Start();
            }
            else
            {
                _port = new SerialPort(Cfg.SerialPort, Cfg.BaudRate, ParseParity(Cfg.Parity),
                    Cfg.DataBits, ParseStopBits(Cfg.StopBits));
                _port.Open();
                var link = CreateLink(_port.BaseStream);
                lock (_links) _links.Add(link);
            }

            _running = true;
            SetState(LinkState.Online);
            Notify(Cfg.Transport == TransportMode.Tcp
                ? $"TCP 虚拟串口从站已启动 {Cfg.LocalAddress}:{Cfg.Port}，链路地址 {Cfg.LinkAddress}"
                : $"串口从站已启动 {Cfg.SerialPort} @ {Cfg.BaudRate}，链路地址 {Cfg.LinkAddress}");
            StartSimulation();
        }
        catch (Exception ex)
        {
            SetState(LinkState.Fault);
            Notify($"101 从站启动失败：{ex.Message}");
        }
        return Task.CompletedTask;
    }

    private Iec101Link CreateLink(Stream stream)
    {
        var link = new Iec101Link(stream, AppParams, Cfg.LinkAddressLength,
            Cfg.LinkAddress, Cfg.UseSingleCharAck, primary: false);
        link.RawReceived += raw => Log(FrameDirection.Rx, "链路原始帧", raw);
        link.RawSent += raw => Log(FrameDirection.Tx, "链路原始帧", raw);
        link.Notice += Notify;
        link.AsduReceived += asdu => OnAsduReceived(link, asdu);
        link.Start();
        return link;
    }

    public override Task StopAsync()
    {
        _running = false;
        _simTask = null;
        lock (_links)
        {
            foreach (var link in _links) try { link.Dispose(); } catch { }
            _links.Clear();
        }
        try { _tcpServer?.Dispose(); } catch { }
        try { _port?.Close(); } catch { }
        _tcpServer = null;
        _port = null;
        SetState(LinkState.Offline);
        return Task.CompletedTask;
    }

    private void StartSimulation()
    {
        if (!Cfg.SimEnabled || _simTask is not null) return;
        var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Max(100, Cfg.TickMs)));
        _simTask = Task.Run(async () =>
        {
            while (_running && await timer.WaitForNextTickAsync())
            {
                foreach (var point in SimulateTick())
                    if (Cfg.SendSpontaneous) PushToMaster(point);
            }
        });
    }

    public void SetPointValue(int ioa, string value)
    {
        SetLocalValue(ioa, value);
        var point = FindPoint(ioa);
        if (point is not null) PushToMaster(point);
    }

    public void TogglePoint(int ioa)
    {
        var point = FindPoint(ioa);
        if (point is null) return;
        SetPointValue(ioa, IecAsduCodec.IsOn(point.Value) ? "分" : "合");
    }

    public void AddPoint(int ioa, string name, string value, PointKind kind) => AddLocalPoint(ioa, name, value, kind);
    public void RemovePoint(int ioa) => RemoveLocalPoint(ioa);
    public void ClearPoints() => ClearLocalPoints();

    private void OnAsduReceived(Iec101Link link, IecAsdu asdu)
    {
        var raw = asdu.Encode(AppParams);
        switch (asdu.TypeId)
        {
            case IecTypeId.C_IC_NA_1:
            {
                byte qoi = asdu.Objects.Count > 0 && asdu.Objects[0].Data.Length > 0 ? asdu.Objects[0].Data[0] : (byte)0;
                Log(FrameDirection.Rx, $"总召唤请求 QOI={qoi}", raw);
                foreach (var outAsdu in BuildPointAsdus(IecCot.INTERROGATED_BY_STATION))
                {
                    link.SendAsdu(outAsdu, Cfg.LinkPeerAddress);
                    Log(FrameDirection.Tx, $"总召唤响应 {outAsdu.TypeId} × {outAsdu.Count}", outAsdu.Encode(AppParams));
                }
                var term = new IecAsdu(IecTypeId.C_IC_NA_1, IecCot.ACTIVATION_TERMINATION,
                    AppParams, Cfg.CommonAddress, (byte)Cfg.SourceAddress);
                term.Add(0, IecElements.Interrogation((byte)Cfg.Qoi));
                link.SendAsdu(term, Cfg.LinkPeerAddress);
                break;
            }
            case IecTypeId.C_RD_NA_1:
            {
                int ioa = asdu.Objects.Count > 0 ? asdu.Objects[0].IoA : 0;
                var frame = BuildSinglePointAsdu(ioa, IecCot.REQUEST);
                if (frame is not null) link.SendAsdu(frame, Cfg.LinkPeerAddress);
                break;
            }
            case IecTypeId.C_CS_NA_1:
            {
                var time = asdu.Objects.Count > 0 ? IecTime.Decode(asdu.Objects[0].Data) : DateTime.Now;
                Notify($"时钟同步：{time:yyyy-MM-dd HH:mm:ss}");
                var ack = new IecAsdu(IecTypeId.C_CS_NA_1, IecCot.ACTIVATION_CON,
                    AppParams, Cfg.CommonAddress, (byte)Cfg.SourceAddress);
                if (asdu.Objects.Count > 0) ack.Add(asdu.Objects[0].IoA, asdu.Objects[0].Data);
                link.SendAsdu(ack, Cfg.LinkPeerAddress);
                break;
            }
            case IecTypeId.C_SC_NA_1:
            case IecTypeId.C_DC_NA_1:
            case IecTypeId.C_LC_NA_1:
            case IecTypeId.C_SE_NA_1:
            case IecTypeId.C_SE_NB_1:
            case IecTypeId.C_SE_NC_1:
            {
                Log(FrameDirection.Rx, $"命令 ASDU {asdu.TypeId}", raw);
                foreach (var obj in asdu.Objects)
                {
                    var parsed = IecElements.ParseCommand(asdu, obj);
                    if (parsed is null) continue;
                    var (kind, value) = parsed.Value;
                    if (asdu.TypeId == IecTypeId.C_SC_NA_1)
                        SetLocalValue(obj.IoA, IecAsduCodec.IsOn(value) ? "合" : "分");
                    else if (asdu.TypeId == IecTypeId.C_DC_NA_1)
                        SetLocalValue(obj.IoA, value == "合闸" ? "合" : "分");
                    else
                        SetLocalValue(obj.IoA, value);
                    CommandReceived?.Invoke(this, new CommandReceived(obj.IoA, kind, value, DateTime.Now));
                }
                var ack = new IecAsdu(asdu.TypeId, IecCot.ACTIVATION_CON,
                    AppParams, Cfg.CommonAddress, (byte)Cfg.SourceAddress);
                foreach (var obj in asdu.Objects) ack.Add(obj.IoA, obj.Data);
                link.SendAsdu(ack, Cfg.LinkPeerAddress);
                break;
            }
        }
    }

    private void PushToMaster(PointItem point)
    {
        if (!_running) return;
        var asdu = BuildSinglePointAsdu(point.IoA, IecCot.SPONTANEOUS);
        if (asdu is null) return;
        List<Iec101Link> links;
        lock (_links) links = _links.ToList();
        foreach (var link in links) link.EnqueueClass1(asdu);
        Log(FrameDirection.Tx, $"主动上送 IOA={point.IoA} = {point.Value}", asdu.Encode(AppParams));
    }

    private static Parity ParseParity(string value) => value?.ToUpperInvariant() switch
    {
        "EVEN" => Parity.Even,
        "ODD" => Parity.Odd,
        "MARK" => Parity.Mark,
        "SPACE" => Parity.Space,
        _ => Parity.None
    };

    private static StopBits ParseStopBits(int value) => value switch
    {
        0 => StopBits.None,
        2 => StopBits.Two,
        15 => StopBits.OnePointFive,
        _ => StopBits.One
    };
}
