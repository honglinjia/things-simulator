using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Protocols.Dlt;

/// <summary>
/// 698 主站：按对象标识 OAD 读取/写入终端对象，支持周期轮询与对时。
/// </summary>
public sealed class Dlt698MasterSession : Dlt698SessionBase, IDlt698MasterSession
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dlt698Link? _link;
    private CancellationTokenSource? _cts;
    private Task? _pollTask;
    private bool _running;

    public Dlt698MasterSession(SessionConfig config) : base(config) { }

    public override async Task StartAsync()
    {
        StopCore();
        _cts = new CancellationTokenSource();
        _link = new Dlt698Link();
        try
        {
            if (Cfg.Transport == TransportMode.Tcp)
            {
                if (!await _link.ConnectAsync(Cfg)) throw new IOException($"无法连接 {Cfg.Host}:{Cfg.Port}");
                Notify($"698 主站已连接 {Cfg.Host}:{Cfg.Port}，目标逻辑地址 {LogicAddress}");
            }
            else
            {
                _link.OpenSerial(Cfg);
                Notify($"698 主站已打开串口 {Cfg.SerialPort} @ {Cfg.BaudRate} 8N1，目标逻辑地址 {LogicAddress}");
            }
            _running = true;
            SetState(LinkState.Online);
            if (Cfg.AutoPoll) _pollTask = PollLoop(_cts.Token);
        }
        catch (Exception ex)
        {
            _running = false;
            SetState(LinkState.Fault);
            Notify($"698 主站启动失败：{ex.Message}");
        }
        await Task.CompletedTask;
    }

    private async Task PollLoop(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Max(200, Cfg.PollIntervalMs)));
        while (!token.IsCancellationRequested && _running)
        {
            try { await timer.WaitForNextTickAsync(token); }
            catch (OperationCanceledException) { break; }
            if (_running) await ReadAllAsync();
        }
    }

    public async Task ReadAllAsync()
    {
        foreach (var point in Points)
        {
            if (!_running) break;
            await ReadObjectAsync(point.IoA);
            await Task.Delay(20);
        }
    }

    public async Task ReadObjectAsync(int oi) => await RequestAsync(0x01, oi, Array.Empty<byte>());

    public async Task WriteObjectAsync(int oi, string value) =>
        await RequestAsync(0x03, oi, Dlt698Framing.EncodeValue(oi, value));

    public async Task SyncTimeAsync() =>
        await RequestAsync(0x03, 0x00FF, Dlt698Framing.EncodeValue(0x00FF, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")));

    private async Task RequestAsync(byte function, int oi, byte[] payload)
    {
        if (!_running || _link is null)
        {
            Notify("链路未连接，请先启动");
            return;
        }

        await _gate.WaitAsync();
        try
        {
            _link.DiscardInput();
            var oad = Dlt698Framing.BuildOad(oi);
            var frame = Dlt698Framing.Build(LogicAddress, function, oad, payload);
            await _link.Stream.WriteAsync(frame);
            Log(FrameDirection.Tx, $"{Dlt698Framing.FunctionName(function)} OAD={Dlt698Framing.OadText(oad)}", frame);

            using var timeout = new CancellationTokenSource(Math.Max(100, Cfg.ResponseTimeoutMs));
            var resp = await Dlt698Link.ReadFrameAsync(_link.Stream, timeout.Token);
            if (resp is null) { Notify($"{Dlt698Framing.FunctionName(function)} 应答超时"); return; }

            Log(FrameDirection.Rx,
                $"{resp.FunctionName} 应答 OAD={resp.OadText} " +
                (resp.Abnormal ? "异常" : Dlt698Framing.Describe(resp.Oad, resp.Data)), resp.Raw);

            if (!resp.FromSlave) { Notify("收到非从站帧，已忽略"); return; }
            if (resp.Abnormal) { Notify($"{Dlt698Framing.FunctionName(function)} 从站异常应答"); return; }
            if (resp.OiOfFrame != oi) { Notify($"应答 OI 不符：期望 {oi:X4}，实际 {resp.OiOfFrame:X4}"); return; }
            if (function is 0x01 or 0x03)
                ApplyReadValue(oi, Dlt698Framing.DecodeValue(oi, resp.Data));
            Notify($"{Dlt698Framing.FunctionName(function)} 成功：{Dlt698Framing.Describe(resp.Oad, resp.Data)}");
        }
        catch (OperationCanceledException) { Notify($"{Dlt698Framing.FunctionName(function)} 应答超时"); }
        catch (Exception ex) { Notify($"{Dlt698Framing.FunctionName(function)} 失败：{ex.Message}"); }
        finally { _gate.Release(); }
    }

    private void StopCore()
    {
        _running = false;
        try { _cts?.Cancel(); } catch { /* ignore */ }
        _cts?.Dispose();
        _cts = null;
        _link?.Dispose();
        _link = null;
        _pollTask = null;
        SetState(LinkState.Offline);
    }

    public override Task StopAsync()
    {
        StopCore();
        return Task.CompletedTask;
    }
}
