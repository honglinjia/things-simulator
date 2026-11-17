using System.IO;
using System.IO.Ports;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using lib60870;
using lib60870.CS101;
using lib60870.linklayer;

namespace ThingsSimulator.Protocols.IEC60870;

/// <summary>IEC 60870-5-101 主站（串口）。</summary>
public sealed class Iec101MasterSession : IecSessionBase, IMasterSession
{
    private SerialPort? _port;
    private TcpClientVirtualSerialPort? _tcpClient;
    private CS101Master? _master;
    private Task? _autoInterrogationTask;
    private byte[]? _lastReceivedAsduBytes;

    public Iec101MasterSession(SessionConfig config) : base(config) { }

    public override Task StartAsync()
    {
        try
        {
            var link = new LinkLayerParameters
            {
                AddressLength = Cfg.LinkAddressLength,
                TimeoutForACK = Cfg.TimeoutForAck,
                TimeoutRepeat = Cfg.TimeoutForAck,
                UseSingleCharACK = Cfg.UseSingleCharAck
            };

            var mode = Cfg.BalancedMode ? LinkLayerMode.BALANCED : LinkLayerMode.UNBALANCED;
            if (Cfg.Transport == TransportMode.Tcp)
            {
                _tcpClient = new TcpClientVirtualSerialPort(Cfg.Host, Cfg.Port);
                _tcpClient.Start();
                _master = new CS101Master(_tcpClient, mode, link, AppParams);
            }
            else
            {
                _port = new SerialPort(Cfg.SerialPort, Cfg.BaudRate, ParseParity(Cfg.Parity), Cfg.DataBits, ParseStopBits(Cfg.StopBits));
                _port.Open();
                _master = new CS101Master(_port, mode, link, AppParams);
            }

            _master.OwnAddress = Cfg.LinkOwnAddress;
            _master.SetASDUReceivedHandler(OnAsduReceived, null);
            _master.SetLinkLayerStateChangedHandler(OnLinkStateChanged, null);
            _master.SetReceivedRawMessageHandler((_, msg, len) =>
            {
                Log(FrameDirection.Rx, "链路原始帧", msg.AsSpan(0, len).ToArray());
                // FT1.2 可变长帧：68 L L 68 C A... ASDU CS 16。
                if (len >= 6 && msg[0] == 0x68 && msg[1] == msg[2])
                {
                    int addressLength = Math.Max(0, Cfg.LinkAddressLength);
                    int asduStart = 5 + addressLength;
                    int asduLength = msg[1] - addressLength - 1;
                    if (asduLength > 0 && asduStart + asduLength <= len)
                        _lastReceivedAsduBytes = msg.AsSpan(asduStart, asduLength).ToArray();
                }
                return true;
            }, null);
            _master.SetSentRawMessageHandler((_, msg, len) =>
            {
                Log(FrameDirection.Tx, "链路原始帧", msg.AsSpan(0, len).ToArray());
                return true;
            }, null);

            if (!Cfg.BalancedMode) _master.AddSlave(Cfg.LinkPeerAddress);
            _master.Start();

            SetState(LinkState.Starting);
            Notify(Cfg.Transport == TransportMode.Tcp
                ? $"TCP 虚拟串口主站已启动 {Cfg.Host}:{Cfg.Port}"
                : $"已打开串口 {Cfg.SerialPort} @ {Cfg.BaudRate}");
        }
        catch (Exception ex)
        {
            SetState(LinkState.Fault);
            Notify($"101 主站启动失败：{ex.Message}");
        }
        return Task.CompletedTask;
    }

    public override Task StopAsync()
    {
        _autoInterrogationTask = null;
        _lastReceivedAsduBytes = null;
        try { _master?.Stop(); } catch { /* ignore */ }
        try { _tcpClient?.Stop(); } catch { /* ignore */ }
        try { _port?.Close(); } catch { /* ignore */ }
        _master = null;
        _tcpClient = null;
        _port = null;
        SetState(LinkState.Offline);
        return Task.CompletedTask;
    }

    public Task SendInterrogationAsync(byte qoi)
    {
        Ensure();
        _master!.SendInterrogationCommand(CauseOfTransmission.ACTIVATION, Cfg.CommonAddress, qoi);
        Log(FrameDirection.Tx, $"总召唤 C_IC_NA_1 QOI={qoi}");
        return Task.CompletedTask;
    }

    public Task SendReadAsync(int ioa)
    {
        Ensure();
        _master!.SendReadCommand(Cfg.CommonAddress, ioa);
        Log(FrameDirection.Tx, $"读命令 C_RD_NA_1 IOA={ioa}");
        return Task.CompletedTask;
    }

    public Task SendSingleCommandAsync(int ioa, bool on, bool select = false)
    {
        Ensure();
        var command = new SingleCommand(ioa, on, select, 0);
        _master!.SendControlCommand(CauseOfTransmission.ACTIVATION, Cfg.CommonAddress, command);
        Log(FrameDirection.Tx, $"单点命令 C_SC_NA_1 IOA={ioa} 值={(on ? "合" : "分")}");
        return Task.CompletedTask;
    }

