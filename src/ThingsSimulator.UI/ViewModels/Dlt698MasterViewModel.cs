using CommunityToolkit.Mvvm.Input;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.Dlt;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>DL/T 698.45 面向对象数据交换主站页面。</summary>
public partial class Dlt698MasterViewModel : SessionTabViewModel
{
    private string _transport = "TCP";
    private string _host = "127.0.0.1";
    private string _localAddress = "0.0.0.0";
    private int _port = 6980;
    private string _serialPort = "COM1";
    private int _baudRate = 9600;
    private int _dataBits = 8;
    private int _stopBits = 1;
    private string _parity = "None";
    private string _clientAddress = "01";
    private string _logicAddress = "02";
    private int _pollIntervalMs = 2000;
    private bool _autoPoll = true;
    private int _responseTimeoutMs = 1500;
    private bool _autoReconnect = true;
    private string _oiHex = "2000";
    private string _writeValue = "12345.67";

    public Dlt698MasterViewModel(IProtocolSession session)
        : base(session, "DL/T 698.45 主站", "DL/T 698.45 · 面向对象数据交换")
    {
        var cfg = (Dlt698Config)session.Config;
        _transport = cfg.Transport == TransportMode.Tcp ? "TCP" : "串口";
        _host = cfg.Host; _localAddress = cfg.LocalAddress; _port = cfg.Port;
        _serialPort = cfg.SerialPort; _baudRate = cfg.BaudRate; _dataBits = cfg.DataBits;
        _stopBits = cfg.StopBits; _parity = cfg.Parity;
        _clientAddress = cfg.ClientAddress; _logicAddress = cfg.LogicAddress;
        _pollIntervalMs = cfg.PollIntervalMs; _autoPoll = cfg.AutoPoll;
        _responseTimeoutMs = cfg.ResponseTimeoutMs; _autoReconnect = cfg.AutoReconnect;
        if (Points.Count > 0) { _oiHex = Points[0].IoA.ToString("X4", System.Globalization.CultureInfo.InvariantCulture); _writeValue = Points[0].Value; }
    }

    private IDlt698MasterSession Master => (IDlt698MasterSession)Session;

    public string Transport { get => _transport; set => SetProperty(ref _transport, value); }
    public IReadOnlyList<string> Transports { get; } = new[] { "TCP", "串口" };
    public string Host { get => _host; set => SetProperty(ref _host, value); }
    public string LocalAddress { get => _localAddress; set => SetProperty(ref _localAddress, value); }
    public int Port { get => _port; set => SetProperty(ref _port, value); }
    public string SerialPort { get => _serialPort; set => SetProperty(ref _serialPort, value); }
    public int BaudRate { get => _baudRate; set => SetProperty(ref _baudRate, value); }
    public int DataBits { get => _dataBits; set => SetProperty(ref _dataBits, value); }
    public int StopBits { get => _stopBits; set => SetProperty(ref _stopBits, value); }
    public string Parity { get => _parity; set => SetProperty(ref _parity, value); }
    public IReadOnlyList<string> Parities { get; } = new[] { "None", "Even", "Odd" };
    public string ClientAddress { get => _clientAddress; set => SetProperty(ref _clientAddress, value); }
    public string LogicAddress { get => _logicAddress; set => SetProperty(ref _logicAddress, value); }
    public int PollIntervalMs { get => _pollIntervalMs; set => SetProperty(ref _pollIntervalMs, value); }
    public bool AutoPoll { get => _autoPoll; set => SetProperty(ref _autoPoll, value); }
    public int ResponseTimeoutMs { get => _responseTimeoutMs; set => SetProperty(ref _responseTimeoutMs, value); }
    public bool AutoReconnect { get => _autoReconnect; set => SetProperty(ref _autoReconnect, value); }

    /// <summary>对象标识 OI：点表 IoA 与 OI 一致，界面统一以四位十六进制输入/显示（如 2000 或 0x2000）。</summary>
    public string OiHex { get => _oiHex; set => SetProperty(ref _oiHex, value); }
    public string WriteValue { get => _writeValue; set => SetProperty(ref _writeValue, value); }

    private bool TryParseOiHex(out int oi)
    {
        string text = (_oiHex ?? string.Empty).Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) text = text[2..];
        bool ok = int.TryParse(text, System.Globalization.NumberStyles.HexNumber,
            System.Globalization.CultureInfo.InvariantCulture, out oi) && oi is >= 0 and <= 0xFFFF;
        return ok;
    }

    [RelayCommand]
    private async Task ReadAll()
    {
        try { await Master.ReadAllAsync(); }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private async Task ReadObject()
    {
        if (!TryParseOiHex(out int oi)) { Report("OI 请输入 0000~FFFF 的十六进制数（如 2000 或 0x2000）"); return; }
        try { await Master.ReadObjectAsync(oi); }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private async Task WriteObject()
    {
        if (!TryParseOiHex(out int oi)) { Report("OI 请输入 0000~FFFF 的十六进制数（如 2000 或 0x2000）"); return; }
        try { await Master.WriteObjectAsync(oi, WriteValue); }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private async Task SyncTime()
    {
        try { await Master.SyncTimeAsync(); }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private void Pick(PointItem? point)
    {
        if (point is null) return;
        OiHex = point.IoA.ToString("X4", System.Globalization.CultureInfo.InvariantCulture);
        WriteValue = point.Value;
    }

    protected override void ApplyConfig()
    {
        base.ApplyConfig();
        var cfg = (Dlt698Config)Session.Config;
        cfg.Transport = Transport == "TCP" ? TransportMode.Tcp : TransportMode.Serial;
        cfg.Host = Host; cfg.LocalAddress = LocalAddress; cfg.Port = Port;
        cfg.SerialPort = SerialPort; cfg.BaudRate = BaudRate; cfg.DataBits = DataBits;
        cfg.StopBits = StopBits; cfg.Parity = Parity;
        cfg.ClientAddress = ClientAddress; cfg.LogicAddress = LogicAddress;
        cfg.PollIntervalMs = PollIntervalMs; cfg.AutoPoll = AutoPoll;
        cfg.ResponseTimeoutMs = ResponseTimeoutMs; cfg.AutoReconnect = AutoReconnect;
    }
}
