using System.Text;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.RawSerial;

/// <summary>裸串口从站：按分隔符接收文本帧，可回显与自动应答。</summary>
public sealed class RawSerialSlaveSession : SerialSessionBase, ISlaveSession
{
    public RawSerialSlaveSession(SessionConfig config) : base(config) { }

    public event EventHandler<CommandReceived>? CommandReceived;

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
                OpenServerLink();
                SetState(LinkState.Online);
                Notify($"裸串口从站(TCP虚拟串口)已监听 {Cfg.LocalAddress}:{Cfg.Port}");
                _ = Task.Run(() => AcceptLoop(token), token);
            }
            else
            {
                OpenSerialLink();
                SetState(LinkState.Online);
                Notify($"裸串口从站已打开 {Cfg.SerialPort} @ {Cfg.BaudRate}");
                _ = Task.Run(() => HandleClient(token), token);
            }
        }
        catch (Exception ex)
        {
            SetState(LinkState.Fault);
            Notify($"裸串口从站启动失败：{ex.Message}");
        }
        await Task.CompletedTask;
    }

    private async Task AcceptLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested && Running)
        {
            try
            {
                Client = await Listener!.AcceptTcpClientAsync(token);
                Link = Client.GetStream();
                Notify("从站：主站已连接");
                await HandleClient(token);
                Notify("从站：主站断开，等待重连");
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { if (!token.IsCancellationRequested) Notify($"接受连接失败：{ex.Message}"); }
        }
    }

    private async Task HandleClient(CancellationToken token)
    {
        var stream = Link;
        if (stream is null) return;
        while (!token.IsCancellationRequested && Running)
        {
            var frame = await ReadFrameAsync(stream, token);
            if (frame is null) break;
            var text = Decode(frame);
            LogRx("收到文本帧", frame);
            Notify($"收到：{text}");
            CommandReceived?.Invoke(this, new CommandReceived(0, "文本帧", text, DateTime.Now));

            if (!Cfg.EchoEnabled && !Cfg.AutoReply) continue;
            var replies = new List<string>();
            if (Cfg.EchoEnabled) replies.Add(text);
            if (Cfg.AutoReply && !string.IsNullOrEmpty(Cfg.ReplyText)) replies.Add(Cfg.ReplyText);
            foreach (var reply in replies)
            {
                var bytes = Encode(reply);
                await stream.WriteAsync(bytes, token);
                LogTx($"发送：{reply}", bytes);
            }
        }
    }

    private void StopCore()
    {
        Running = false;
        try { Cts?.Cancel(); } catch { /* ignore */ }
        CloseLink();
        SetState(LinkState.Offline);
    }

    public override Task StopAsync() { StopCore(); return Task.CompletedTask; }

    // ---- ISlaveSession：裸串口无点位模型，保留空实现满足统一契约 ----
    public void SetPointValue(int ioa, string value) => LogInfo($"设置点位（裸串口无点位模型）：{ioa}={value}");
    public void TogglePoint(int ioa) { }
    public void AddPoint(int ioa, string name, string value, PointKind kind) { }
    public void RemovePoint(int ioa) { }
    public void ClearPoints() { }
}
