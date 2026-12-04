using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.Dlt;

/// <summary>698 从站（采集终端/电表）：读对象、写对象、对时与事件上报模拟。</summary>
public sealed class Dlt698SlaveSession : Dlt698SessionBase, ISlaveSession
{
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
            Notify("698 从站：主站已连接");
            await ClientLoopAsync(_link.Stream, token);
            Notify("698 从站：主站已断开，等待重连");
        }
    }

    private async Task ClientLoopAsync(Stream stream, CancellationToken token)
    {
        while (!token.IsCancellationRequested && _running)
        {
            var request = await Dlt698Link.ReadFrameAsync(stream, token);
            if (request is null) break;

            Log(FrameDirection.Rx, $"{request.FunctionName} 请求 OAD={request.OadText}", request.Raw);
            if (request.FromSlave) { Notify("收到从站方向帧，已忽略"); continue; }
            if (Dlt698Framing.AddressText(request.Address) != LogicAddress)
            {
                Notify($"非本机地址 {request.AddressText}，已忽略");
                continue;
            }

            var response = ProcessRequest(request);
            if (response is null) continue;
            if (Cfg.ResponseDelayMs > 0)
            {
                try { await Task.Delay(Cfg.ResponseDelayMs, token); }
                catch (OperationCanceledException) { break; }
            }
            byte control = (byte)(response.Value.Control | 0x80);
            var bytes = Dlt698Framing.Build(LogicAddress, control, request.Oad, response.Value.Data);
            await stream.WriteAsync(bytes, token);
            Log(FrameDirection.Tx,
                $"{Dlt698Framing.FunctionName(control & 0x3F)} 应答 {Dlt698Framing.Describe(request.Oad, response.Value.Data)}" +
                ((control & 0x40) != 0 ? " 异常" : ""), bytes);
        }
    }

    private (byte Control, byte[] Data)? ProcessRequest(Dlt698Frame request)
    {
        int oi = request.OiOfFrame;
        byte ok = (byte)(request.Function | 0x80);
        byte abnormal = (byte)(request.Function | 0xC0);

        switch (request.Function)
        {
            case 0x01:
            {
                var point = FindPoint(oi);
                if (point is null) return (abnormal, Array.Empty<byte>());
                return (ok, Dlt698Framing.EncodeValue(oi, point.Value));
            }
            case 0x03:
            {
                if (FindPoint(oi) is null) return (abnormal, Array.Empty<byte>());
                var value = Dlt698Framing.DecodeValue(oi, request.Data);
                SetLocalValue(oi, value);
                RaiseCommand(oi, oi == 0x00FF ? "对时" : "写对象", value);
                return (ok, Array.Empty<byte>());
            }
            case 0x06:
                return (ok, Array.Empty<byte>());
            default:
                return (abnormal, Array.Empty<byte>());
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
        SetState(LinkState.Offline);
    }

    public override Task StopAsync()
    {
        StopCore();
        return Task.CompletedTask;
    }
}
