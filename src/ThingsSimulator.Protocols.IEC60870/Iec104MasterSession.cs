using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using lib60870;
using lib60870.CS101;
using lib60870.CS104;

namespace ThingsSimulator.Protocols.IEC60870;

/// <summary>IEC 60870-5-104 主站（TCP 客户端）。</summary>
public sealed class Iec104MasterSession : IecSessionBase, IMasterSession
{
    private Connection? _connection;
    private Task? _autoInterrogationTask;
    private byte[]? _lastReceivedAsduBytes;

    public Iec104MasterSession(SessionConfig config) : base(config) { }

    public override Task StartAsync()
    {
        try
        {
            var apci = new APCIParameters
            {
                T0 = Cfg.T0, T1 = Cfg.T1, T2 = Cfg.T2, T3 = Cfg.T3, K = Cfg.K, W = Cfg.W
            };
            _connection = new Connection(Cfg.Host, Cfg.Port, apci, AppParams);
            _connection.SetASDUReceivedHandler(OnAsduReceived, null);
            _connection.SetConnectionHandler(OnConnectionEvent, null);
            _connection.SetReceivedRawMessageHandler((_, msg, len) =>
            {
                Log(FrameDirection.Rx, "APCI 原始帧", msg.AsSpan(0, len).ToArray());
                // I 帧前 6 字节是 APCI，之后就是 ASDU；必须在 ASDU 回调前复制，
                // 因为 lib60870.NET 的 AsByteArray() 对接收到的 ASDU 会返回 null。
                if (len > 6 && (msg[2] & 0x01) == 0)
                    _lastReceivedAsduBytes = msg.AsSpan(6, len - 6).ToArray();
                return true;
            }, null);
            _connection.SetSentRawMessageHandler((_, msg, len) =>
            {
                Log(FrameDirection.Tx, "APCI 原始帧", msg.AsSpan(0, len).ToArray());
                return true;
            }, null);

            SetState(LinkState.Starting);
            Notify($"正在连接 {Cfg.Host}:{Cfg.Port}");
            _connection.ConnectAsync();
        }
        catch (Exception ex)
        {
            SetState(LinkState.Fault);
            Notify($"启动失败：{ex.Message}");
        }
        return Task.CompletedTask;
    }

    public override Task StopAsync()
    {
        _autoInterrogationTask = null;
        _lastReceivedAsduBytes = null;
        if (_connection is not null)
        {
            try { _connection.Close(); } catch { /* ignore */ }
            _connection = null;
        }
        SetState(LinkState.Offline);
        return Task.CompletedTask;
    }

    public Task SendInterrogationAsync(byte qoi)
    {
        EnsureConnected();
        _connection!.SendInterrogationCommand(CauseOfTransmission.ACTIVATION, Cfg.CommonAddress, qoi);
        Log(FrameDirection.Tx, $"总召唤 C_IC_NA_1 QOI={qoi} CA={Cfg.CommonAddress}");
        return Task.CompletedTask;
    }

    public Task SendReadAsync(int ioa)
    {
        EnsureConnected();
        _connection!.SendReadCommand(Cfg.CommonAddress, ioa);
        Log(FrameDirection.Tx, $"读命令 C_RD_NA_1 IOA={ioa}");
        return Task.CompletedTask;
    }

    public Task SendSingleCommandAsync(int ioa, bool on, bool select = false)
    {
        EnsureConnected();
        var command = new SingleCommand(ioa, on, select, 0);
        _connection!.SendControlCommand(CauseOfTransmission.ACTIVATION, Cfg.CommonAddress, command);
        Log(FrameDirection.Tx, $"单点命令 C_SC_NA_1 IOA={ioa} 值={(on ? "合" : "分")} 预选={select}");
        return Task.CompletedTask;
    }

    public Task SendDoubleCommandAsync(int ioa, int state, bool select = false)
    {
        EnsureConnected();
        var command = new DoubleCommand(ioa, state, select, 0);
        _connection!.SendControlCommand(CauseOfTransmission.ACTIVATION, Cfg.CommonAddress, command);
        Log(FrameDirection.Tx, $"双点命令 C_DC_NA_1 IOA={ioa} 状态={state} 预选={select}");
        return Task.CompletedTask;
    }

    public Task SendSetpointNormalizedAsync(int ioa, float value, bool select = false)
    {
        EnsureConnected();
        var cmd = new SetpointCommandNormalized(ioa, value, new SetpointCommandQualifier(select, 0));
        _connection!.SendControlCommand(CauseOfTransmission.ACTIVATION, Cfg.CommonAddress, cmd);
        Log(FrameDirection.Tx, $"归一化设点 C_SE_NA_1 IOA={ioa} 值={value:F5} 预选={select}");
        return Task.CompletedTask;
    }

