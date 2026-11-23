using System.IO.Ports;
using System.Net;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.IEC60870;

/// <summary>IEC 60870-5-101 主站（串口 / TCP 虚拟串口，自研 FT1.2 栈）。</summary>
public sealed class Iec101MasterSession : IecSessionBase, IMasterSession
{
    private SerialPort? _port;
    private Iec101TcpClient? _tcpClient;
    private Iec101Link? _link;
    private Task? _autoInterrogationTask;

    public Iec101MasterSession(SessionConfig config) : base(config) { }

    public override Task StartAsync()
    {
        try
        {
            Stream stream;
            if (Cfg.Transport == TransportMode.Tcp)
            {
                _tcpClient = new Iec101TcpClient(Cfg.Host, Cfg.Port, Cfg.T0);
                stream = _tcpClient.Stream;
            }
            else
            {
                _port = new SerialPort(Cfg.SerialPort, Cfg.BaudRate, ParseParity(Cfg.Parity),
                    Cfg.DataBits, ParseStopBits(Cfg.StopBits));
                _port.Open();
                stream = _port.BaseStream;
            }
            _link = new Iec101Link(stream, AppParams, Cfg.LinkAddressLength,
                Cfg.LinkOwnAddress, Cfg.UseSingleCharAck, primary: true);
            _link.RawReceived += raw => Log(FrameDirection.Rx, "链路原始帧", raw);
            _link.RawSent += raw => Log(FrameDirection.Tx, "链路原始帧", raw);
            _link.Notice += Notify;
            _link.AsduReceived += asdu =>
            {
                ApplyPoints(IecAsduCodec.Decode(asdu, AppParams));
                Log(FrameDirection.Rx,
                    $"ASDU {asdu.TypeId} · COT={(byte)asdu.Cot} · CA={asdu.Ca} · 元素={asdu.Count}",
                    asdu.Encode(AppParams));
            };
            _link.Start();

            SetState(LinkState.Online);
            Notify(Cfg.Transport == TransportMode.Tcp
                ? $"TCP 虚拟串口主站已启动 {Cfg.Host}:{Cfg.Port}"
                : $"已打开串口 {Cfg.SerialPort} @ {Cfg.BaudRate}");
            if (Cfg.AutoInterrogation) StartAutoInterrogation();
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
        try { _link?.Dispose(); } catch { }
        try { _tcpClient?.Dispose(); } catch { }
        try { _port?.Close(); } catch { }
        _link = null;
        _tcpClient = null;
        _port = null;
        SetState(LinkState.Offline);
        return Task.CompletedTask;
    }

    private void SendCommand(IecTypeId type, int ioa, byte[] data, string text, bool confirm = true)
    {
        Ensure();
        var asdu = new IecAsdu(type, IecCot.ACTIVATION, AppParams, Cfg.CommonAddress, (byte)Cfg.SourceAddress);
        asdu.Add(ioa, data);
        _link!.SendAsdu(asdu, Cfg.LinkPeerAddress, confirm);
        Log(FrameDirection.Tx, text);
    }

    public Task SendInterrogationAsync(byte qoi)
    {
        SendCommand(IecTypeId.C_IC_NA_1, 0, IecElements.Interrogation(qoi),
            $"总召唤 C_IC_NA_1 QOI={qoi}", false);
        return Task.CompletedTask;
    }

    public Task SendReadAsync(int ioa)
    {
        SendCommand(IecTypeId.C_RD_NA_1, ioa, [], $"读命令 C_RD_NA_1 IOA={ioa}", false);
        return Task.CompletedTask;
    }

    public Task SendSingleCommandAsync(int ioa, bool on, bool select = false)
    {
        SendCommand(IecTypeId.C_SC_NA_1, ioa, IecElements.Single(on, select),
            $"单点命令 C_SC_NA_1 IOA={ioa} 值={(on ? "合" : "分")}");
        return Task.CompletedTask;
    }

    public Task SendDoubleCommandAsync(int ioa, int state, bool select = false)
    {
        SendCommand(IecTypeId.C_DC_NA_1, ioa, IecElements.Double(state, select),
            $"双点命令 C_DC_NA_1 IOA={ioa} 状态={state}");
        return Task.CompletedTask;
    }

    public Task SendSetpointNormalizedAsync(int ioa, float value, bool select = false)
    {
        SendCommand(IecTypeId.C_SE_NA_1, ioa, IecElements.SetpointNormalized(value, select),
            $"归一化设点 C_SE_NA_1 IOA={ioa} 值={value:F5}");
        return Task.CompletedTask;
    }

    public Task SendSetpointScaledAsync(int ioa, int value, bool select = false)
    {
        SendCommand(IecTypeId.C_SE_NB_1, ioa, IecElements.SetpointScaled(value, select),
            $"标度化设点 C_SE_NB_1 IOA={ioa} 值={value}");
        return Task.CompletedTask;
    }

    public Task SendSetpointShortAsync(int ioa, float value, bool select = false)
    {
        SendCommand(IecTypeId.C_SE_NC_1, ioa, IecElements.SetpointShort(value, select),
            $"浮点设点 C_SE_NC_1 IOA={ioa} 值={value:F3}");
        return Task.CompletedTask;
    }

    public Task SendCounterInterrogationAsync()
    {
        SendCommand(IecTypeId.C_CI_NA_1, 0, [0], $"电度总召 C_CI_NA_1 CA={Cfg.CommonAddress}", false);
        return Task.CompletedTask;
    }

    public Task SendClockSyncAsync()
    {
        var now = DateTime.Now;
        SendCommand(IecTypeId.C_CS_NA_1, 0, IecElements.ClockSync(now),
            $"时钟同步 C_CS_NA_1 {now:HH:mm:ss.fff}");
        return Task.CompletedTask;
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
                while (_link is not null)
                {
                    try { await SendInterrogationAsync((byte)Cfg.Qoi); }
                    catch { /* 链路瞬时不可用 */ }
                    await timer.WaitForNextTickAsync();
                }
            }
            catch (OperationCanceledException) { }
        });
    }

    private void Ensure()
    {
        if (_link is null) throw new InvalidOperationException("串口会话尚未启动");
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
