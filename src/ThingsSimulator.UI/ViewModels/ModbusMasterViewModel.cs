using CommunityToolkit.Mvvm.Input;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.Modbus;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>Modbus 主站标签页（TCP/RTU 共用）：连接参数、超时重试、四区轮询与标准功能码读写。</summary>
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
    private string _writeEngineeringText = "220.5";
    private bool _writeOn = true;
    private string _bulkWriteText = "1,0,1,1";
    private bool _autoPoll = true;
    private int _pollIntervalMs = 1000;
    private string _transport = "TCP";
    private string _serialPort = "COM1";
    private int _baudRate = 9600;
    private string _parity = "None";
    private int _dataBits = 8;
    private int _stopBits = 1;
    private int _connectTimeoutMs = 3000;
    private int _readTimeoutMs = 3000;
    private int _writeTimeoutMs = 3000;
    private int _retries = 1;
    private int _waitToRetryMs = 150;
    private int _reconnectDelayMs = 3000;
    private bool _autoReconnect = true;
    private bool _pollCoils = true;
    private int _pollCoilStartAddress = 0;
    private int _pollCoilQuantity = 8;
    private bool _pollDiscreteInputs = true;
    private bool _pollHoldingRegisters = true;
    private bool _pollInputRegisters = true;
    private int _discreteStartAddress = 100;
    private int _discreteQuantity = 4;
    private int _holdingStartAddress = 200;
    private int _holdingQuantity = 4;
    private int _inputStartAddress = 300;
    private int _inputQuantity = 2;
    private string _dataType = "UInt16";
    private string _byteOrder = "ABCD";
    private double _scale = 1;
    private double _offset = 0;
    private int _decimals = 2;
    private bool _oneBasedAddress;
    private string _handshake = "None";
    private bool _rtsEnable;
    private bool _dtrEnable;
    private IReadOnlyList<string> _serialPorts = Array.Empty<string>();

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
        _quantity = cfg.ReadQuantity;
        _pollCoils = cfg.PollCoils;
        _pollCoilStartAddress = cfg.ReadStartAddress;
        _pollCoilQuantity = cfg.ReadQuantity;
        _pollDiscreteInputs = cfg.PollDiscreteInputs;
        _pollHoldingRegisters = cfg.PollHoldingRegisters;
        _pollInputRegisters = cfg.PollInputRegisters;
        _discreteStartAddress = cfg.DiscreteStartAddress;
        _discreteQuantity = cfg.DiscreteQuantity;
        _holdingStartAddress = cfg.HoldingStartAddress;
        _holdingQuantity = cfg.HoldingQuantity;
        _inputStartAddress = cfg.InputStartAddress;
        _inputQuantity = cfg.InputQuantity;
        _dataType = ModbusDataType.IsValid(cfg.DataType) ? cfg.DataType : ModbusDataType.UInt16;
        _byteOrder = ModbusByteOrder.IsValid(cfg.ByteOrder) ? cfg.ByteOrder : ModbusByteOrder.ABCD;
        _scale = cfg.Scale;
        _offset = cfg.Offset;
        _decimals = cfg.Decimals;
        _oneBasedAddress = cfg.OneBasedAddress;
        _connectTimeoutMs = cfg.ConnectTimeoutMs;
        _readTimeoutMs = cfg.ReadTimeoutMs;
        _writeTimeoutMs = cfg.WriteTimeoutMs;
        _retries = cfg.Retries;
        _waitToRetryMs = cfg.WaitToRetryMs;
        _reconnectDelayMs = cfg.ReconnectDelayMs;
        _autoReconnect = cfg.AutoReconnect;
        _transport = cfg.Transport == TransportMode.Tcp ? "TCP" : "串口";
        _serialPort = cfg.SerialPort;
        _baudRate = cfg.BaudRate;
        _parity = cfg.Parity;
        _dataBits = cfg.DataBits;
        _stopBits = cfg.StopBits;
        _handshake = NormalizeHandshake(cfg.Handshake);
        _rtsEnable = cfg.RtsEnable;
        _dtrEnable = cfg.DtrEnable;
        RefreshSerialPortsList();
    }

    private static string NormalizeHandshake(string? value) => value?.Trim().ToUpperInvariant() switch
    {
        "XONXOFF" or "XON/XOFF" => "XOnXOff",
        "REQUESTTOSEND" or "RTSCTS" => "RequestToSend",
        _ => "None"
    };

    private void RefreshSerialPortsList()
    {
        var list = RtuLink.GetPortNames().ToList();
        if (!string.IsNullOrWhiteSpace(SerialPort) && !list.Contains(SerialPort)) list.Insert(0, SerialPort);
        if (list.Count == 0) list.Add("COM1");
        SerialPorts = list;
    }

    private IModbusMasterSession Mb => (IModbusMasterSession)Session;
    private ModbusConfig Cfg => (ModbusConfig)Session.Config;

    // ---- 连接与串口 ----
    public string Host { get => _host; set => SetProperty(ref _host, value); }
    public string LocalAddress { get => _localAddress; set => SetProperty(ref _localAddress, value); }
    public int Port { get => _port; set => SetProperty(ref _port, value); }
    public int SlaveId { get => _slaveId; set => SetProperty(ref _slaveId, value); }
    public string Transport { get => _transport; set => SetProperty(ref _transport, value); }
    public IReadOnlyList<string> Transports { get; } = new[] { "TCP", "串口" };
    public string SerialPort { get => _serialPort; set => SetProperty(ref _serialPort, value); }
    public int BaudRate { get => _baudRate; set => SetProperty(ref _baudRate, value); }
    public string Parity { get => _parity; set => SetProperty(ref _parity, value); }
    public IReadOnlyList<string> Parities { get; } = new[] { "None", "Even", "Odd" };
    public int DataBits { get => _dataBits; set => SetProperty(ref _dataBits, value); }
    public int StopBits { get => _stopBits; set => SetProperty(ref _stopBits, value); }
    public IReadOnlyList<string> SerialPorts { get => _serialPorts; private set => SetProperty(ref _serialPorts, value); }
    public string Handshake { get => _handshake; set => SetProperty(ref _handshake, value); }
    public IReadOnlyList<string> Handshakes { get; } = new[] { "None", "XOnXOff", "RequestToSend" };
    public bool RtsEnable { get => _rtsEnable; set => SetProperty(ref _rtsEnable, value); }
    public bool DtrEnable { get => _dtrEnable; set => SetProperty(ref _dtrEnable, value); }

    [RelayCommand]
    private void RefreshSerialPorts() => RefreshSerialPortsList();

    // ---- 超时 / 重试 / 重连 ----
    public int ConnectTimeoutMs { get => _connectTimeoutMs; set => SetProperty(ref _connectTimeoutMs, value); }
    public int ReadTimeoutMs { get => _readTimeoutMs; set => SetProperty(ref _readTimeoutMs, value); }
    public int WriteTimeoutMs { get => _writeTimeoutMs; set => SetProperty(ref _writeTimeoutMs, value); }
    public int Retries { get => _retries; set => SetProperty(ref _retries, value); }
    public int WaitToRetryMs { get => _waitToRetryMs; set => SetProperty(ref _waitToRetryMs, value); }
    public int ReconnectDelayMs { get => _reconnectDelayMs; set => SetProperty(ref _reconnectDelayMs, value); }
    public bool AutoReconnect { get => _autoReconnect; set => SetProperty(ref _autoReconnect, value); }

    // ---- 自动轮询（四区独立） ----
    public bool AutoPoll { get => _autoPoll; set => SetProperty(ref _autoPoll, value); }
    public int PollIntervalMs { get => _pollIntervalMs; set => SetProperty(ref _pollIntervalMs, value); }
    public bool PollCoils { get => _pollCoils; set => SetProperty(ref _pollCoils, value); }
    public int PollCoilStartAddress { get => _pollCoilStartAddress; set => SetProperty(ref _pollCoilStartAddress, value); }
    public int PollCoilQuantity { get => _pollCoilQuantity; set => SetProperty(ref _pollCoilQuantity, value); }
    public bool PollDiscreteInputs { get => _pollDiscreteInputs; set => SetProperty(ref _pollDiscreteInputs, value); }
    public int DiscreteStartAddress { get => _discreteStartAddress; set => SetProperty(ref _discreteStartAddress, value); }
    public int DiscreteQuantity { get => _discreteQuantity; set => SetProperty(ref _discreteQuantity, value); }
    public bool PollHoldingRegisters { get => _pollHoldingRegisters; set => SetProperty(ref _pollHoldingRegisters, value); }
    public int HoldingStartAddress { get => _holdingStartAddress; set => SetProperty(ref _holdingStartAddress, value); }
    public int HoldingQuantity { get => _holdingQuantity; set => SetProperty(ref _holdingQuantity, value); }
    public bool PollInputRegisters { get => _pollInputRegisters; set => SetProperty(ref _pollInputRegisters, value); }
    public int InputStartAddress { get => _inputStartAddress; set => SetProperty(ref _inputStartAddress, value); }
    public int InputQuantity { get => _inputQuantity; set => SetProperty(ref _inputQuantity, value); }

    // ---- 数据解释（类型 / 字节序 / 工程量 / 地址模式） ----
    public string DataType
    {
        get => _dataType;
        set
        {
            if (SetProperty(ref _dataType, value))
            {
                OnPropertyChanged(nameof(IsTypedValueMode));
                OnPropertyChanged(nameof(WriteRegisterButtonText));
            }
        }
    }
    public IReadOnlyList<string> DataTypes { get; } = ModbusDataType.All;
    public string ByteOrder { get => _byteOrder; set => SetProperty(ref _byteOrder, value); }
    public IReadOnlyList<string> ByteOrders { get; } = ModbusByteOrder.All;
    public double Scale
    {
        get => _scale;
        set
        {
            if (SetProperty(ref _scale, value))
            {
                OnPropertyChanged(nameof(IsTypedValueMode));
                OnPropertyChanged(nameof(WriteRegisterButtonText));
            }
        }
    }
    public double Offset
    {
        get => _offset;
        set
        {
            if (SetProperty(ref _offset, value))
            {
                OnPropertyChanged(nameof(IsTypedValueMode));
                OnPropertyChanged(nameof(WriteRegisterButtonText));
            }
        }
    }
    public int Decimals { get => _decimals; set => SetProperty(ref _decimals, value); }
    public bool OneBasedAddress
    {
        get => _oneBasedAddress;
        set
        {
            if (SetProperty(ref _oneBasedAddress, value))
                OnPropertyChanged(nameof(AddressModeHint));
        }
    }
    public string AddressModeHint => OneBasedAddress
        ? "1-based = 基准 + PDU + 1（线圈 00001 / 离散 10001 / 输入 30001 / 保持 40001，如保持 PDU 200 → 40201；兼容短写 4001，偏移上限 9999）"
        : "0-based PDU 地址：0~65535（点表地址列始终为此格式）";

    // ---- 手动命令 ----
    public int StartAddress { get => _startAddress; set => SetProperty(ref _startAddress, value); }
    public int Quantity { get => _quantity; set => SetProperty(ref _quantity, value); }
    public int WriteAddress { get => _writeAddress; set => SetProperty(ref _writeAddress, value); }
    public int WriteValue { get => _writeValue; set => SetProperty(ref _writeValue, value); }
    public string WriteEngineeringText { get => _writeEngineeringText; set => SetProperty(ref _writeEngineeringText, value); }
    public bool WriteOn { get => _writeOn; set => SetProperty(ref _writeOn, value); }
    public string BulkWriteText { get => _bulkWriteText; set => SetProperty(ref _bulkWriteText, value); }
    /// <summary>启用非 UInt16 类型或倍率偏移时，单寄存器写入按工程值解释。</summary>
    public bool IsTypedValueMode => DataType != ModbusDataType.UInt16 || Scale != 1 || Offset != 0;
    public string WriteRegisterButtonText => IsTypedValueMode ? "写入工程值 (06/16)" : "06 写单寄存器";

    [RelayCommand] private Task ReadCoils() => Run(() => Mb.ReadCoilsAsync(StartAddress, Quantity));
    [RelayCommand] private Task ReadDiscrete() => Run(() => Mb.ReadDiscreteInputsAsync(StartAddress, Quantity));
    [RelayCommand] private Task ReadHolding() => Run(() => Mb.ReadHoldingRegistersAsync(StartAddress, Quantity));
    [RelayCommand] private Task ReadInputRegs() => Run(() => Mb.ReadInputRegistersAsync(StartAddress, Quantity));
    [RelayCommand] private Task WriteCoil() => Run(() => Mb.WriteSingleCoilAsync(WriteAddress, WriteOn));
    [RelayCommand] private Task ReadDeviceId() => Run(() => Mb.ReadDeviceIdentificationAsync());

    [RelayCommand]
    private Task WriteRegister() => IsTypedValueMode
        ? Run(() => Mb.WriteTypedValueAsync(WriteAddress, WriteEngineeringText))
        : Run(() => Mb.WriteSingleRegisterAsync(WriteAddress, WriteValue));

    [RelayCommand]
    private Task WriteBulkCoils()
    {
        if (!TryParseBools(BulkWriteText, out var values))
        {
            Report("批量线圈值请用逗号分隔 0/1/合/分，例如：1,0,1,1");
            return Task.CompletedTask;
        }
        return Run(() => Mb.WriteMultipleCoilsAsync(WriteAddress, values));
    }

    [RelayCommand]
    private Task WriteBulkRegisters()
    {
        if (!TryParseRegisters(BulkWriteText, out var values))
        {
            Report("批量寄存器值请用逗号分隔 0~65535 的整数，例如：100,200,300");
            return Task.CompletedTask;
        }
        return Run(() => Mb.WriteMultipleRegistersAsync(WriteAddress, values));
    }

    private static char[] Separators { get; } = new[] { ',', '，', ' ', '\t', '\r', '\n' };

    private static bool TryParseBools(string? text, out List<bool> values)
    {
        values = new List<bool>();
        if (string.IsNullOrWhiteSpace(text)) return false;
        foreach (var token in text.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            switch (token.Trim().ToLowerInvariant())
            {
                case "1": case "on": case "true": case "合": values.Add(true); break;
                case "0": case "off": case "false": case "分": values.Add(false); break;
                default: return false;
            }
        }
        return values.Count > 0;
    }

    private static bool TryParseRegisters(string? text, out List<int> values)
    {
        values = new List<int>();
        if (string.IsNullOrWhiteSpace(text)) return false;
        foreach (var token in text.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(token.Trim(), out var v) || v is < ushort.MinValue or > ushort.MaxValue)
                return false;
            values.Add(v);
        }
        return values.Count > 0;
    }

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
        cfg.ConnectTimeoutMs = ConnectTimeoutMs;
        cfg.ReadTimeoutMs = ReadTimeoutMs;
        cfg.WriteTimeoutMs = WriteTimeoutMs;
        cfg.Retries = Retries;
        cfg.WaitToRetryMs = WaitToRetryMs;
        cfg.ReconnectDelayMs = ReconnectDelayMs;
        cfg.AutoReconnect = AutoReconnect;
        cfg.AutoPoll = AutoPoll;
        cfg.PollIntervalMs = PollIntervalMs;
        cfg.PollCoils = PollCoils;
        cfg.ReadStartAddress = PollCoilStartAddress;
        cfg.ReadQuantity = PollCoilQuantity;
        cfg.PollDiscreteInputs = PollDiscreteInputs;
        cfg.DiscreteStartAddress = DiscreteStartAddress;
        cfg.DiscreteQuantity = DiscreteQuantity;
        cfg.PollHoldingRegisters = PollHoldingRegisters;
        cfg.HoldingStartAddress = HoldingStartAddress;
        cfg.HoldingQuantity = HoldingQuantity;
        cfg.PollInputRegisters = PollInputRegisters;
        cfg.InputStartAddress = InputStartAddress;
        cfg.InputQuantity = InputQuantity;
        cfg.DataType = DataType;
        cfg.ByteOrder = ByteOrder;
        cfg.Scale = Scale;
        cfg.Offset = Offset;
        cfg.Decimals = Decimals;
        cfg.OneBasedAddress = OneBasedAddress;
        cfg.Transport = Transport == "TCP" ? TransportMode.Tcp : TransportMode.Serial;
        cfg.SerialPort = SerialPort;
        cfg.BaudRate = BaudRate;
        cfg.Parity = Parity;
        cfg.DataBits = DataBits;
        cfg.StopBits = StopBits;
        cfg.Handshake = Handshake;
        cfg.RtsEnable = RtsEnable;
        cfg.DtrEnable = DtrEnable;
    }
}
