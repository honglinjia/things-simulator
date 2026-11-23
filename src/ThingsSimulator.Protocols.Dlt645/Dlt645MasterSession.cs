using System.Globalization;
using System.Threading;
using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Protocols.Dlt645;

/// <summary>
/// 645 主站：按点对点方式读写电表数据标识，支持自动轮询。
/// 帧组包/校验由 Dlt645Framing 完成，链路只负责字节收发。
/// </summary>
public sealed class Dlt645MasterSession : Dlt645SessionBase, IDlt645MasterSession
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dlt645Link? _link;
    private CancellationTokenSource? _cts;
    private Task? _pollTask;
    private bool _running;

    public Dlt645MasterSession(SessionConfig config) : base(config) { }

    public override async Task StartAsync()
    {
        StopCore();
        _cts = new CancellationTokenSource();
        _link = new Dlt645Link();
        try
        {
            if (Cfg.Transport == TransportMode.Tcp)
            {
                if (!await _link.ConnectAsync(Cfg)) throw new IOException($"无法连接 {Cfg.Host}:{Cfg.Port}");
                Notify($"645 主站已连接 {Cfg.Host}:{Cfg.Port}，目标表地址 {MeterAddress}");
            }
            else
            {
                _link.OpenSerial(Cfg);
                Notify($"645 主站已打开串口 {Cfg.SerialPort} @ {Cfg.BaudRate} 8E1，目标表地址 {MeterAddress}");
            }
            _running = true;
            SetState(LinkState.Online);
            if (Cfg.AutoPoll) _pollTask = PollLoop(_cts.Token);
        }
        catch (Exception ex)
        {
            _running = false;
            SetState(LinkState.Fault);
            Notify($"645 主站启动失败：{ex.Message}");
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
            await ReadDataAsync(point.IoA);
            await Task.Delay(20);
        }
    }

    public async Task ReadDataAsync(int ioa) => await ReadCoreAsync(ioa, 0x01);

    public async Task ReadFollowUpAsync(int ioa) => await ReadCoreAsync(ioa, 0x02);

    private async Task ReadCoreAsync(int ioa, byte function)
    {
        var resp = await SendAsync(function, Dlt645Framing.IoAToDi(ioa), true);
        if (resp is null) return;
        if (resp.Data.Length < 4)
        {
            Notify($"{Dlt645Framing.FunctionName(function)} 应答数据过短");
            return;
        }
        int answered = Dlt645Framing.DiToIoA(resp.Data[0], resp.Data[1], resp.Data[2], resp.Data[3]);
        if (answered != ioa)
        {
            Notify($"{Dlt645Framing.FunctionName(function)} 应答标识不符：期望 {ioa:D8}，实际 {answered:D8}");
            return;
        }
        var value = Dlt645Framing.DecodeValue(ioa, resp.Data.AsSpan(4));
        ApplyReadValue(ioa, value);
        Notify($"{Dlt645Framing.FunctionName(function)} 成功：DI={ioa:D8} {Dlt645Framing.NameOf(ioa)} = {value}");
    }

    public async Task ReadAddressAsync()
    {
        var resp = await SendAsync(0x03, Array.Empty<byte>(), true);
        if (resp is null) return;
        if (resp.Data.Length < 6) { Notify("读通讯地址：应答数据过短"); return; }
        Notify($"读通讯地址成功：{Dlt645Framing.ParseAddress(resp.Data)}");
    }

    public async Task WriteDataAsync(int ioa, string value)
    {
        var di = Dlt645Framing.IoAToDi(ioa);
        int byteCount = Dlt645Framing.FindDataId(ioa)?.ByteCount ?? 4;
        var data = new byte[4 + byteCount];
        di.CopyTo(data, 0);
        Dlt645Framing.EncodeValue(ioa, value).CopyTo(data, 4);
        var resp = await SendAsync(0x04, data, true);
        if (resp is null) return;
        ApplyReadValue(ioa, value);
        Notify($"写数据成功：DI={ioa:D8} {Dlt645Framing.NameOf(ioa)} = {value}");
    }

    public async Task WriteAddressAsync(string address)
    {
        var digits = new string((address ?? string.Empty).Where(char.IsDigit).Take(12).ToArray()).PadLeft(12, '0');
        var resp = await SendAsync(0x05, Dlt645Framing.AddressToBytes(digits), true);
        if (resp is null) return;
        Cfg.MeterAddress = digits;
        Notify($"写通讯地址成功：{digits}");
    }

    public async Task BroadcastTimeAsync()
    {
        var broadcast = new string((Cfg.BroadcastAddress ?? string.Empty).Where(char.IsDigit).Take(12).ToArray())
            .PadLeft(12, '9');
        var resp = await SendAsync(0x06, Dlt645Framing.CurrentDateTime(), false, broadcast);
        Notify($"广播校时已发送：{broadcast}（按规约无应答）");
    }

    public async Task FreezeAsync(int ioa)
    {
        var resp = await SendAsync(0x0F, Dlt645Framing.IoAToDi(ioa), true);
        if (resp is not null) Notify($"冻结成功：DI={ioa:D8} {Dlt645Framing.NameOf(ioa)}");
    }

    // ---------------------------------------------------------------- 收发核心

    private async Task<Dlt645Frame?> SendAsync(byte function, byte[] data, bool expectResponse,
        string? address = null)
    {
        if (!_running || _link is null)
        {
            Notify("链路未连接，请先启动");
            return null;
        }

        await _gate.WaitAsync();
        try
        {
            _link.DiscardInput();
            var frame = Dlt645Framing.Build(address ?? MeterAddress, function, data, Cfg.PreambleCount);
            await _link.Stream.WriteAsync(frame);
            Log(FrameDirection.Tx,
                $"{Dlt645Framing.FunctionName(function)} 请求 地址={address ?? MeterAddress} L={data.Length}", frame);
            if (!expectResponse) return null;

            using var timeout = new CancellationTokenSource(Math.Max(100, Cfg.ResponseTimeoutMs));
            var resp = await Dlt645Link.ReadFrameAsync(_link.Stream, timeout.Token);
            if (resp is null) { Notify($"{Dlt645Framing.FunctionName(function)} 应答超时"); return null; }

            Log(FrameDirection.Rx,
                $"{resp.FunctionName} 应答 地址={resp.Address} L={resp.Data.Length}" +
                (resp.Abnormal ? $" 异常={Dlt645Framing.ErrorText(resp.Data.FirstOrDefault())}" : ""), resp.Raw);

            if (!resp.FromSlave) { Notify("收到非从站帧，已忽略"); return null; }
            if (resp.Abnormal)
            {
                Notify($"{Dlt645Framing.FunctionName(function)} 从站异常：{Dlt645Framing.ErrorText(resp.Data.FirstOrDefault())}");
                return null;
            }
            if (resp.Function != function)
            {
                Notify($"{Dlt645Framing.FunctionName(function)} 应答功能码不符：0x{resp.Function:X2}");
                return null;
            }
            return resp;
        }
        catch (OperationCanceledException) { Notify($"{Dlt645Framing.FunctionName(function)} 应答超时"); return null; }
        catch (Exception ex) { Notify($"{Dlt645Framing.FunctionName(function)} 失败：{ex.Message}"); return null; }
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
