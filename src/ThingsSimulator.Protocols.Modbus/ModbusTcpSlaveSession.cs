using System.Net;
using System.Net.Sockets;
using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Protocols.Modbus;

/// <summary>
/// Modbus TCP 从站：监听端口，按 MBAP 切帧后交给 NModbus 从站引擎应答。
/// 自行持有监听与帧边界，是为了把原始字节完整送进报文监视面板。
/// </summary>
public sealed class ModbusTcpSlaveSession : ModbusSlaveSessionBase
{
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptTask;
    private Task? _simTask;
    private bool _running;

    public ModbusTcpSlaveSession(SessionConfig config) : base(config) { }

    public override async Task StartAsync()
    {
        StopCore();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        try
        {
            _listener = new TcpListener(IPAddress.Parse(Cfg.LocalAddress), Cfg.Port);
            _listener.Start();
            EnsureConfiguredUnits();
            _running = true;
            SetState(LinkState.Online);
            Notify($"Modbus TCP 从站已监听 {Cfg.LocalAddress}:{Cfg.Port}，站号 {Cfg.SlaveId}（NModbus 从站引擎）");
            _acceptTask = AcceptLoopAsync(token);
            _simTask = SimLoopAsync(token);
        }
        catch (Exception ex)
        {
            _running = false;
            SetState(LinkState.Fault);
            Notify($"Modbus TCP 从站启动失败：{ex.Message}");
        }
        await Task.CompletedTask;
    }

    private async Task AcceptLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested && _running)
        {
            try
            {
                var client = await _listener!.AcceptTcpClientAsync(token);
                Notify($"主站已接入 {client.Client.RemoteEndPoint}");
                _ = Task.Run(() => HandleClientAsync(client, token), token);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested) Notify($"接受连接失败：{ex.Message}");
            }
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken token)
    {
        var buffer = new byte[1024];
        int count = 0;
        try
        {
            using (client)
            {
                var stream = client.GetStream();
                while (!token.IsCancellationRequested && _running && client.Connected)
                {
                    int read = await stream.ReadAsync(buffer.AsMemory(count), token);
                    if (read == 0) break;
                    count += read;

                    while (count >= 6 && ModbusFraming.IsMbapComplete(buffer.AsSpan(0, count)))
                    {
                        int frameLength = ModbusFraming.MbapLength(buffer);
                        var frame = buffer.AsSpan(0, frameLength).ToArray();
                        count -= frameLength;
                        Buffer.BlockCopy(buffer, frameLength, buffer, 0, count);

                        var (transactionId, unitId, pdu) = ModbusFraming.ParseMbap(frame);
                        Log(FrameDirection.Rx, $"MBAP 请求 TID={transactionId} UNIT={unitId}", frame);

                        var responsePdu = ProcessRequest(unitId, pdu);
                        if (responsePdu is null) continue;

                        var response = ModbusFraming.WrapMbap(transactionId, unitId, responsePdu);
                        if (Cfg.ResponseDelayMs > 0) await Task.Delay(Cfg.ResponseDelayMs, token);
                        await stream.WriteAsync(response, token);
                        Log(FrameDirection.Tx,
                            $"MBAP 应答 {((responsePdu[0] & 0x80) != 0 ? "异常" : "正常")} FC=0x{responsePdu[0]:X2}", response);
                    }
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested) Notify($"客户端处理异常：{ex.Message}");
        }
        finally
        {
            if (!token.IsCancellationRequested) Notify("主站已断开");
        }
    }

    private void StopCore()
    {
        _running = false;
        try { _cts?.Cancel(); } catch { /* ignore */ }
        try { _listener?.Stop(); } catch { /* ignore */ }
        _listener = null;
        _cts?.Dispose();
        _cts = null;
        _acceptTask = null;
        _simTask = null;
        SetState(LinkState.Offline);
    }

    public override Task StopAsync()
    {
        StopCore();
        return Task.CompletedTask;
    }
}
