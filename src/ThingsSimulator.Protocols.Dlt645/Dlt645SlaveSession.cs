using System.Globalization;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.Dlt645;

/// <summary>
/// 645 从站（多功能电表）：读数据 / 读地址 / 写数据 / 写地址 / 广播校时 / 冻结应答，
/// 异常时按规约回 D6=1 并形成异常状态字。
/// </summary>
public sealed class Dlt645SlaveSession : Dlt645SessionBase, ISlaveSession
{
    private Dlt645Link? _link;
    private CancellationTokenSource? _cts;
    private Task? _runTask;
    private Task? _simTask;
    private bool _running;

    public Dlt645SlaveSession(SessionConfig config) : base(config)
    {
        CommandApplied += (_, cmd) => CommandReceived?.Invoke(this, cmd);
    }

    public event EventHandler<CommandReceived>? CommandReceived;

    public override async Task StartAsync()
    {
        StopCore();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _link = new Dlt645Link();
        try
        {
            if (Cfg.Transport == TransportMode.Tcp)
            {
                _link.OpenServer(Cfg);
                Notify($"645 从站已监听 {Cfg.LocalAddress}:{Cfg.Port}，表地址 {MeterAddress}");
                _running = true;
                SetState(LinkState.Online);
                _runTask = ServerLoopAsync(token);
            }
            else
            {
                _link.OpenSerial(Cfg);
                Notify($"645 从站已打开串口 {Cfg.SerialPort} @ {Cfg.BaudRate} 8E1，表地址 {MeterAddress}");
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
            Notify($"645 从站启动失败：{ex.Message}");
        }
        await Task.CompletedTask;
    }

    private async Task ServerLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested && _running)
        {
            var client = await _link!.AcceptAsync(token);
            if (client is null) break;
            Notify("645 从站：主站已连接");
            await ClientLoopAsync(_link.Stream, token);
            Notify("645 从站：主站已断开，等待重连");
        }
    }

    private async Task ClientLoopAsync(Stream stream, CancellationToken token)
    {
        while (!token.IsCancellationRequested && _running)
        {
            var request = await Dlt645Link.ReadFrameAsync(stream, token);
            if (request is null) break;

            Log(FrameDirection.Rx,
                $"{request.FunctionName} 请求 地址={request.Address} L={request.Data.Length}", request.Raw);
            var response = ProcessRequest(request);
            if (response is null) continue;

            if (Cfg.ResponseDelayMs > 0)
            {
                try { await Task.Delay(Cfg.ResponseDelayMs, token); }
                catch (OperationCanceledException) { break; }
            }
            var bytes = Dlt645Framing.Build(MeterAddress, response.Value.Control, response.Value.Data, Cfg.PreambleCount);
            await stream.WriteAsync(bytes, token);
            Log(FrameDirection.Tx,
                $"{request.FunctionName} 应答 地址={MeterAddress}" +
                ((response.Value.Control & 0x40) != 0 ? " 异常" : ""), bytes);
        }
    }

    private (byte Control, byte[] Data)? ProcessRequest(Dlt645Frame request)
    {
        if (request.FromSlave) { Notify("收到从站方向帧，已忽略"); return null; }

        var broadcast = new string((Cfg.BroadcastAddress ?? string.Empty).Where(char.IsDigit).Take(12).ToArray())
            .PadLeft(12, '9');
        bool isBroadcast = request.Address == broadcast && request.Function == 0x06;
        if (request.Address != MeterAddress && !isBroadcast)
        {
            Notify($"非本机地址 {request.Address}，已忽略");
            return null;
        }

        int function = request.Function;
        byte ok = (byte)(0x80 | function);
        byte abnormal = (byte)(0xC0 | function);

        switch (function)
        {
            case 0x01:
            case 0x02:
            {
                if (request.Data.Length < 4) return (abnormal, Dlt645Framing.ErrorData(0x05));
                int ioa = Dlt645Framing.DiToIoA(request.Data[0], request.Data[1], request.Data[2], request.Data[3]);
                var point = FindPoint(ioa);
                if (point is null) return (abnormal, Dlt645Framing.ErrorData(0x01));
                var raw = Dlt645Framing.FindDataId(ioa)?.IoA == 80000
                    ? Dlt645Framing.CurrentDateTime()
                    : Dlt645Framing.EncodeValue(ioa, point.Value);
                var data = new byte[4 + raw.Length];
                request.Data.AsSpan(0, 4).CopyTo(data);
                raw.CopyTo(data, 4);
                return (ok, data);
            }

            case 0x03:
                return (ok, Dlt645Framing.AddressToBytes(MeterAddress));

            case 0x04:
            {
                if (request.Data.Length < 5) return (abnormal, Dlt645Framing.ErrorData(0x05));
                int ioa = Dlt645Framing.DiToIoA(request.Data[0], request.Data[1], request.Data[2], request.Data[3]);
                if (FindPoint(ioa) is null) return (abnormal, Dlt645Framing.ErrorData(0x01));
                var value = Dlt645Framing.DecodeValue(ioa, request.Data.AsSpan(4));
                SetLocalValue(ioa, value);
                RaiseCommand(ioa, "写数据", value);
                return (ok, request.Data[..4].ToArray());
            }

            case 0x05:
            {
                if (request.Data.Length < 6) return (abnormal, Dlt645Framing.ErrorData(0x05));
                var newAddress = Dlt645Framing.ParseAddress(request.Data);
                if (newAddress.Length != 12 || newAddress.Any(c => c is < '0' or > '9'))
                    return (abnormal, Dlt645Framing.ErrorData(0x02));
                Cfg.MeterAddress = newAddress;
                RaiseCommand(0, "写通讯地址", newAddress);
                return (ok, request.Data.ToArray());
            }

            case 0x06:
            {
                if (request.Data.Length < 6) return null; // 广播校时无应答
                var time = Dlt645Framing.DecodeValue(80000, request.Data);
                RaiseCommand(80000, "广播校时", time);
                return null;
            }

            case 0x0F:
            {
                if (request.Data.Length < 4) return (abnormal, Dlt645Framing.ErrorData(0x05));
                int ioa = Dlt645Framing.DiToIoA(request.Data[0], request.Data[1], request.Data[2], request.Data[3]);
                RaiseCommand(ioa, "冻结", Dlt645Framing.NameOf(ioa));
                return (ok, request.Data[..4].ToArray());
            }

            default:
                return (abnormal, Dlt645Framing.ErrorData(0x03));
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

    public void SetPointValue(int ioa, string value) => SetLocalValue(ioa, value);

    public void TogglePoint(int ioa)
    {
        var point = FindPoint(ioa);
        if (point is null) return;
        string value = point.Value.Trim() is "合" or "1" or "ON" ? "分" : "合";
        SetLocalValue(ioa, value);
    }

    public void AddPoint(int ioa, string name, string value, PointKind kind) =>
        AddLocalPoint(ioa, string.IsNullOrWhiteSpace(name) ? Dlt645Framing.NameOf(ioa) : name,
            value, kind, autoChange: false);

    public void RemovePoint(int ioa) => RemoveLocalPoint(ioa);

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
