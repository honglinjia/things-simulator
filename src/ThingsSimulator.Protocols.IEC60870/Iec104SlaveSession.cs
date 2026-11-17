using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using lib60870;
using lib60870.CS101;
using lib60870.CS104;

namespace ThingsSimulator.Protocols.IEC60870;

/// <summary>IEC 60870-5-104 从站（TCP 服务端 + 点位模拟器）。</summary>
public sealed class Iec104SlaveSession : IecSessionBase, ISlaveSession
{
    private Server? _server;
    private bool _running;
    private Task? _simTask;

    public Iec104SlaveSession(SessionConfig config) : base(config) { }

    public event EventHandler<CommandReceived>? CommandReceived;

    public override Task StartAsync()
    {
        try
        {
            var apci = new APCIParameters
            {
                T0 = Cfg.T0, T1 = Cfg.T1, T2 = Cfg.T2, T3 = Cfg.T3, K = Cfg.K, W = Cfg.W
            };
            _server = new Server(apci, AppParams)
            {
                MaxOpenConnections = Cfg.MultiClient ? 10 : 1,
                MaxQueueSize = Cfg.MaxQueueSize,
                ServerMode = Cfg.MultiClient
                    ? ServerMode.CONNECTION_IS_REDUNDANCY_GROUP
                    : ServerMode.SINGLE_REDUNDANCY_GROUP,
                EnqueueMode = EnqueueMode.REMOVE_OLDEST
            };
            _server.SetLocalAddress(Cfg.LocalAddress);
            _server.SetLocalPort(Cfg.Port);
            _server.SetInterrogationHandler(OnInterrogation, null);
            _server.SetASDUHandler(OnCommand, null);
            _server.SetReadHandler(OnRead, null);
            _server.SetClockSynchronizationHandler(OnClockSync, null);
            _server.SetConnectionEventHandler(OnConnectionChanged, null);
            _server.SetConnectionRequestHandler((_, address) =>
            {
                Notify($"收到 {address} 的连接请求");
                return true;
            }, null);

            _server.Start();
            _running = true;
            SetState(LinkState.Online);
            Notify($"已监听 {Cfg.LocalAddress}:{Cfg.Port}");
            if (Cfg.SendEndOfInit) SendEndOfInitialization();
            StartSimulation();
        }
        catch (Exception ex)
        {
            SetState(LinkState.Fault);
            Notify($"从站启动失败：{ex.Message}");
        }
        return Task.CompletedTask;
    }

    public override Task StopAsync()
    {
        _running = false;
        try { _server?.Stop(); } catch { /* ignore */ }
        _server = null;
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
        Log(FrameDirection.Rx, $"总召唤请求 QOI={qoi} CA={asdu.Ca}");
        foreach (var frame in BuildPointAsdus(CauseOfTransmission.INTERROGATED_BY_STATION))
        {
            connection.SendASDU(frame);
            Log(FrameDirection.Tx, $"总召唤响应 {frame.TypeId} × {frame.NumberOfElements}", frame.AsByteArray());
        }
        var term = new ASDU(AppParams, CauseOfTransmission.ACTIVATION_TERMINATION, false, false, 0, Cfg.CommonAddress, false);
        term.AddInformationObject(new InterrogationCommand(0, (byte)Cfg.Qoi));
        connection.SendACT_TERM(term);
        Notify($"已响应总召唤（QOI={qoi}）");
        return true;
    }

    private bool OnRead(object parameter, IMasterConnection connection, ASDU asdu, int ioa)
    {
        Log(FrameDirection.Rx, $"读请求 IOA={ioa}");
        var frame = BuildSinglePointAsdu(ioa, CauseOfTransmission.REQUEST);
        if (frame is not null)
        {
            connection.SendASDU(frame);
            Log(FrameDirection.Tx, $"读响应 IOA={ioa}", frame.AsByteArray());
        }
        return true;
    }

    private bool OnClockSync(object parameter, IMasterConnection connection, ASDU asdu, CP56Time2a newTime)
    {
        Notify($"时钟同步：{newTime.GetDateTime():yyyy-MM-dd HH:mm:ss}");
        return true;
    }

    private bool OnCommand(object parameter, IMasterConnection connection, ASDU asdu)
    {
        Log(FrameDirection.Rx, $"命令 ASDU {asdu.TypeId} · COT={asdu.Cot}", asdu.AsByteArray());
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

    private void OnConnectionChanged(object parameter, ClientConnection connection, ClientConnectionEvent evt)
    {
        switch (evt)
        {
            case ClientConnectionEvent.OPENED:
                Notify($"主站 {connection.RemoteEndpoint} 已接入");
                SetState(LinkState.Online);
                break;
            case ClientConnectionEvent.ACTIVE:
                Notify("数据传输已激活");
                break;
            case ClientConnectionEvent.CLOSED:
                Notify($"主站 {connection.RemoteEndpoint} 已断开，继续监听");
                SetState(LinkState.Starting);
                break;
        }
    }

    private void SendEndOfInitialization()
    {
        if (_server is null) return;
        var asdu = new ASDU(AppParams, CauseOfTransmission.INITIALIZED, false, false,
            (byte)Cfg.SourceAddress, Cfg.CommonAddress, false);
        asdu.AddInformationObject(new EndOfInitialization(0));
        _server.EnqueueASDU(asdu);
        Log(FrameDirection.Tx, "初始化结束 M_EI_NA_1 COI=0", asdu.AsByteArray());
    }

    private void PushToMaster(PointItem point)
    {
        if (!_running || _server is null || _server.OpenConnections == 0) return;
        var asdu = BuildSinglePointAsdu(point.IoA, CauseOfTransmission.SPONTANEOUS);
        if (asdu is null) return;
        _server.EnqueueASDU(asdu);
        Log(FrameDirection.Tx, $"主动上送 IOA={point.IoA} = {point.Value}", asdu.AsByteArray());
    }
}
