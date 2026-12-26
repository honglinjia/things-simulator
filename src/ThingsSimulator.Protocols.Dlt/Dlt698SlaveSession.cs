using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.Dlt;

/// <summary>
/// 698 从站（服务器：采集终端/电能表）：处理 GET/SET 请求、链路心跳，
/// 按 (CA, PIID, 服务, OAD, DATA) 对重复请求做时间窗去重并重发上一次应答。
/// </summary>
public sealed class Dlt698SlaveSession : Dlt698SessionBase, ISlaveSession
{
    /// <summary>重复请求去重时间窗：主站在应答丢失后以相同 PIID 重发请求时直接重发缓存应答。</summary>
    public const int DuplicateWindowMs = 5_000;
    private const int MaxCacheEntries = 128;

    private readonly Dictionary<string, (byte[] Response, long AtTicks)> _duplicateCache = new();
    private Dlt698Link? _link;
    private CancellationTokenSource? _cts;
    private Task? _runTask;
    private Task? _simTask;
    private bool _running;

    public Dlt698SlaveSession(SessionConfig config) : base(config)
    {
        CommandApplied += (_, cmd) => CommandReceived?.Invoke(this, cmd);
    }

    public event EventHandler<CommandReceived>? CommandReceived;

    public override async Task StartAsync()
    {
        StopCore();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _link = new Dlt698Link();
        try
        {
            if (Cfg.Transport == TransportMode.Tcp)
            {
                _link.OpenServer(Cfg);
                Notify($"698 从站已监听 {Cfg.LocalAddress}:{Cfg.Port}，逻辑地址 {LogicAddress}");
                _running = true;
                SetState(LinkState.Online);
                _runTask = ServerLoopAsync(token);
            }
            else
            {
                _link.OpenSerial(Cfg);
                Notify($"698 从站已打开串口 {Cfg.SerialPort} @ {Cfg.BaudRate} 8N1，逻辑地址 {LogicAddress}");
                _running = true;
                SetState(LinkState.Online);
                _runTask = ClientLoopAsync(_link.Stream, token);
            }
            _simTask = SimLoopAsync(token);
        }
        catch (Exception ex)
        {
            _running = false;
            SetState(LinkState.Fault);
            Notify($"698 从站启动失败：{ex.Message}");
        }
        await Task.CompletedTask;
    }

