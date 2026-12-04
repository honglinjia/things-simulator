using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>裸串口从站：文本帧接收、回显、自动应答配置。</summary>
public sealed class RawSerialSlaveViewModel : SessionTabViewModel
{
    private string _localAddress = "0.0.0.0";
    private int _port = 6000;
    private string _transport = "TCP";
    private string _serialPort = "COM1";
    private int _baudRate = 9600;
    private string _parity = "None";
    private int _dataBits = 8;
    private int _stopBits = 1;
    private string _frameDelimiter = "LF";
    private string _encoding = "UTF8";
    private bool _echoEnabled = true;
    private bool _autoReply = true;
    private string _replyText = "PONG";

    public RawSerialSlaveViewModel(IProtocolSession session) : base(session, "裸串口 从站", "文本帧 · 回显与自动应答")
    {
        var c = Cfg;
        _transport = c.Transport == TransportMode.Tcp ? "TCP" : "串口";
        _localAddress = c.LocalAddress; _port = c.Port;
        _serialPort = c.SerialPort; _baudRate = c.BaudRate; _parity = c.Parity;
        _dataBits = c.DataBits; _stopBits = c.StopBits;
        _frameDelimiter = c.FrameDelimiter; _encoding = c.Encoding;
        _echoEnabled = c.EchoEnabled; _autoReply = c.AutoReply; _replyText = c.ReplyText;
    }

    private RawSerialConfig Cfg => (RawSerialConfig)Session.Config;

    public string LocalAddress { get => _localAddress; set => SetProperty(ref _localAddress, value); }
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
    public bool EchoEnabled { get => _echoEnabled; set => SetProperty(ref _echoEnabled, value); }
    public bool AutoReply { get => _autoReply; set => SetProperty(ref _autoReply, value); }
    public string ReplyText { get => _replyText; set => SetProperty(ref _replyText, value); }

    protected override void ApplyConfig()
    {
        var c = Cfg;
        c.Transport = Transport == "TCP" ? TransportMode.Tcp : TransportMode.Serial;
        c.LocalAddress = LocalAddress; c.Port = Port;
        c.SerialPort = SerialPort; c.BaudRate = BaudRate; c.Parity = Parity;
        c.DataBits = DataBits; c.StopBits = StopBits;
        c.FrameDelimiter = FrameDelimiter; c.Encoding = Encoding;
        c.EchoEnabled = EchoEnabled; c.AutoReply = AutoReply; c.ReplyText = ReplyText;
    }
}
