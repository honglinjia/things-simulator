using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.IEC60870;

/// <summary>
/// IEC 60870-5-104 主站（TCP 客户端，自研 APCI/ASDU 栈）。
/// 断线后按指数退避自动重连；重连并收到 STARTDT CON 后立即补发总召唤并恢复周期总召唤。
/// </summary>
public sealed class Iec104MasterSession : IecSessionBase, IMasterSession
{
    private const int MaxReconnectBackoffMs = 30_000;

    private readonly object _gate = new();
    private Iec104Link? _link;
    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private Task? _reconnectTask;
    private int _reconnectAttempt;

    public Iec104MasterSession(SessionConfig config) : base(config) { }

    public override async Task StartAsync()
    {
        StopCore();
        var cts = new CancellationTokenSource();
        lock (_gate) _cts = cts;
        SetState(LinkState.Starting);
        bool connected = await TryConnectAsync(cts.Token);
        if (!connected && Cfg.AutoReconnect && !cts.Token.IsCancellationRequested)
            StartReconnectLoop(cts.Token);
    }

    private async Task<bool> TryConnectAsync(CancellationToken token)
    {
        try
        {
            SetState(LinkState.Starting);
            Notify($"正在连接 {Cfg.Host}:{Cfg.Port}");
            var link = await Iec104Link.ConnectAsync(Cfg.Host, Cfg.Port,
                new Iec104ApciParameters(Cfg.T0, Cfg.T1, Cfg.T2, Cfg.T3, Cfg.K, Cfg.W), AppParams);
            if (token.IsCancellationRequested)
            {
                link.Dispose();
                return false;
            }
            Attach(link, token);
            Volatile.Write(ref _link, link);
            Interlocked.Exchange(ref _reconnectAttempt, 0);
            // 握手帧在事件订阅完成后再发，保证 STARTDT 能被报文区捕获。
            link.SendControl(Iec104Frame.StartDtAct);
            return true;
        }
        catch (Exception ex)
        {
            SetState(LinkState.Fault);
            Notify($"连接失败：{ex.Message}");
            return false;
        }
    }

    private void Attach(Iec104Link link, CancellationToken token)
    {
        link.RawReceived += raw => Log(FrameDirection.Rx, "APCI 原始帧", raw);
        link.RawSent += raw => Log(FrameDirection.Tx, "APCI 原始帧", raw);
        link.Notice += Notify;
        link.AsduReceived += OnAsduReceived;
        link.Activated += () =>
        {
            if (!ReferenceEquals(Volatile.Read(ref _link), link)) return;
            Interlocked.Exchange(ref _reconnectAttempt, 0);
            SetState(LinkState.Online);
            Notify("TCP 链路已建立并激活（STARTDT 已确认）");
            if (Cfg.AutoInterrogation)
            {
                // 链路首次建立或恢复后立即补一次总召唤，随后进入周期总召唤
                _ = SendInterrogationAfterDelayAsync(token);
                EnsureInterrogationLoop(token);
            }
        };
        link.Closed += () =>
        {
            if (!ReferenceEquals(Interlocked.CompareExchange(ref _link, null, link), link)) return;
            if (token.IsCancellationRequested) return;
            SetState(LinkState.Starting);
            Notify("链路已断开" + (Cfg.AutoReconnect ? "，将自动重连" : string.Empty));
            if (Cfg.AutoReconnect) StartReconnectLoop(token);
        };
    }

    private async Task SendInterrogationAfterDelayAsync(CancellationToken token)
    {
        try
        {
            if (Cfg.InterrogationDelayMs > 0) await Task.Delay(Math.Max(0, Cfg.InterrogationDelayMs), token);
            if (token.IsCancellationRequested) return;
            await SendInterrogationAsync((byte)Cfg.Qoi);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Notify($"总召唤发送失败：{ex.Message}"); }
    }

    private void StartReconnectLoop(CancellationToken token)
    {
        lock (_gate)
        {
            if (_reconnectTask is not null && !_reconnectTask.IsCompleted) return;
            Task? task = null;
            task = Task.Run(async () =>
            {
                try
                {
                    while (!token.IsCancellationRequested)
                    {
                        if (Volatile.Read(ref _link) is not null) return;
                        int baseDelay = Math.Max(200, Cfg.ReconnectDelayMs);
                        int attempt = Interlocked.Increment(ref _reconnectAttempt);
                        int delay = (int)Math.Min(MaxReconnectBackoffMs, baseDelay * Math.Pow(2, Math.Min(6, attempt - 1)));
                        Notify($"将在 {delay} ms 后尝试第 {attempt} 次重连");
                        await Task.Delay(delay, token);
                        if (Volatile.Read(ref _link) is not null) return;
                        if (await TryConnectAsync(token)) return;
                    }
                }
                catch (OperationCanceledException) { }
                finally
                {
                    lock (_gate) { if (ReferenceEquals(_reconnectTask, task)) _reconnectTask = null; }
                }
            }, token);
            _reconnectTask = task;
        }
    }

    private void EnsureInterrogationLoop(CancellationToken token)
    {
        lock (_gate)
        {
            if (_loopTask is not null && !_loopTask.IsCompleted) return;
            _loopTask = Task.Run(async () =>
            {
                try
                {
                    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, Cfg.InterrogationPeriodSec)));
                    while (await timer.WaitForNextTickAsync(token))
                    {
                        var link = Volatile.Read(ref _link);
                        if (link is null || !link.IsActive) continue; // 断线期间跳过，重连激活后由 Activated 立即补发
                        try { await SendInterrogationAsync((byte)Cfg.Qoi); }
                        catch { /* 链路瞬时不可用，等待下个周期 */ }
                    }
                }
                catch (OperationCanceledException) { }
            }, token);
        }
    }

    public override Task StopAsync()
    {
        StopCore();
        return Task.CompletedTask;
    }

    private void StopCore()
    {
        CancellationTokenSource? cts;
        Iec104Link? link;
        lock (_gate)
        {
            cts = _cts;
            _cts = null;
            link = _link;
            _link = null;
            _loopTask = null;
            _reconnectTask = null;
        }
        try { cts?.Cancel(); } catch { }
        cts?.Dispose();
        try { link?.SendControl(Iec104Frame.StopDtAct); } catch { }
        try { link?.Dispose(); } catch { }
        Interlocked.Exchange(ref _reconnectAttempt, 0);
        SetState(LinkState.Offline);
    }

    private void SendCommand(IecTypeId type, int ioa, byte[] data, string text)
    {
        var link = EnsureConnected();
        var asdu = new IecAsdu(type, IecCot.ACTIVATION, AppParams, Cfg.CommonAddress, (byte)Cfg.SourceAddress);
        asdu.Add(ioa, data);
        link.SendAsdu(asdu);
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

    private Iec104Link EnsureConnected()
    {
        var link = Volatile.Read(ref _link);
        if (link is null || !link.IsConnected) throw new InvalidOperationException("会话尚未启动或链路已断开");
        return link;
    }
}
