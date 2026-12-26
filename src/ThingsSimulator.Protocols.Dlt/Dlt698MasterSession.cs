using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Protocols.Dlt;

/// <summary>
/// 698 主站（客户机）：按 OAD 读取/设置终端对象属性，支持周期轮询、系统对时、
/// PIID 匹配、断线指数退避重连与链路恢复后自动重启轮询。
/// </summary>
public sealed class Dlt698MasterSession : Dlt698SessionBase, IDlt698MasterSession
{
    private const int MaxReconnectBackoffMs = 30_000;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dlt698Link? _link;
    private CancellationTokenSource? _cts;
    private Task? _pollTask;
    private Task? _reconnectTask;
    private volatile bool _running;
    private byte _piid;
    private int _reconnectAttempt;

    public Dlt698MasterSession(SessionConfig config) : base(config) { }

    /// <summary>当前链路是否已连接（供诊断与测试断言）。</summary>
    public bool IsLinkUp => _link is not null && _running;

    public override async Task StartAsync()
    {
        StopCore();
        _cts = new CancellationTokenSource();
        _running = true;
        SetState(LinkState.Starting);
        if (!await TryConnectAsync(_cts.Token))
        {
            SetState(LinkState.Fault);
            if (Cfg.AutoReconnect) StartReconnectLoop();
        }
    }

    private async Task<bool> TryConnectAsync(CancellationToken token)
    {
        var link = new Dlt698Link();
        try
        {
            if (Cfg.Transport == TransportMode.Tcp)
            {
                if (!await link.ConnectAsync(Cfg)) throw new IOException($"无法连接 {Cfg.Host}:{Cfg.Port}");
                Notify($"698 主站已连接 {Cfg.Host}:{Cfg.Port}，目标逻辑地址 {LogicAddress}");
            }
            else
            {
                link.OpenSerial(Cfg);
                Notify($"698 主站已打开串口 {Cfg.SerialPort} @ {Cfg.BaudRate} 8N1，目标逻辑地址 {LogicAddress}");
            }
            if (token.IsCancellationRequested) { link.Dispose(); return false; }
            _link = link;
            _reconnectAttempt = 0;
            SetState(LinkState.Online);
            Notify("698 链路就绪");
            if (Cfg.AutoPoll && _pollTask is null) _pollTask = PollLoop(token);
            return true;
        }
        catch (Exception ex)
        {
            link.Dispose();
            Notify($"698 主站连接失败：{ex.Message}");
            return false;
        }
    }

    /// <summary>断线后的重连循环：指数退避（ReconnectDelayMs 起步，翻倍，上限 30s），成功后退出。</summary>
    private void StartReconnectLoop()
    {
        if (_reconnectTask is not null || !_running) return;
        var token = _cts?.Token ?? CancellationToken.None;
        _reconnectTask = Task.Run(async () =>
        {
            while (_running && !token.IsCancellationRequested && _link is null)
            {
                int baseDelay = Math.Max(200, Cfg.ReconnectDelayMs);
                int delay = (int)Math.Min(MaxReconnectBackoffMs, baseDelay * Math.Pow(2, Math.Min(6, _reconnectAttempt)));
                _reconnectAttempt++;
                Notify($"698 主站将在 {delay} ms 后尝试第 {_reconnectAttempt} 次重连");
                try { await Task.Delay(delay, token); }
                catch (OperationCanceledException) { break; }
                if (!_running || _link is not null) break;
                SetState(LinkState.Starting);
                if (await TryConnectAsync(token)) break;
            }
        }, token);
    }

    /// <summary>链路异常断开：释放旧链路，进入离线并触发重连。</summary>
    private void HandleDisconnect(Dlt698Link link, string reason)
    {
        if (!ReferenceEquals(_link, link)) return;
        _link = null;
        link.Dispose();
        _reconnectAttempt = 0;
        if (!_running) return;
        SetState(LinkState.Fault);
        Notify($"698 链路断开：{reason}");
        if (Cfg.AutoReconnect) StartReconnectLoop();
    }

