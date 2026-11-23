using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.IEC60870;

/// <summary>IEC 60870-5-104 主站（TCP 客户端，自研 APCI/ASDU 栈）。</summary>
public sealed class Iec104MasterSession : IecSessionBase, IMasterSession
{
    private Iec104Link? _link;
    private Task? _autoInterrogationTask;

    public Iec104MasterSession(SessionConfig config) : base(config) { }

    public override async Task StartAsync()
    {
        try
        {
            SetState(LinkState.Starting);
            Notify($"正在连接 {Cfg.Host}:{Cfg.Port}");
            var link = await Iec104Link.ConnectAsync(Cfg.Host, Cfg.Port,
                new Iec104ApciParameters(Cfg.T0, Cfg.T1, Cfg.T2, Cfg.T3, Cfg.K, Cfg.W), AppParams);
            link.RawReceived += raw => Log(FrameDirection.Rx, "APCI 原始帧", raw);
            link.RawSent += raw => Log(FrameDirection.Tx, "APCI 原始帧", raw);
            link.Notice += Notify;
            link.AsduReceived += OnAsduReceived;
            link.Activated += () =>
            {
                SetState(LinkState.Online);
                Notify("TCP 链路已建立");
                if (Cfg.AutoInterrogation) StartAutoInterrogation();
            };
            link.Closed += () =>
            {
                if (ReferenceEquals(_link, link))
                {
                    _link = null;
                    SetState(LinkState.Starting);
                    Notify("链路已断开");
                    if (Cfg.AutoReconnect) _ = ReconnectAsync();
                }
            };
            _link = link;
            // 握手帧在事件订阅完成后再发，保证 STARTDT 能被报文区捕获。
            link.SendControl(Iec104Frame.StartDtAct);
            SetState(LinkState.Online);
        }
        catch (Exception ex)
        {
            SetState(LinkState.Fault);
            Notify($"连接失败：{ex.Message}");
        }
    }

    private async Task ReconnectAsync()
    {
        var delay = Math.Max(200, Cfg.ReconnectDelayMs);
        while (_autoInterrogationTask is not null || State != LinkState.Offline)
        {
            await Task.Delay(delay);
            if (_link is not null || State == LinkState.Offline) return;
            await StartAsync();
            if (_link is not null) return;
        }
    }

    public override Task StopAsync()
    {
        _autoInterrogationTask = null;
        var link = _link;
        _link = null;
        try { link?.SendControl(Iec104Frame.StopDtAct); } catch { }
        try { link?.Dispose(); } catch { }
        SetState(LinkState.Offline);
        return Task.CompletedTask;
    }

    private void SendCommand(IecTypeId type, int ioa, byte[] data, string text)
    {
        EnsureConnected();
        var asdu = new IecAsdu(type, IecCot.ACTIVATION, AppParams, Cfg.CommonAddress, (byte)Cfg.SourceAddress);
        asdu.Add(ioa, data);
        _link!.SendAsdu(asdu);
        Log(FrameDirection.Tx, text);
    }

    public Task SendInterrogationAsync(byte qoi)
    {
        SendCommand(IecTypeId.C_IC_NA_1, 0, IecElements.Interrogation(qoi),
            $"总召唤 C_IC_NA_1 QOI={qoi} CA={Cfg.CommonAddress}");
        return Task.CompletedTask;
    }

    public Task SendReadAsync(int ioa)
    {
        SendCommand(IecTypeId.C_RD_NA_1, ioa, [], $"读命令 C_RD_NA_1 IOA={ioa}");
        return Task.CompletedTask;
    }

    public Task SendSingleCommandAsync(int ioa, bool on, bool select = false)
    {
        SendCommand(IecTypeId.C_SC_NA_1, ioa, IecElements.Single(on, select),
            $"单点命令 C_SC_NA_1 IOA={ioa} 值={(on ? "合" : "分")} 预选={select}");
        return Task.CompletedTask;
    }

    public Task SendDoubleCommandAsync(int ioa, int state, bool select = false)
    {
        SendCommand(IecTypeId.C_DC_NA_1, ioa, IecElements.Double(state, select),
            $"双点命令 C_DC_NA_1 IOA={ioa} 状态={state} 预选={select}");
        return Task.CompletedTask;
    }

    public Task SendSetpointNormalizedAsync(int ioa, float value, bool select = false)
    {
        SendCommand(IecTypeId.C_SE_NA_1, ioa, IecElements.SetpointNormalized(value, select),
            $"归一化设点 C_SE_NA_1 IOA={ioa} 值={value:F5} 预选={select}");
        return Task.CompletedTask;
    }

    public Task SendSetpointScaledAsync(int ioa, int value, bool select = false)
    {
        SendCommand(IecTypeId.C_SE_NB_1, ioa, IecElements.SetpointScaled(value, select),
            $"标度化设点 C_SE_NB_1 IOA={ioa} 值={value} 预选={select}");
        return Task.CompletedTask;
    }

    public Task SendSetpointShortAsync(int ioa, float value, bool select = false)
    {
        SendCommand(IecTypeId.C_SE_NC_1, ioa, IecElements.SetpointShort(value, select),
            $"浮点设点 C_SE_NC_1 IOA={ioa} 值={value:F3} 预选={select}");
        return Task.CompletedTask;
    }

    public Task SendCounterInterrogationAsync()
    {
        SendCommand(IecTypeId.C_CI_NA_1, 0, [0], $"电度总召 C_CI_NA_1 CA={Cfg.CommonAddress}");
        return Task.CompletedTask;
    }

    public Task SendClockSyncAsync()
    {
        var now = DateTime.Now;
        SendCommand(IecTypeId.C_CS_NA_1, 0, IecElements.ClockSync(now),
            $"时钟同步 C_CS_NA_1 {now:HH:mm:ss.fff}");
        return Task.CompletedTask;
    }

    private void OnAsduReceived(Iec104Frame frame, IecAsdu? asdu)
    {
        if (asdu is null) return;
        try
        {
            ApplyPoints(IecAsduCodec.Decode(asdu, AppParams));
            var raw = asdu.Encode(AppParams);
            Log(FrameDirection.Rx,
                $"ASDU {asdu.TypeId} · COT={(byte)asdu.Cot} · CA={asdu.Ca} · 元素={asdu.Count}", raw);
        }
        catch (Exception ex) { Notify($"解析 ASDU 失败：{ex.Message}"); }
    }

    private void StartAutoInterrogation()
    {
        if (_autoInterrogationTask is not null) return;
        _autoInterrogationTask = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(Math.Max(0, Cfg.InterrogationDelayMs));
                using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, Cfg.InterrogationPeriodSec)));
                while (_link is not null)
                {
                    try { await SendInterrogationAsync((byte)Cfg.Qoi); }
                    catch { /* 链路瞬时不可用，等待下个周期 */ }
                    await timer.WaitForNextTickAsync();
                }
            }
            catch (OperationCanceledException) { /* 停止 */ }
        });
    }

    private void EnsureConnected()
    {
        if (_link is null) throw new InvalidOperationException("会话尚未启动");
    }
}
