using System.Net;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.IEC60870;

/// <summary>
/// IEC 60870-5-104 从站（TCP 服务端 + 点位模拟器，自研栈）。
/// 对短时间窗内主站重发的同一条遥控/设点命令做去重：只执行一次，仍回 ACT_CON，
/// 避免链路抖动或重连后的重复下发造成二次动作。
/// </summary>
public sealed class Iec104SlaveSession : IecSessionBase, ISlaveSession
{
    /// <summary>命令去重时间窗（毫秒）：相同类型/公共地址/对象/数据的命令在此窗口内只执行一次。</summary>
    public const int CommandDedupWindowMs = 3_000;

    private readonly Dictionary<string, long> _recentCommands = new();
    private Iec104Server? _server;
    private bool _running;
    private Task? _simTask;

    public Iec104SlaveSession(SessionConfig config) : base(config) { }

    public event EventHandler<CommandReceived>? CommandReceived;

    public override Task StartAsync()
    {
        try
        {
            _server = new Iec104Server(
                string.IsNullOrWhiteSpace(Cfg.LocalAddress) || Cfg.LocalAddress == "0.0.0.0"
                    ? IPAddress.Any : IPAddress.Parse(Cfg.LocalAddress),
                Cfg.Port,
                new Iec104ApciParameters(Cfg.T0, Cfg.T1, Cfg.T2, Cfg.T3, Cfg.K, Cfg.W),
                AppParams);
            _server.Notice += Notify;
            _server.ClientConnected += link =>
            {
                link.RawReceived += raw => Log(FrameDirection.Rx, "APCI 原始帧", raw);
                link.RawSent += raw => Log(FrameDirection.Tx, "APCI 原始帧", raw);
                link.Notice += Notify;
                link.AsduReceived += (_, asdu) => { if (asdu is not null) OnAsduReceived(link, asdu); };
                link.Activated += () =>
                {
                    Notify($"主站 {link.Peer} 数据传输已激活");
                    // 初始化结束必须在链路激活、有接收方后再发，否则 Enqueue 无处投递。
                    if (Cfg.SendEndOfInit) SendEndOfInitialization();
                };
                link.Closed += () =>
                {
                    if (_running) { SetState(LinkState.Starting); Notify($"主站 {link.Peer} 已断开，继续监听"); }
                };
                SetState(LinkState.Online);
                Notify($"主站 {link.Peer} 已接入");
            };
            _server.Start();
            _running = true;
            SetState(LinkState.Online);
            Notify($"已监听 {Cfg.LocalAddress}:{Cfg.Port}");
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
        lock (_recentCommands) _recentCommands.Clear();
        try { _server?.Dispose(); } catch { }
        _server = null;
        _simTask = null;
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

    private void OnAsduReceived(Iec104Link link, IecAsdu asdu)
    {
        var raw = asdu.Encode(AppParams);
        switch (asdu.TypeId)
        {
            case IecTypeId.C_IC_NA_1:
            {
                byte qoi = asdu.Objects.Count > 0 && asdu.Objects[0].Data.Length > 0 ? asdu.Objects[0].Data[0] : (byte)0;
                Log(FrameDirection.Rx, $"总召唤请求 QOI={qoi} CA={asdu.Ca}", raw);
                foreach (var asduOut in BuildPointAsdus(IecCot.INTERROGATED_BY_STATION))
                {
                    link.SendAsdu(asduOut);
                    Log(FrameDirection.Tx, $"总召唤响应 {asduOut.TypeId} × {asduOut.Count}", asduOut.Encode(AppParams));
                }
                var term = new IecAsdu(IecTypeId.C_IC_NA_1, IecCot.ACTIVATION_TERMINATION,
                    AppParams, Cfg.CommonAddress, (byte)Cfg.SourceAddress);
                term.Add(0, IecElements.Interrogation((byte)Cfg.Qoi));
                link.SendAsdu(term);
                Notify($"已响应总召唤（QOI={qoi}）");
                break;
            }
            case IecTypeId.C_RD_NA_1:
            {
                int ioa = asdu.Objects.Count > 0 ? asdu.Objects[0].IoA : 0;
                Log(FrameDirection.Rx, $"读请求 IOA={ioa}", raw);
                var frame = BuildSinglePointAsdu(ioa, IecCot.REQUEST);
                if (frame is not null)
                {
                    link.SendAsdu(frame);
                    Log(FrameDirection.Tx, $"读响应 IOA={ioa}", frame.Encode(AppParams));
                }
                break;
            }
            case IecTypeId.C_CS_NA_1:
            {
                var time = asdu.Objects.Count > 0 ? IecTime.Decode(asdu.Objects[0].Data) : DateTime.Now;
                Log(FrameDirection.Rx, $"时钟同步 {time:yyyy-MM-dd HH:mm:ss}", raw);
                Notify($"时钟同步：{time:yyyy-MM-dd HH:mm:ss}");
                // 时钟同步按规范回 ACT_CON，包含原时标。
                var ack = new IecAsdu(IecTypeId.C_CS_NA_1, IecCot.ACTIVATION_CON,
                    AppParams, Cfg.CommonAddress, (byte)Cfg.SourceAddress);
                if (asdu.Objects.Count > 0) ack.Add(asdu.Objects[0].IoA, asdu.Objects[0].Data);
                link.SendAsdu(ack);
                break;
            }
            case IecTypeId.C_CI_NA_1:
            {
                Log(FrameDirection.Rx, "电度总召请求", raw);
                var ack = new IecAsdu(IecTypeId.C_CI_NA_1, IecCot.ACTIVATION_CON,
                    AppParams, Cfg.CommonAddress, (byte)Cfg.SourceAddress);
                ack.Add(0, [0]);
                link.SendAsdu(ack);
                break;
            }
            case IecTypeId.C_SC_NA_1:
            case IecTypeId.C_DC_NA_1:
            case IecTypeId.C_LC_NA_1:
            case IecTypeId.C_SE_NA_1:
            case IecTypeId.C_SE_NB_1:
            case IecTypeId.C_SE_NC_1:
            case IecTypeId.C_SC_TA_1:
            case IecTypeId.C_DC_TA_1:
            case IecTypeId.C_SE_TA_1:
            case IecTypeId.C_SE_TB_1:
            case IecTypeId.C_SE_TC_1:
                HandleCommand(link, asdu, raw);
                break;
        }
    }

    private void HandleCommand(Iec104Link link, IecAsdu asdu, byte[] raw)
    {
        Log(FrameDirection.Rx, $"命令 ASDU {asdu.TypeId} · COT={(byte)asdu.Cot}", raw);
        string signature = CommandSignature(asdu);
        if (IsDuplicateCommand(signature))
        {
            Notify($"重复命令已去重（{asdu.TypeId} · CA={asdu.Ca}），不重复执行，仅回 ACT_CON");
            SendActivationConfirm(link, asdu);
            return;
        }
        bool handled = false;
        foreach (var obj in asdu.Objects)
        {
            var parsed = IecElements.ParseCommand(asdu, obj);
            if (parsed is null) continue;
            var (kind, value) = parsed.Value;
            var val = value;
            if (asdu.TypeId == IecTypeId.C_SC_NA_1 || asdu.TypeId == IecTypeId.C_SC_TA_1)
                SetLocalValue(obj.IoA, IecAsduCodec.IsOn(value) ? "合" : "分");
            else if (asdu.TypeId == IecTypeId.C_DC_NA_1 || asdu.TypeId == IecTypeId.C_DC_TA_1)
                SetLocalValue(obj.IoA, value == "合闸" ? "合" : "分");
            else
                SetLocalValue(obj.IoA, value);

            CommandReceived?.Invoke(this, new CommandReceived(obj.IoA, kind, val, DateTime.Now));
            handled = true;
        }
        if (handled) SendActivationConfirm(link, asdu);
    }

    private void SendActivationConfirm(Iec104Link link, IecAsdu asdu)
    {
        var ack = new IecAsdu(asdu.TypeId, IecCot.ACTIVATION_CON,
            AppParams, Cfg.CommonAddress, (byte)Cfg.SourceAddress);
        foreach (var obj in asdu.Objects) ack.Add(obj.IoA, obj.Data);
        link.SendAsdu(ack);
    }

    private static string CommandSignature(IecAsdu asdu)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append((byte)asdu.TypeId).Append(':').Append(asdu.Ca);
        foreach (var obj in asdu.Objects)
        {
            sb.Append('|').Append(obj.IoA).Append(':').Append(Convert.ToHexString(obj.Data));
        }
        return sb.ToString();
    }

    private bool IsDuplicateCommand(string signature)
    {
        long now = DateTime.UtcNow.Ticks;
        lock (_recentCommands)
        {
            foreach (var key in _recentCommands
                         .Where(kv => TimeSpan.FromTicks(now - kv.Value).TotalMilliseconds > CommandDedupWindowMs)
                         .Select(kv => kv.Key).ToList())
                _recentCommands.Remove(key);
            if (_recentCommands.ContainsKey(signature)) return true;
            if (_recentCommands.Count >= 256) _recentCommands.Clear();
            _recentCommands[signature] = now;
            return false;
        }
    }

    private void SendEndOfInitialization()
    {
        if (_server is null) return;
        var asdu = new IecAsdu(IecTypeId.M_EI_NA_1, IecCot.INITIALIZED,
            AppParams, Cfg.CommonAddress, (byte)Cfg.SourceAddress);
        asdu.Add(0, IecElements.EndOfInit());
        _server.Enqueue(asdu);
        Log(FrameDirection.Tx, "初始化结束 M_EI_NA_1 COI=0", asdu.Encode(AppParams));
    }

    private void PushToMaster(PointItem point)
    {
        if (!_running || _server is null || _server.ActiveCount == 0) return;
        var asdu = BuildSinglePointAsdu(point.IoA, IecCot.SPONTANEOUS);
        if (asdu is null) return;
        _server.Enqueue(asdu);
        Log(FrameDirection.Tx, $"主动上送 IOA={point.IoA} = {point.Value}", asdu.Encode(AppParams));
    }
}