    private async Task ServerLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested && _running)
        {
            var client = await _link!.AcceptAsync(token);
            if (client is null) break;
            Notify($"698 从站：主站 {client.Client.RemoteEndPoint} 已连接");
            await ClientLoopAsync(_link.Stream, token);
            _link.DisconnectClient();
            Notify("698 从站：主站已断开，等待重连");
        }
    }

    private async Task ClientLoopAsync(Stream stream, CancellationToken token)
    {
        while (!token.IsCancellationRequested && _running)
        {
            var request = await Dlt698Link.ReadFrameAsync(stream, token);
            if (request is null) break;

            Log(FrameDirection.Rx,
                $"{request.FunctionName} PIID={request.Piid} OAD={request.OadText}", request.Raw);
            if (!IsForThisStation(request))
            {
                Notify($"非本机地址 {request.AddressText}，已忽略");
                continue;
            }

            // 链路管理（功能码 1，预连接登录/心跳/退出）：按标准附录 D.1 格式回 LINK-Response
            if (request.Oad.Length < 4 || request.IsLinkManagement)
            {
                if (request.Service != 0x01) continue;
                var linkResp = Dlt698Framing.BuildLinkResponse(LogicAddress, request.ClientAddress, request.Piid);
                try
                {
                    await stream.WriteAsync(linkResp, token);
                    await stream.FlushAsync(token);
                    Log(FrameDirection.Tx, $"LINK-Response 链路管理应答 PIID={request.Piid}", linkResp);
                }
                catch (Exception) { break; }
                continue;
            }
            if (request.FromSlave) { Notify("收到服务器方向帧，已忽略"); continue; }

            bool broadcast = request.AddressType == 3;
            string key = DuplicateKey(request);
            byte[]? cachedResponse = null;
            if (!broadcast)
            {
                lock (_duplicateCache)
                {
                    PruneCache();
                    if (_duplicateCache.TryGetValue(key, out var cached)) cachedResponse = cached.Response.ToArray();
                }
            }
            if (cachedResponse is not null)
            {
                // 命中缓存：不重复执行写对象/对时等副作用，直接重发上一次应答
                Log(FrameDirection.Tx, $"重复请求（PIID={request.Piid}）命中去重缓存，重发上次应答", cachedResponse);
                Notify($"重复请求 PIID={request.Piid} 去重命中，不重复执行");
                if (Cfg.ResponseDelayMs > 0)
                {
                    try { await Task.Delay(Cfg.ResponseDelayMs, token); }
                    catch (OperationCanceledException) { break; }
                }
                try
                {
                    await stream.WriteAsync(cachedResponse, token);
                    await stream.FlushAsync(token);
                }
                catch (Exception) { break; }
                continue;
            }

            var response = ProcessRequest(request);
            if (response is null) continue;
            byte dar = response.Value.Dar;
            int frameFunction = request.ControlFunction == Dlt698Framing.ControlFunctionLink
                ? Dlt698Framing.ControlFunctionLink
                : Dlt698Framing.ControlFunctionData;
            var bytes = Dlt698Framing.BuildResponse(LogicAddress, request.ClientAddress,
                (Dlt698Service)request.RequestService, request.Piid, request.Oad,
                dar, response.Value.Data, frameFunction);
            if (!broadcast)
            {
                lock (_duplicateCache)
                {
                    if (_duplicateCache.Count >= MaxCacheEntries) _duplicateCache.Clear();
                    _duplicateCache[key] = (bytes, DateTime.UtcNow.Ticks);
                }
                Log(FrameDirection.Tx,
                    $"{Dlt698Framing.ServiceName(request.RequestService == 0x06 ? 0x86 : 0x85)} PIID={request.Piid} " +
                    (dar == 0
                        ? (request.RequestService == 0x06
                            ? $"{Dlt698Framing.NameOf(request.OiOfFrame)} 写入成功"
                            : Dlt698Framing.Describe(request.Oad, response.Value.Data))
                        : $"DAR={dar} {Dlt698Framing.DarText(dar)}"),
                    bytes);
            }
            else
            {
                Log(FrameDirection.Tx,
                    $"广播请求 PIID={request.Piid} 已执行，不应答", bytes);
                continue;
            }
            if (Cfg.ResponseDelayMs > 0)
            {
                try { await Task.Delay(Cfg.ResponseDelayMs, token); }
                catch (OperationCanceledException) { break; }
            }
            try
            {
                await stream.WriteAsync(bytes, token);
                await stream.FlushAsync(token);
            }
            catch (Exception) { break; }
        }
    }

    private bool IsForThisStation(Dlt698Frame request)
    {
        if (request.AddressType == 3) return true; // 广播地址
        return request.Address.AsSpan().SequenceEqual(Dlt698Framing.ParseAddress(LogicAddress));
    }

    private string DuplicateKey(Dlt698Frame request) =>
        $"{request.ClientAddress}:{request.Piid}:{request.Service}:{request.OadText}:{Dlt698Framing.Hex(request.Data)}";

    private void PruneCache()
    {
        long now = DateTime.UtcNow.Ticks;
        foreach (var key in _duplicateCache
                     .Where(kv => TimeSpan.FromTicks(now - kv.Value.AtTicks).TotalMilliseconds > DuplicateWindowMs)
                     .Select(kv => kv.Key).ToList())
            _duplicateCache.Remove(key);
    }

    /// <summary>
    /// 处理一条请求，返回标准 DAR（表 34）与 DATA：
    /// 0 成功，3 拒绝读写（属性非值属性 02H），4 对象未定义，7 类型不匹配，255 其他错误（不支持的服务）。
    /// </summary>
    private (byte Dar, byte[] Data)? ProcessRequest(Dlt698Frame request)
    {
        int oi = request.OiOfFrame;

        if (request.Oad.Length != 4 || request.Oad[2] != Dlt698Framing.ValueProperty)
            return (3, Array.Empty<byte>());

        switch (request.RequestService)
        {
            case 0x05: // GET-Request
            {
                var point = FindPoint(oi);
                if (point is null) return (4, Array.Empty<byte>());
                return (0, Dlt698Framing.EncodeValue(oi, point.Value));
            }
            case 0x06: // SET-Request
            {
                if (FindPoint(oi) is null) return (4, Array.Empty<byte>());
                if (!Dlt698Framing.TryDecodeValue(oi, request.Data, out var value))
                    return (7, Array.Empty<byte>());
                SetLocalValue(oi, value);
                RaiseCommand(oi, oi == Dlt698Framing.ClockOi ? "对时" : "写对象", value);
                return (0, Array.Empty<byte>());
            }
            default:
                return (255, Array.Empty<byte>());
        }
    }

    private async Task SimLoopAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Max(100, Cfg.TickMs)));
        while (!token.IsCancellationRequested && _running)
        {
            try { await timer.WaitForNextTickAsync(token); }
            catch (OperationCanceledException) { break; }
            SimulateTick();
        }
    }

    // ---------------------------------------------------------------- ISlaveSession

    public void SetPointValue(int oi, string value) => SetLocalValue(oi, value);

    public void TogglePoint(int oi)
    {
        var point = FindPoint(oi);
        if (point is null) return;
        SetLocalValue(oi, point.Value.Trim() is "合" or "1" or "ON" ? "分" : "合");
    }

    public void AddPoint(int oi, string name, string value, PointKind kind) =>
        AddLocalPoint(oi, string.IsNullOrWhiteSpace(name) ? Dlt698Framing.NameOf(oi) : name,
            value, kind, autoChange: false);

    public void RemovePoint(int oi) => RemoveLocalPoint(oi);

    public void ClearPoints() => ClearLocalPoints();

    private void StopCore()
    {
        _running = false;
        try { _cts?.Cancel(); } catch { /* ignore */ }
        _cts?.Dispose();
        _cts = null;
        _link?.Dispose();
        _link = null;
        _runTask = null;
        _simTask = null;
        lock (_duplicateCache) _duplicateCache.Clear();
        SetState(LinkState.Offline);
    }

    public override Task StopAsync()
    {
        StopCore();
        return Task.CompletedTask;
    }
}
