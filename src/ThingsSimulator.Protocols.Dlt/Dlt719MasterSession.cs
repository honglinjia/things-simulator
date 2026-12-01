using System.Globalization;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.IEC60870;

namespace ThingsSimulator.Protocols.Dlt;

/// <summary>DL/T 719-2000 电能累计量主站会话。</summary>
public sealed class Dlt719MasterSession : DltFt12SessionBase, IMasterSession
{
    private readonly Dlt719Config _cfg;
    private PeriodicTimer? _pollTimer;
    private Task? _pollTask;
    private IecFt12Link? _link;

    public Dlt719MasterSession(SessionConfig config) : base(config) => _cfg = (Dlt719Config)config;

    protected override int AddressLength => 1;
    protected override int OwnAddress => _cfg.LinkPeerAddress;
    protected override int PeerAddress => _cfg.LinkOwnAddress;
    protected override bool SingleCharAck => true;
    protected override int Port => _cfg.Port;
    protected override string Host => _cfg.Host;
    protected override string LocalAddress => _cfg.LocalAddress;
    protected override TransportMode Transport => _cfg.Transport;
    protected override bool IsSerial => _cfg.Transport == TransportMode.Serial;
    protected override string SerialPortName => _cfg.SerialPort;
    protected override int SerialBaudRate => _cfg.BaudRate;
    protected override int SerialDataBits => _cfg.DataBits;
    protected override int SerialStopBits => _cfg.StopBits;
    protected override string SerialParity => _cfg.Parity;

    public override async Task StartAsync()
    {
        if (State != LinkState.Offline) return;
        State = LinkState.Starting;
        _link = await ConnectAsMasterAsync();
        if (_link is null) { State = LinkState.Fault; return; }
        Log(FrameDirection.Info, $"719 主站链路建立，召唤累计量（{_cfg.AccountingPeriod}）");
        if (_cfg.AutoPoll)
        {
            _pollTimer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Max(200, _cfg.PollIntervalMs)));
            _pollTask = Task.Run(PollLoopAsync);
        }
        else await SendCounterInterrogationAsync();
    }

    public override async Task StopAsync()
    {
        _pollTimer?.Dispose(); _pollTimer = null;
        if (_pollTask is not null) { try { await _pollTask; } catch { } _pollTask = null; }
        _link = null;
        CloseAllLinks();
    }

    private async Task PollLoopAsync()
    {
        try
        {
            while (_pollTimer is not null && await _pollTimer.WaitForNextTickAsync())
                await SendCounterInterrogationAsync();
        }
        catch (OperationCanceledException) { }
    }

    protected override void OnAsdu(byte[] asdu)
    {
        var parsed = Dlt719Spec.Asdu.Decode(asdu);
        if (parsed is null) return;
        Log(FrameDirection.Info, Dlt719Spec.Describe(asdu));
        if (parsed.Type == (byte)Dlt719Spec.Type.M_IT_TA_2 ||
            parsed.Type == (byte)Dlt719Spec.Type.M_IT_TG_2)
        {
            foreach (var (ioa, data) in parsed.Objects)
            {
                var v = Dlt719Spec.Asdu.ParseCounter(data);
                if (v is null) continue;
                var pt = FindPoint(ioa) ?? new PointItem { IoA = ioa, Name = $"累计量 {ioa}", Kind = PointKind.IntegratedTotal };
                pt.Kind = PointKind.IntegratedTotal;
                pt.Value = Dlt719Spec.FormatValue(v.Value.Value);
                pt.Good = !v.Value.Invalid;
                pt.Time = v.Value.Time;
                pt.Source = "719 累计量上送";
                ApplyPoint(pt);
            }
        }
        else if (parsed.Type == (byte)Dlt719Spec.Type.M_TI_TA_2 && parsed.Objects.Count > 0)
            Log(FrameDirection.Info, $"系统时间 {Dlt719Spec.DecodeCp40(parsed.Objects[0].Data.AsSpan(0, Math.Min(5, parsed.Objects[0].Data.Length))):HH:mm:ss}");
    }

    // ---------------------------------------------------------------- IMasterSession

    public Task SendInterrogationAsync(byte qoi = 20) => SendCounterInterrogationAsync();

    public Task SendCounterInterrogationAsync()
    {
        var asdu = Dlt719Spec.Asdu.Create((byte)Dlt719Spec.Type.C_CI_NA_2, 5, _cfg.CommonAddress);
        // QCC: R=0, QOI=0（全部累计时段）
        asdu.Objects.Add((0, [0x00]));
        var link = _link ?? Links.FirstOrDefault();
        if (link is null) { Notify("链路未建立"); return Task.CompletedTask; }
        link.SendAsdu(asdu.Encode(), _cfg.LinkOwnAddress, requireConfirm: true);
        Log(FrameDirection.Tx, "读最旧累计时段累计量 C_CI_NA_2", asdu.Encode());
        return Task.CompletedTask;
    }

    public Task SendReadAsync(int ioa)
    {
        var asdu = Dlt719Spec.Asdu.Create((byte)Dlt719Spec.Type.C_RD_NA_2, 5, _cfg.CommonAddress);
        asdu.Objects.Add((ioa, []));
        (_link ?? Links.FirstOrDefault())?.SendAsdu(asdu.Encode(), _cfg.LinkOwnAddress, true);
        return Task.CompletedTask;
    }

    public Task SendClockSyncAsync()
    {
        var asdu = Dlt719Spec.Asdu.Create((byte)Dlt719Spec.Type.C_TI_NA_2, 8, _cfg.CommonAddress);
        asdu.Objects.Add((0, []));
        (_link ?? Links.FirstOrDefault())?.SendAsdu(asdu.Encode(), _cfg.LinkOwnAddress, true);
        return Task.CompletedTask;
    }

    public Task SendSingleCommandAsync(int ioa, bool on, bool select = false) =>
        throw new NotSupportedException("719 电能累计量规约不支持单点命令");

    public Task SendDoubleCommandAsync(int ioa, int state, bool select = false) =>
        throw new NotSupportedException("719 电能累计量规约不支持双点命令");

    public Task SendSetpointNormalizedAsync(int ioa, float value, bool select = false) =>
        throw new NotSupportedException("719 电能累计量规约不支持设点命令");

    public Task SendSetpointScaledAsync(int ioa, int value, bool select = false) =>
        throw new NotSupportedException("719 电能累计量规约不支持设点命令");

    public Task SendSetpointShortAsync(int ioa, float value, bool select = false) =>
        throw new NotSupportedException("719 电能累计量规约不支持设点命令");
}
