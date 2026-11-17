using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.RawSerial;

/// <summary>裸串口主站：周期发送文本帧并接收应答。</summary>
public sealed class RawSerialMasterSession : SerialSessionBase
{
    private readonly SemaphoreSlim _ioLock = new(1, 1);
    private Task? _sendTask;

    public RawSerialMasterSession(SessionConfig config) : base(config) { }

    /// <summary>手动发送一帧文本。</summary>
    public async Task SendTextAsync(string text)
    {
        await _ioLock.WaitAsync();
        try
        {
            var stream = Link;
            if (stream is null) { Notify("链路未连接"); return; }
            var bytes = Encode(text);
            await stream.WriteAsync(bytes);
            LogTx($"发送：{text}", bytes);
        }
        catch (Exception ex) { Notify($"发送失败：{ex.Message}"); }
        finally { _ioLock.Release(); }
    }

    public override async Task StartAsync()
    {
        StopCore();
        Cts = new CancellationTokenSource();
        var token = Cts.Token;
        Running = true;
        try
        {
            if (Cfg.Transport == TransportMode.Tcp)
            {
                if (await ConnectClientLinkAsync())
                {
                    SetState(LinkState.Online);
                    Notify($"裸串口主站(TCP虚拟串口)已连接 {Cfg.Host}:{Cfg.Port}");
                }
                else SetState(LinkState.Fault);
            }
            else
            {
                OpenSerialLink();
                SetState(LinkState.Online);
                Notify($"裸串口主站已打开 {Cfg.SerialPort} @ {Cfg.BaudRate}");
            }
            _ = Task.Run(() => ReceiveLoop(token), token);
            if (Cfg.AutoSend)
                _sendTask = Task.Run(() => SendLoop(token), token);
        }
        catch (Exception ex)
        {
            SetState(LinkState.Fault);
            Notify($"裸串口主站启动失败：{ex.Message}");
        }
        await Task.CompletedTask;
    }

    private async Task ReceiveLoop(CancellationToken token)
    {
        var stream = Link;
        if (stream is null) return;
        while (!token.IsCancellationRequested && Running)
        {
            var frame = await ReadFrameAsync(stream, token);
            if (frame is null) break;
            var text = Decode(frame);
            LogRx($"收到：{text}", frame);
            Notify($"收到应答：{text}");
        }
    }

    private async Task SendLoop(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Max(100, Cfg.SendPeriodMs)));
        while (!token.IsCancellationRequested && Running)
        {
            try { await timer.WaitForNextTickAsync(token); } catch (OperationCanceledException) { break; }
            if (!token.IsCancellationRequested && Running)
                await SendTextAsync(Cfg.SendText);
        }
    }

    private void StopCore()
    {
        Running = false;
        try { Cts?.Cancel(); } catch { /* ignore */ }
        CloseLink();
        _sendTask = null;
        SetState(LinkState.Offline);
    }

    public override Task StopAsync() { StopCore(); return Task.CompletedTask; }
}