    public Task SendDoubleCommandAsync(int ioa, int state, bool select = false)
    {
        Ensure();
        var command = new DoubleCommand(ioa, state, select, 0);
        _master!.SendControlCommand(CauseOfTransmission.ACTIVATION, Cfg.CommonAddress, command);
        Log(FrameDirection.Tx, $"双点命令 C_DC_NA_1 IOA={ioa} 状态={state}");
        return Task.CompletedTask;
    }

    public Task SendSetpointNormalizedAsync(int ioa, float value, bool select = false)
    {
        Ensure();
        var cmd = new SetpointCommandNormalized(ioa, value, new SetpointCommandQualifier(select, 0));
        _master!.SendControlCommand(CauseOfTransmission.ACTIVATION, Cfg.CommonAddress, cmd);
        Log(FrameDirection.Tx, $"归一化设点 C_SE_NA_1 IOA={ioa} 值={value:F5}");
        return Task.CompletedTask;
    }

    public Task SendSetpointScaledAsync(int ioa, int value, bool select = false)
    {
        Ensure();
        var cmd = new SetpointCommandScaled(ioa, new ScaledValue(value), new SetpointCommandQualifier(select, 0));
        _master!.SendControlCommand(CauseOfTransmission.ACTIVATION, Cfg.CommonAddress, cmd);
        Log(FrameDirection.Tx, $"标度化设点 C_SE_NB_1 IOA={ioa} 值={value}");
        return Task.CompletedTask;
    }

    public Task SendSetpointShortAsync(int ioa, float value, bool select = false)
    {
        Ensure();
        var cmd = new SetpointCommandShort(ioa, value, new SetpointCommandQualifier(select, 0));
        _master!.SendControlCommand(CauseOfTransmission.ACTIVATION, Cfg.CommonAddress, cmd);
        Log(FrameDirection.Tx, $"浮点设点 C_SE_NC_1 IOA={ioa} 值={value:F3}");
        return Task.CompletedTask;
    }

    public Task SendCounterInterrogationAsync()
    {
        Ensure();
        _master!.SendCounterInterrogationCommand(CauseOfTransmission.ACTIVATION, Cfg.CommonAddress, 0);
        Log(FrameDirection.Tx, $"电度总召 C_CI_NA_1 CA={Cfg.CommonAddress}");
        return Task.CompletedTask;
    }

    public Task SendClockSyncAsync()
    {
        Ensure();
        var now = DateTime.Now;
        _master!.SendClockSyncCommand(Cfg.CommonAddress, new CP56Time2a(now));
        Log(FrameDirection.Tx, $"时钟同步 C_CS_NA_1 {now:HH:mm:ss.fff}");
        return Task.CompletedTask;
    }

    private bool OnAsduReceived(object parameter, int ca, ASDU asdu)
    {
        try
        {
            var raw = _lastReceivedAsduBytes;
            _lastReceivedAsduBytes = null;
            ApplyPoints(IecAsduCodec.Decode(asdu, AppParams, raw));
            Log(FrameDirection.Rx, $"ASDU {asdu.TypeId} · COT={asdu.Cot} · CA={ca} · 元素={asdu.NumberOfElements}", raw ?? asdu.AsByteArray());
        }
        catch (Exception ex) { Notify($"解析 ASDU 失败：{ex.Message}"); }
        return true;
    }

    private void OnLinkStateChanged(object parameter, int address, LinkLayerState state)
    {
        SetState(state == LinkLayerState.AVAILABLE ? LinkState.Online :
                 state == LinkLayerState.ERROR ? LinkState.Fault : LinkState.Starting);
        Notify(address >= 0 ? $"链路层对端 {address} 状态：{state}" : $"链路层状态：{state}");
        if (state == LinkLayerState.AVAILABLE && Cfg.AutoInterrogation) StartAutoInterrogation();
    }

    private void StartAutoInterrogation()
    {
        if (_autoInterrogationTask is not null) return;
        _autoInterrogationTask = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(Math.Max(0, Cfg.InterrogationDelayMs));
                using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, Cfg.InterrogationPeriodSec)));
                while (_master is not null)
                {
                    try
                    {
                        _master.SendInterrogationCommand(CauseOfTransmission.ACTIVATION,
                            Cfg.CommonAddress, (byte)Cfg.Qoi);
                        Log(FrameDirection.Tx, $"自动总召 C_IC_NA_1 QOI={Cfg.Qoi}");
                    }
                    catch { /* 链路瞬时不可用 */ }
                    await timer.WaitForNextTickAsync();
                }
            }
            catch (OperationCanceledException) { /* 停止 */ }
        });
    }

    private void Ensure()
    {
        if (_master is null) throw new InvalidOperationException("串口会话尚未启动");
    }

    private static Parity ParseParity(string value) => value?.ToUpperInvariant() switch
    {
        "EVEN" => Parity.Even,
        "ODD" => Parity.Odd,
        "MARK" => Parity.Mark,
        "SPACE" => Parity.Space,
        _ => Parity.None
    };

    private static StopBits ParseStopBits(int value) => value switch
    {
        0 => StopBits.None,
        2 => StopBits.Two,
        15 => StopBits.OnePointFive,
        _ => StopBits.One
    };
}
