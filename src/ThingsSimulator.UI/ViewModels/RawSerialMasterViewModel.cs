using CommunityToolkit.Mvvm.Input;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.RawSerial;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>裸串口主站：文本帧发送、周期发送、帧格式配置。</summary>
public partial class RawSerialMasterViewModel : SessionTabViewModel
{
    private string _host = "127.0.0.1";
    private int _port = 6000;
    private string _transport = "TCP";
    private string _serialPort = "COM1";
    private int _baudRate = 9600;
    private string _parity = "None";
    private int _dataBits = 8;
    private int _stopBits = 1;
    private string _frameDelimiter = "LF";
    private string _encoding = "UTF8";
    private bool _autoSend = true;
    private int _sendPeriodMs = 2000;
    private string _sendText = "PING";

    public RawSerialMasterViewModel(IProtocolSession session) : base(session, "裸串口 主站", "文本帧 · 周期发送与接收")
    {
        var c = Cfg;
        _transport = c.Transport == TransportMode.Tcp ? "TCP" : "串口";
        _host = c.Host; _port = c.Port;
        _serialPort = c.SerialPort; _baudRate = c.BaudRate; _parity = c.Parity;
        _dataBits = c.DataBits; _stopBits = c.StopBits;
        _frameDelimiter = c.FrameDelimiter; _encoding = c.Encoding;
        _autoSend = c.AutoSend; _sendPeriodMs = c.SendPeriodMs; _sendText = c.SendText;
    }

    private RawSerialConfig Cfg => (RawSerialConfig)Session.Config;
    private RawSerialMasterSession Raw => (RawSerialMasterSession)Session;

    public string Host { get => _host; set => SetProperty(ref _host, value); }
    public int Port { get => _port; set => SetProperty(ref _port, value); }
    public string Transport { get => _transport; set => SetProperty(ref _transport, value); }
    public IReadOnlyList<string> Transports { get; } = new[] { "TCP", "串口" };
    public string SerialPort { get => _serialPort; set => SetProperty(ref _serialPort, value); }
    public int BaudRate { get => _baudRate; set => SetProperty(ref _baudRate, value); }
    public string Parity { get => _parity; set => SetProperty(ref _parity, value); }
    public IReadOnlyList<string> Parities { get; } = new[] { "None", "Even", "Odd" };
    public int DataBits { get => _dataBits; set => SetProperty(ref _dataBits, value); }
    public int StopBits { get => _stopBits; set => SetProperty(ref _stopBits, value); }
    public string FrameDelimiter { get => _frameDelimiter; set => SetProperty(ref _frameDelimiter, value); }
    public IReadOnlyList<string> Delimiters { get; } = new[] { "LF", "CR", "CRLF", "None" };
    public string Encoding { get => _encoding; set => SetProperty(ref _encoding, value); }
    public IReadOnlyList<string> Encodings { get; } = new[] { "UTF8", "ASCII", "Hex" };
    public bool AutoSend { get => _autoSend; set => SetProperty(ref _autoSend, value); }
    public int SendPeriodMs { get => _sendPeriodMs; set => SetProperty(ref _sendPeriodMs, value); }
    public string SendText { get => _sendText; set => SetProperty(ref _sendText, value); }

    [RelayCommand]
    private async Task SendOnce()
    {
        ApplyConfig();
        try { await Raw.SendTextAsync(SendText); }
        catch (Exception ex) { Report(ex.Message); }
    }

    protected override void ApplyConfig()
    {
        var c = Cfg;
        c.Transport = Transport == "TCP" ? TransportMode.Tcp : TransportMode.Serial;
        c.Host = Host; c.Port = Port;
        c.SerialPort = SerialPort; c.BaudRate = BaudRate; c.Parity = Parity;
        c.DataBits = DataBits; c.StopBits = StopBits;
        c.FrameDelimiter = FrameDelimiter; c.Encoding = Encoding;
        c.AutoSend = AutoSend; c.SendPeriodMs = SendPeriodMs; c.SendText = SendText;
    }
}
