using CommunityToolkit.Mvvm.Input;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.Dlt645;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>DL/T645-2007 主站标签页：链路参数、数据标识读写、广播校时。</summary>
public partial class Dlt645MasterViewModel : SessionTabViewModel
{
    private string _host = "127.0.0.1";
    private string _localAddress = "0.0.0.0";
    private int _port = 6450;
    private string _meterAddress = "000000000001";
    private string _broadcastAddress = "999999999999";
    private int _preambleCount = 4;
    private int _pollIntervalMs = 2000;
    private int _responseTimeoutMs = 1500;
    private bool _autoPoll = true;
    private string _transport = "TCP";
    private string _serialPort = "COM1";
    private int _baudRate = 2400;
    private string _parity = "Even";
    private int _dataBits = 8;
    private int _stopBits = 1;
    private string _readDi = "02010100";
    private string _writeDi = "02010100";
    private string _writeValue = "220.5";
    private string _newAddress = "000000000002";

    public Dlt645MasterViewModel(IProtocolSession session)
        : base(session, "DL/T645-2007 主站", "抄表主站 · DI 轮询 · 读写 / 校时 / 冻结")
    {
        var cfg = (Dlt645Config)session.Config;
        _host = cfg.Host;
        _localAddress = cfg.LocalAddress;
        _port = cfg.Port;
        _meterAddress = cfg.MeterAddress;
        _broadcastAddress = cfg.BroadcastAddress;
        _preambleCount = cfg.PreambleCount;
        _pollIntervalMs = cfg.PollIntervalMs;
        _responseTimeoutMs = cfg.ResponseTimeoutMs;
        _autoPoll = cfg.AutoPoll;
        _transport = cfg.Transport == TransportMode.Tcp ? "TCP" : "串口";
        _serialPort = cfg.SerialPort;
        _baudRate = cfg.BaudRate;
        _parity = cfg.Parity;
        _dataBits = cfg.DataBits;
        _stopBits = cfg.StopBits;
    }

    private IDlt645MasterSession Dlt => (IDlt645MasterSession)Session;
    private Dlt645Config Cfg => (Dlt645Config)Session.Config;

    public string Host { get => _host; set => SetProperty(ref _host, value); }
    public string LocalAddress { get => _localAddress; set => SetProperty(ref _localAddress, value); }
    public int Port { get => _port; set => SetProperty(ref _port, value); }
    public string MeterAddress { get => _meterAddress; set => SetProperty(ref _meterAddress, value); }
    public string BroadcastAddress { get => _broadcastAddress; set => SetProperty(ref _broadcastAddress, value); }
    public int PreambleCount { get => _preambleCount; set => SetProperty(ref _preambleCount, value); }
    public int PollIntervalMs { get => _pollIntervalMs; set => SetProperty(ref _pollIntervalMs, value); }
    public int ResponseTimeoutMs { get => _responseTimeoutMs; set => SetProperty(ref _responseTimeoutMs, value); }
    public bool AutoPoll { get => _autoPoll; set => SetProperty(ref _autoPoll, value); }
    public string Transport { get => _transport; set => SetProperty(ref _transport, value); }
    public IReadOnlyList<string> Transports { get; } = new[] { "TCP", "串口" };
    public string SerialPort { get => _serialPort; set => SetProperty(ref _serialPort, value); }
    public int BaudRate { get => _baudRate; set => SetProperty(ref _baudRate, value); }
    public string Parity { get => _parity; set => SetProperty(ref _parity, value); }
    public IReadOnlyList<string> Parities { get; } = new[] { "None", "Even", "Odd" };
    public int DataBits { get => _dataBits; set => SetProperty(ref _dataBits, value); }
    public int StopBits { get => _stopBits; set => SetProperty(ref _stopBits, value); }
    public string ReadDi { get => _readDi; set => SetProperty(ref _readDi, value); }
    public string WriteDi { get => _writeDi; set => SetProperty(ref _writeDi, value); }
    public string WriteValue { get => _writeValue; set => SetProperty(ref _writeValue, value); }
    public string NewAddress { get => _newAddress; set => SetProperty(ref _newAddress, value); }

    [RelayCommand] private Task ReadData() => Run(() => Dlt.ReadDataAsync(ParseDi(ReadDi)));
    [RelayCommand] private Task ReadFollowUp() => Run(() => Dlt.ReadFollowUpAsync(ParseDi(ReadDi)));
    [RelayCommand] private Task ReadAll() => Run(Dlt.ReadAllAsync);
    [RelayCommand] private Task ReadAddress() => Run(Dlt.ReadAddressAsync);
    [RelayCommand] private Task WriteData() => Run(() => Dlt.WriteDataAsync(ParseDi(WriteDi), WriteValue));
    [RelayCommand] private Task WriteAddress() => Run(() => Dlt.WriteAddressAsync(NewAddress));
    [RelayCommand] private Task BroadcastTime() => Run(Dlt.BroadcastTimeAsync);
    [RelayCommand] private Task Freeze() => Run(() => Dlt.FreezeAsync(ParseDi(ReadDi)));

    private async Task Run(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) { Report(ex.Message); }
    }

    /// <summary>界面输入的数据标识：8 位十进制 BCD（如 02010100）直接作为 IoA。</summary>
    private static int ParseDi(string text)
    {
        var digits = new string((text ?? string.Empty).Where(char.IsDigit).Take(8).ToArray());
        return int.TryParse(digits, out var ioa) ? ioa : 0;
    }

    [RelayCommand]
    private void Pick(PointItem? point)
    {
        if (point is null) return;
        ReadDi = point.IoA.ToString("D8");
        WriteDi = ReadDi;
        WriteValue = point.Value;
    }

    protected override void ApplyConfig()
    {
        var cfg = Cfg;
        cfg.Host = Host;
        cfg.LocalAddress = LocalAddress;
        cfg.Port = Port;
        cfg.MeterAddress = MeterAddress;
        cfg.BroadcastAddress = BroadcastAddress;
        cfg.PreambleCount = PreambleCount;
        cfg.PollIntervalMs = PollIntervalMs;
        cfg.ResponseTimeoutMs = ResponseTimeoutMs;
        cfg.AutoPoll = AutoPoll;
        cfg.Transport = Transport == "TCP" ? TransportMode.Tcp : TransportMode.Serial;
        cfg.SerialPort = SerialPort;
        cfg.BaudRate = BaudRate;
        cfg.Parity = Parity;
        cfg.DataBits = DataBits;
        cfg.StopBits = StopBits;
    }
}