    public Task SendSetpointScaledAsync(int ioa, int value, bool select = false)
    {
        EnsureConnected();
        var cmd = new SetpointCommandScaled(ioa, new ScaledValue(value), new SetpointCommandQualifier(select, 0));
        _connection!.SendControlCommand(CauseOfTransmission.ACTIVATION, Cfg.CommonAddress, cmd);
        Log(FrameDirection.Tx, $"标度化设点 C_SE_NB_1 IOA={ioa} 值={value} 预选={select}");
        return Task.CompletedTask;
    }

    public Task SendSetpointShortAsync(int ioa, float value, bool select = false)
    {
        EnsureConnected();
        var cmd = new SetpointCommandShort(ioa, value, new SetpointCommandQualifier(select, 0));
        _connection!.SendControlCommand(CauseOfTransmission.ACTIVATION, Cfg.CommonAddress, cmd);
        Log(FrameDirection.Tx, $"浮点设点 C_SE_NC_1 IOA={ioa} 值={value:F3} 预选={select}");
        return Task.CompletedTask;
    }

    public Task SendCounterInterrogationAsync()
    {
        EnsureConnected();
        _connection!.SendCounterInterrogationCommand(CauseOfTransmission.ACTIVATION, Cfg.CommonAddress, 0);
        Log(FrameDirection.Tx, $"电度总召 C_CI_NA_1 CA={Cfg.CommonAddress}");
        return Task.CompletedTask;
    }

    public Task SendClockSyncAsync()
    {
        EnsureConnected();
        var now = DateTime.Now;
        _connection!.SendClockSyncCommand(Cfg.CommonAddress, new CP56Time2a(now));
        Log(FrameDirection.Tx, $"时钟同步 C_CS_NA_1 {now:HH:mm:ss.fff}");
        return Task.CompletedTask;
    }

    private bool OnAsduReceived(object parameter, ASDU asdu)
    {
        try
        {
            var raw = _lastReceivedAsduBytes;
            _lastReceivedAsduBytes = null;
            ApplyPoints(IecAsduCodec.Decode(asdu, AppParams, raw));
            Log(FrameDirection.Rx, $"ASDU {asdu.TypeId} · COT={asdu.Cot} · CA={asdu.Ca} · 元素={asdu.NumberOfElements}", raw ?? asdu.AsByteArray());
        }
        catch (Exception ex) { Notify($"解析 ASDU 失败：{ex.Message}"); }
        return true;
    }

    private void OnConnectionEvent(object parameter, ConnectionEvent evt)
    {
        switch (evt)
        {
            case ConnectionEvent.OPENED:
                SetState(LinkState.Online);
                Notify("TCP 链路已建立");
                break;
            case ConnectionEvent.STARTDT_CON_RECEIVED:
                Notify("STARTDT 已确认，数据传输就绪");
                if (Cfg.AutoInterrogation) StartAutoInterrogation();
                break;
            case ConnectionEvent.STOPDT_CON_RECEIVED:
                Notify("STOPDT 已确认");
                break;
            case ConnectionEvent.CLOSED:
                SetState(LinkState.Starting);
                Notify("链路已断开");
                break;
            case ConnectionEvent.CONNECT_FAILED:
                SetState(LinkState.Fault);
                Notify("连接失败，请检查地址/端口");
                break;
        }
    }

    private void StartAutoInterrogation()
    {
        if (_autoInterrogationTask is not null) return;
        _autoInterrogationTask = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(Math.Max(0, Cfg.InterrogationDelayMs));
                var period = TimeSpan.FromSeconds(Math.Max(1, Cfg.InterrogationPeriodSec));
                using var timer = new PeriodicTimer(period);
                while (_connection is not null)
                {
                    try
                    {
                        _connection.SendInterrogationCommand(CauseOfTransmission.ACTIVATION,
                            Cfg.CommonAddress, (byte)Cfg.Qoi);
                        Log(FrameDirection.Tx, $"自动总召 C_IC_NA_1 QOI={Cfg.Qoi} CA={Cfg.CommonAddress}");
                    }
                    catch { /* 链路瞬时不可用，等待下个周期 */ }
                    await timer.WaitForNextTickAsync();
                }
            }
            catch (OperationCanceledException) { /* 停止 */ }
        });
    }

    private void EnsureConnected()
    {
        if (_connection is null) throw new InvalidOperationException("会话尚未启动");
    }
}