    private async Task PollLoop(CancellationToken token)
    {
        try
        {
            await Task.Delay(Math.Max(100, Math.Min(Cfg.PollIntervalMs, 200)), token);
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Max(200, Cfg.PollIntervalMs)));
            while (!token.IsCancellationRequested && _running)
            {
                try { await timer.WaitForNextTickAsync(token); }
                catch (OperationCanceledException) { break; }
                if (!_running) break;
                if (_link is null) continue; // 断线期间由重连循环接管，恢复后自动继续轮询
                await ReadAllAsync();
            }
        }
        catch (OperationCanceledException) { }
    }

    public async Task ReadAllAsync()
    {
        foreach (var point in Points)
        {
            if (!_running || _link is null) break;
            await ReadObjectAsync(point.IoA);
            try { await Task.Delay(20); } catch (OperationCanceledException) { break; }
        }
    }

    public async Task ReadObjectAsync(int oi) => await RequestAsync(Dlt698Service.GetRequest, oi, Array.Empty<byte>());

    public async Task WriteObjectAsync(int oi, string value) =>
        await RequestAsync(Dlt698Service.SetRequest, oi, Dlt698Framing.EncodeValue(oi, value));

    public async Task SyncTimeAsync() =>
        await RequestAsync(Dlt698Service.SetRequest, Dlt698Framing.ClockOi,
            Dlt698Framing.EncodeValue(Dlt698Framing.ClockOi, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")));

    private byte NextPiid()
    {
        // PIID 低 6 位为服务序号，0..63 循环
        byte next = (byte)(_piid & 0x3F);
        _piid = (byte)((next + 1) & 0x3F);
        return next;
    }

    private async Task RequestAsync(Dlt698Service service, int oi, byte[] payload)
    {
        var link = _link;
        if (!_running || link is null)
        {
            Notify("链路未连接，请先启动（或等待自动重连完成）");
            return;
        }

        await _gate.WaitAsync();
        try
        {
            if (!ReferenceEquals(link, _link)) { Notify("链路已切换，请求取消"); return; }
            var piid = NextPiid();
            var oad = Dlt698Framing.BuildOad(oi);
            var clientAddr = Dlt698Framing.ParseClientAddress(Cfg.ClientAddress);
            var frame = Dlt698Framing.BuildRequest(LogicAddress, clientAddr, service, piid, oad, payload);
            try
            {
                await link.Stream.WriteAsync(frame);
                await link.Stream.FlushAsync();
            }
            catch (Exception ex)
            {
                HandleDisconnect(link, $"发送失败：{ex.Message}");
                return;
            }
            Log(FrameDirection.Tx,
                $"{Dlt698Framing.ServiceName((byte)service)} PIID={piid} OAD={Dlt698Framing.OadText(oad)}", frame);

            var resp = await ReadMatchingResponseAsync(link, service, piid, oad);
            if (resp is null)
            {
                if (ReferenceEquals(link, _link) && _running) Notify($"{Dlt698Framing.ServiceName((byte)service)} 应答超时（PIID={piid}）");
                return;
            }

            Log(FrameDirection.Rx,
                $"{resp.FunctionName} PIID={resp.Piid} OAD={resp.OadText} " +
                (resp.Success ? Dlt698Framing.Describe(resp.Oad, resp.Data) : $"DAR={resp.Dar} {resp.DarText}"), resp.Raw);

            if (!resp.Success)
            {
                Notify($"{Dlt698Framing.ServiceName((byte)service)} 从站拒绝：DAR={resp.Dar}（{resp.DarText}）");
                return;
            }

            if (service == Dlt698Service.GetRequest)
            {
                if (Dlt698Framing.TryDecodeValue(oi, resp.Data, out var value))
                    ApplyReadValue(oi, value);
                else
                    Notify($"应答数据无法按 OI {oi:X4} 解码（长度 {resp.Data.Length}）");
            }
            Notify($"{Dlt698Framing.ServiceName((byte)service)} 成功：{Dlt698Framing.Describe(resp.Oad, resp.Data)}");
        }
        catch (OperationCanceledException) { Notify($"{Dlt698Framing.ServiceName((byte)service)} 已取消"); }
        catch (Exception ex) { Notify($"{Dlt698Framing.ServiceName((byte)service)} 失败：{ex.Message}"); }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// 等待与当前请求 PIID 匹配的应答：过期/不匹配的帧（如上一次超时的迟到应答）记录后丢弃，
    /// 直到超时或链路断开。
    /// </summary>
    private async Task<Dlt698Frame?> ReadMatchingResponseAsync(Dlt698Link link, Dlt698Service service, byte piid, byte[] oad)
    {
        using var timeout = new CancellationTokenSource(Math.Max(100, Cfg.ResponseTimeoutMs));
        bool closed = false;
        while (!timeout.IsCancellationRequested)
        {
            var resp = await Dlt698Link.ReadFrameAsync(link.Stream, timeout.Token,
                () => { closed = true; HandleDisconnect(link, "对端关闭连接"); });
            if (resp is null)
            {
                if (closed) return null;
                if (timeout.IsCancellationRequested) return null;
                continue;
            }
            if (!resp.FromSlave)
            {
                Log(FrameDirection.Rx, "丢弃非从站方向的帧", resp.Raw);
                continue;
            }
            if (resp.Piid != piid || resp.RequestService != (byte)service)
            {
                Log(FrameDirection.Rx,
                    $"丢弃未匹配应答：PIID={resp.Piid}（期望 {piid}）服务={resp.FunctionName}（期望 {Dlt698Framing.ServiceName((byte)service)}）",
                    resp.Raw);
                continue;
            }
            if (!resp.Oad.AsSpan().SequenceEqual(oad))
            {
                Log(FrameDirection.Rx, $"丢弃 OAD 不匹配应答：{resp.OadText}", resp.Raw);
                continue;
            }
            return resp;
        }
        return null;
    }

    private void StopCore()
    {
        _running = false;
        try { _cts?.Cancel(); } catch { /* ignore */ }
        _cts?.Dispose();
        _cts = null;
        var link = _link;
        _link = null;
        link?.Dispose();
        _pollTask = null;
        _reconnectTask = null;
        _reconnectAttempt = 0;
        SetState(LinkState.Offline);
    }

    public override Task StopAsync()
    {
        StopCore();
        return Task.CompletedTask;
    }
}
