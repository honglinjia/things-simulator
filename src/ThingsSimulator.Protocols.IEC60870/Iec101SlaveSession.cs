using System.IO;
using System.IO.Ports;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using lib60870;
using lib60870.CS101;
using lib60870.linklayer;

namespace ThingsSimulator.Protocols.IEC60870;

/// <summary>IEC 60870-5-101 从站（串口 + 点位模拟器）。</summary>
public sealed class Iec101SlaveSession : IecSessionBase, ISlaveSession
{
    private SerialPort? _port;
    private TcpServerVirtualSerialPort? _tcpServer;
    private CS101Slave? _slave;
    private Task? _runTask;
    private Task? _simTask;
    private bool _running;

    public Iec101SlaveSession(SessionConfig config) : base(config) { }

    public event EventHandler<CommandReceived>? CommandReceived;

    public override Task StartAsync()
    {
        try
        {
            var link = new LinkLayerParameters
            {
                AddressLength = Cfg.LinkAddressLength,
                TimeoutForACK = Cfg.TimeoutForAck,
                TimeoutRepeat = Cfg.TimeoutForAck,
                UseSingleCharACK = Cfg.UseSingleCharAck
            };

            var mode = Cfg.BalancedMode ? LinkLayerMode.BALANCED : LinkLayerMode.UNBALANCED;
            if (Cfg.Transport == TransportMode.Tcp)
            {
                _tcpServer = new TcpServerVirtualSerialPort();
                _tcpServer.SetLocalAddress(Cfg.LocalAddress);
                _tcpServer.SetTcpPort(Cfg.Port);
                _tcpServer.Start();
                _slave = new CS101Slave(_tcpServer, link);
            }
            else
            {
                _port = new SerialPort(Cfg.SerialPort, Cfg.BaudRate, ParseParity(Cfg.Parity), Cfg.DataBits, ParseStopBits(Cfg.StopBits));
                _port.Open();
                _slave = new CS101Slave(_port, link);
            }

            _slave.LinkLayerAddress = Cfg.LinkAddress;
            _slave.LinkLayerAddressOtherStation = Cfg.LinkPeerAddress;
            _slave.Parameters = AppParams;
            _slave.LinkLayerMode = mode;
            _slave.SetUserDataQueueSizes(Cfg.Class1QueueSize, Cfg.Class2QueueSize);

            _slave.SetInterrogationHandler(OnInterrogation, null);
            _slave.SetASDUHandler(OnCommand, null);
            _slave.SetReadHandler(OnRead, null);
            _slave.SetClockSynchronizationHandler(OnClockSync, null);

            // CS101Slave 的 linkLayer 在首次 Run() 时才创建，必须先初始化再注册原始帧回调。
            _slave.Run();
            _slave.SetReceivedRawMessageHandler((_, msg, len) =>
            {
                Log(FrameDirection.Rx, "链路原始帧", msg.AsSpan(0, len).ToArray());
                return true;
            }, null);
            _slave.SetSentRawMessageHandler((_, msg, len) =>
            {
                Log(FrameDirection.Tx, "链路原始帧", msg.AsSpan(0, len).ToArray());
                return true;
            }, null);

            _running = true;
            _runTask = Task.Run(() =>
            {
                try { _slave!.ReceiveMessageLoop(); }
                catch (Exception ex) { Notify($"从站循环结束：{ex.Message}"); }
            });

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

    public override Task StopAsync()
    {
        _running = false;
        try { _slave?.Stop(); } catch { /* ignore */ }
        try { _tcpServer?.Stop(); } catch { /* ignore */ }
        try { _port?.Close(); } catch { /* ignore */ }
        _slave = null;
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

    private bool OnInterrogation(object parameter, IMasterConnection connection, ASDU asdu, byte qoi)
    {
        Log(FrameDirection.Rx, $"总召唤请求 QOI={qoi}");
        foreach (var frame in BuildPointAsdus(CauseOfTransmission.INTERROGATED_BY_STATION))
        {
            connection.SendASDU(frame);
            Log(FrameDirection.Tx, $"总召唤响应 {frame.TypeId} × {frame.NumberOfElements}", frame.AsByteArray());
        }
        var term = new ASDU(AppParams, CauseOfTransmission.ACTIVATION_TERMINATION, false, false, 0, Cfg.CommonAddress, false);
        term.AddInformationObject(new InterrogationCommand(0, (byte)Cfg.Qoi));
        connection.SendACT_TERM(term);
        return true;
    }

    private bool OnRead(object parameter, IMasterConnection connection, ASDU asdu, int ioa)
    {
        var frame = BuildSinglePointAsdu(ioa, CauseOfTransmission.REQUEST);
        if (frame is not null) connection.SendASDU(frame);
        return true;
    }

    private bool OnClockSync(object parameter, IMasterConnection connection, ASDU asdu, CP56Time2a newTime)
    {
        Notify($"时钟同步：{newTime.GetDateTime():yyyy-MM-dd HH:mm:ss}");
        return true;
    }

    private bool OnCommand(object parameter, IMasterConnection connection, ASDU asdu)
    {
        Log(FrameDirection.Rx, $"命令 ASDU {asdu.TypeId}", asdu.AsByteArray());
        bool handled = false;
        for (int i = 0; i < asdu.NumberOfElements; i++)
        {
            var io = asdu.GetElement(i);
            string? kind = null;
            string? value = null;
            if (io is SingleCommand single)
            {
                kind = "单点命令";
                value = single.State ? "合闸" : "分闸";
                SetLocalValue(single.ObjectAddress, single.State ? "合" : "分");
            }
            else if (io is DoubleCommand dual)
            {
                kind = "双点命令";
                value = dual.State == 1 ? "分闸" : dual.State == 2 ? "合闸" : "无效";
                SetLocalValue(dual.ObjectAddress, value == "合闸" ? "合" : "分");
            }
            else if (io is StepCommand step)
            {
                kind = "升降命令";
                value = step.State.ToString();
            }
            else if (io is SetpointCommandNormalized spn)
            {
                kind = "归一化设点";
                value = spn.NormalizedValue.ToString("F5", System.Globalization.CultureInfo.InvariantCulture);
                SetLocalValue(spn.ObjectAddress, value);
            }
            else if (io is SetpointCommandScaled spb)
            {
                kind = "标度化设点";
                value = spb.ScaledValue.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                SetLocalValue(spb.ObjectAddress, value);
            }
            else if (io is SetpointCommandShort spf)
            {
                kind = "浮点设点";
                value = spf.Value.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
                SetLocalValue(spf.ObjectAddress, value);
            }
            if (kind is null) continue;
            CommandReceived?.Invoke(this, new CommandReceived(io.ObjectAddress, kind, value!, DateTime.Now));
            handled = true;
        }
        if (handled) connection.SendACT_CON(asdu, false);
        return true;
    }

    private void PushToMaster(PointItem point)
    {
        if (_slave is null) return;
        var asdu = BuildSinglePointAsdu(point.IoA, CauseOfTransmission.SPONTANEOUS);
        if (asdu is null) return;
        if (!_slave.IsUserDataClass1QueueFull()) _slave.EnqueueUserDataClass1(asdu);
        Log(FrameDirection.Tx, $"主动上送 IOA={point.IoA} = {point.Value}", asdu.AsByteArray());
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
