using CommunityToolkit.Mvvm.Input;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.Modbus;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>Modbus 主站标签页（TCP/RTU 共用）：连接参数、标准功能码读写。</summary>
public partial class ModbusMasterViewModel : SessionTabViewModel
{
    private string _host = "127.0.0.1";
    private string _localAddress = "0.0.0.0";
    private int _port = 502;
    private int _slaveId = 1;
    private int _startAddress = 0;
    private int _quantity = 8;
    private int _writeAddress = 0;
    private int _writeValue = 1;
    private bool _writeOn = true;
    private bool _autoPoll = true;
    private int _pollIntervalMs = 1000;
    private string _transport = "TCP";
    private string _serialPort = "COM1";
    private int _baudRate = 9600;
    private string _parity = "None";
    private int _dataBits = 8;
    private int _stopBits = 1;

    public ModbusMasterViewModel(IProtocolSession session)
        : base(session,
               session.Config.Protocol == ProtocolKind.ModbusRtu ? "Modbus RTU 主站" : "Modbus TCP 主站",
               session.Config.Protocol == ProtocolKind.ModbusRtu
                   ? "NModbus RTU · CRC16 · 串口/TCP 虚拟串口 · 轮询"
                   : "NModbus MBAP · 标准功能码 · 线圈/寄存器读写")
    {
        var cfg = (ModbusConfig)session.Config;
        _host = cfg.Host;
        _localAddress = cfg.LocalAddress;
        _port = cfg.Port;
        _slaveId = cfg.SlaveId;
        _autoPoll = cfg.AutoPoll;
        _pollIntervalMs = cfg.PollIntervalMs;
        _startAddress = cfg.ReadStartAddress;
        _quantity = Math.Min(cfg.ReadQuantity, 8);
        _transport = cfg.Transport == TransportMode.Tcp ? "TCP" : "串口";
        _serialPort = cfg.SerialPort;
        _baudRate = cfg.BaudRate;
        _parity = cfg.Parity;
        _dataBits = cfg.DataBits;
        _stopBits = cfg.StopBits;
    }

    private IModbusMasterSession Mb => (IModbusMasterSession)Session;
    private ModbusConfig Cfg => (ModbusConfig)Session.Config;

    public string Host { get => _host; set => SetProperty(ref _host, value); }
    public string LocalAddress { get => _localAddress; set => SetProperty(ref _localAddress, value); }
    public int Port { get => _port; set => SetProperty(ref _port, value); }
    public int SlaveId { get => _slaveId; set => SetProperty(ref _slaveId, value); }
    public int StartAddress { get => _startAddress; set => SetProperty(ref _startAddress, value); }
    public int Quantity { get => _quantity; set => SetProperty(ref _quantity, value); }
    public int WriteAddress { get => _writeAddress; set => SetProperty(ref _writeAddress, value); }
    public int WriteValue { get => _writeValue; set => SetProperty(ref _writeValue, value); }
    public bool WriteOn { get => _writeOn; set => SetProperty(ref _writeOn, value); }
    public bool AutoPoll { get => _autoPoll; set => SetProperty(ref _autoPoll, value); }
    public int PollIntervalMs { get => _pollIntervalMs; set => SetProperty(ref _pollIntervalMs, value); }
    public string Transport { get => _transport; set => SetProperty(ref _transport, value); }
    public IReadOnlyList<string> Transports { get; } = new[] { "TCP", "串口" };
    public string SerialPort { get => _serialPort; set => SetProperty(ref _serialPort, value); }
    public int BaudRate { get => _baudRate; set => SetProperty(ref _baudRate, value); }
    public string Parity { get => _parity; set => SetProperty(ref _parity, value); }
    public IReadOnlyList<string> Parities { get; } = new[] { "None", "Even", "Odd" };
    public int DataBits { get => _dataBits; set => SetProperty(ref _dataBits, value); }
    public int StopBits { get => _stopBits; set => SetProperty(ref _stopBits, value); }

    [RelayCommand] private Task ReadCoils() => Run(() => Mb.ReadCoilsAsync(StartAddress, Quantity));
    [RelayCommand] private Task ReadDiscrete() => Run(() => Mb.ReadDiscreteInputsAsync(StartAddress, Quantity));
    [RelayCommand] private Task ReadHolding() => Run(() => Mb.ReadHoldingRegistersAsync(StartAddress, Quantity));
    [RelayCommand] private Task ReadInputRegs() => Run(() => Mb.ReadInputRegistersAsync(StartAddress, Quantity));
    [RelayCommand] private Task WriteCoil() => Run(() => Mb.WriteSingleCoilAsync(WriteAddress, WriteOn));
    [RelayCommand] private Task WriteRegister() => Run(() => Mb.WriteSingleRegisterAsync(WriteAddress, WriteValue));

    private async Task Run(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) { Report(ex.Message); }
    }

    [RelayCommand]
    private void Pick(PointItem? point)
    {
        if (point is null) return;
        WriteAddress = point.IoA;
        StartAddress = point.IoA;
    }

    protected override void ApplyConfig()
    {
        var cfg = Cfg;
        cfg.Host = Host;
        cfg.LocalAddress = LocalAddress;
        cfg.Port = Port;
        cfg.SlaveId = SlaveId;
        cfg.AutoPoll = AutoPoll;
        cfg.PollIntervalMs = PollIntervalMs;
        cfg.ReadStartAddress = StartAddress;
        cfg.ReadQuantity = Quantity;
        cfg.Transport = Transport == "TCP" ? TransportMode.Tcp : TransportMode.Serial;
        cfg.SerialPort = SerialPort;
        cfg.BaudRate = BaudRate;
        cfg.Parity = Parity;
        cfg.DataBits = DataBits;
        cfg.StopBits = StopBits;
    }
}
