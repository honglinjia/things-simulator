using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.IEC60870;

namespace ThingsSimulator.Protocols.Dlt;

/// <summary>DL/T 667-1999 继电保护接口主站会话。</summary>
public sealed class Dlt667MasterSession : DltFt12SessionBase, IMasterSession
{
    private readonly Dlt667Config _cfg;
    private PeriodicTimer? _pollTimer;
    private Task? _pollTask;
    private IecFt12Link? _link;

    public Dlt667MasterSession(SessionConfig config) : base(config) => _cfg = (Dlt667Config)config;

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
        Log(FrameDirection.Info, $"667 主站链路建立，FUN={_cfg.FunctionType:X2}");
        if (_cfg.AutoPoll)
        {
            _pollTimer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Max(200, _cfg.PollIntervalMs)));
            _pollTask = Task.Run(PollLoopAsync);
        }
        else await SendInterrogationAsync();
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
                await SendInterrogationAsync();
        }
        catch (OperationCanceledException) { }
    }

    protected override void OnAsdu(byte[] asdu)
    {
        var a = Dlt667Spec.Asdu.Decode(asdu);
        if (a is null) return;
        Log(FrameDirection.Info, Dlt667Spec.Describe(asdu));
        int ioa = Dlt667Spec.MakeIoa(a.Fun, a.Inf);

        if (a.Type == (byte)Dlt667Spec.Type.M_MEI_NA_3)
        {
            var v = Dlt667Spec.ParseMei(a.Data);
            if (v is null) return;
            var pt = FindPoint(ioa) ?? new PointItem { IoA = ioa, Name = $"测量 {a.Fun:X2}:{a.Inf}", Kind = PointKind.Scaled };
            pt.Value = v.Value.Value.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            pt.Good = (v.Value.Qds & 0x80) == 0;
            pt.Time = DateTime.Now; pt.Source = "667 测量值 I";
            ApplyPoint(pt);
        }
        else if (a.Type == (byte)Dlt667Spec.Type.M_MEII_NA_3)
        {
            var v = Dlt667Spec.ParseMeIeee(a.Data);
            if (v is null) return;
            var pt = FindPoint(ioa) ?? new PointItem { IoA = ioa, Name = $"测量 {a.Fun:X2}:{a.Inf}", Kind = PointKind.Float };
            pt.Value = v.Value.Value.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            pt.Good = (v.Value.Qds & 0x80) == 0;
            pt.Time = DateTime.Now; pt.Source = "667 测量值 II";
            ApplyPoint(pt);
        }
        else if (a.Type == (byte)Dlt667Spec.Type.M_TTM_TA_3)
        {
            var v = Dlt667Spec.ParseTtm(a.Data);
            if (v is null) return;
            var pt = FindPoint(ioa) ?? new PointItem { IoA = ioa, Name = $"信号 {a.Fun:X2}:{a.Inf}", Kind = PointKind.Boolean };
            pt.Value = v.Value.On ? "合" : "分";
            pt.Good = true; pt.Time = v.Value.Time; pt.Source = "667 带时标报文";
            ApplyPoint(pt);
        }
    }

    // ---------------------------------------------------------------- IMasterSession

    public Task SendInterrogationAsync(byte qoi = 20)
    {
        var a = Dlt667Spec.Asdu.Create((byte)Dlt667Spec.Type.C_IGI_NA_3, 9, (byte)_cfg.CommonAddress, 0xFF, 0x00,
            [(byte)_cfg.ScanNumber]);
        Send(a, "总查询启动 C_IGI_NA_3");
        _cfg.ScanNumber = (byte)((_cfg.ScanNumber + 1) & 0xFF);
        return Task.CompletedTask;
    }

    public Task SendCounterInterrogationAsync() => SendInterrogationAsync();

    public Task SendClockSyncAsync()
    {
        var a = Dlt667Spec.Asdu.Create((byte)Dlt667Spec.Type.C_SYN_TA_3, 8, (byte)_cfg.CommonAddress, 0xFE, 0x00,
            IecTime.Encode(DateTime.Now));
        Send(a, "时间同步 C_SYN_TA_3");
        return Task.CompletedTask;
    }

    public Task SendReadAsync(int ioa)
    {
        var a = Dlt667Spec.Asdu.Create(0x0A, 5, (byte)_cfg.CommonAddress,
            Dlt667Spec.FunOf(ioa), Dlt667Spec.InfOf(ioa));
        Send(a, "读通用数据");
        return Task.CompletedTask;
    }

    public Task SendSingleCommandAsync(int ioa, bool on, bool select = false)
    {
        var a = Dlt667Spec.Asdu.Create((byte)Dlt667Spec.Type.C_GRC_NA_3, 31, (byte)_cfg.CommonAddress,
            Dlt667Spec.FunOf(ioa), Dlt667Spec.InfOf(ioa),
            Dlt667Spec.BuildCommand(select ? "SET" : (on ? "合闸" : "分闸"), on ? "1" : "0"));
        Send(a, $"通用命令 {(select ? "预置" : "执行")}");
        return Task.CompletedTask;
    }

    public Task SendDoubleCommandAsync(int ioa, int state, bool select = false) =>
        SendSingleCommandAsync(ioa, state >= 1, select);

    public Task SendSetpointNormalizedAsync(int ioa, float value, bool select = false) =>
        SendSingleCommandAsync(ioa, value >= 0.5f, true);

    public Task SendSetpointScaledAsync(int ioa, int value, bool select = false) =>
        SendSingleCommandAsync(ioa, value >= 1, true);

    public Task SendSetpointShortAsync(int ioa, float value, bool select = false) =>
        SendSingleCommandAsync(ioa, value >= 0.5f, true);

    private void Send(Dlt667Spec.Asdu a, string text)
    {
        var bytes = a.Encode();
        (_link ?? Links.FirstOrDefault())?.SendAsdu(bytes, _cfg.LinkOwnAddress, requireConfirm: true);
        Log(FrameDirection.Tx, text, bytes);
    }
}
