using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.Modbus;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>Modbus 从站标签页（TCP/RTU 共用）：配置、点位模拟、删除点表。</summary>
public sealed class ModbusSlaveViewModel : SlaveViewModelBase
{
    private string _host = "0.0.0.0";
    private string _localAddress = "0.0.0.0";
    private int _port = 502;
    private int _slaveId = 1;
    private bool _simEnabled = true;
    private int _tickMs = 500;
    private int _responseDelayMs = 0;
    private bool _undefinedAddressException;
    private string _newArea = "线圈";
    private string _transport = "TCP";
    private string _serialPort = "COM1";
    private int _baudRate = 9600;
    private string _parity = "None";
    private int _dataBits = 8;
    private int _stopBits = 1;
    private string _dataType = "UInt16";
    private string _byteOrder = "ABCD";
    private double _scale = 1;
    private double _offset = 0;
    private int _decimals = 2;
    private bool _oneBasedAddress;

    public ModbusSlaveViewModel(IProtocolSession session)
        : base(session,
               session.Config.Protocol == ProtocolKind.ModbusRtu ? "Modbus RTU 从站" : "Modbus TCP 从站",
               session.Config.Protocol == ProtocolKind.ModbusRtu
                   ? "NModbus RTU · 从站引擎 · 寄存器/线圈模拟"
                   : "NModbus MBAP · 从站引擎 · 寄存器/线圈模拟")
    {
        var cfg = (ModbusConfig)session.Config;
        _host = cfg.Host;
        _localAddress = cfg.LocalAddress;
        _port = cfg.Port;
        _slaveId = cfg.SlaveId;
        _simEnabled = cfg.SimEnabled;
        _tickMs = cfg.TickMs;
        _responseDelayMs = cfg.ResponseDelayMs;
        _undefinedAddressException = cfg.UndefinedAddressException;
        _transport = cfg.Transport == TransportMode.Tcp ? "TCP" : "串口";
        _serialPort = cfg.SerialPort;
        _baudRate = cfg.BaudRate;
        _parity = cfg.Parity;
        _dataBits = cfg.DataBits;
        _stopBits = cfg.StopBits;
        _dataType = ModbusDataType.IsValid(cfg.DataType) ? cfg.DataType : ModbusDataType.UInt16;
        _byteOrder = ModbusByteOrder.IsValid(cfg.ByteOrder) ? cfg.ByteOrder : ModbusByteOrder.ABCD;
        _scale = cfg.Scale;
        _offset = cfg.Offset;
        _decimals = cfg.Decimals;
        _oneBasedAddress = cfg.OneBasedAddress;
    }

    public string Host { get => _host; set => SetProperty(ref _host, value); }
    public string LocalAddress { get => _localAddress; set => SetProperty(ref _localAddress, value); }
    public int Port { get => _port; set => SetProperty(ref _port, value); }
    public int SlaveId { get => _slaveId; set => SetProperty(ref _slaveId, value); }
    public bool SimEnabled { get => _simEnabled; set => SetProperty(ref _simEnabled, value); }
    public int TickMs { get => _tickMs; set => SetProperty(ref _tickMs, value); }
    public int ResponseDelayMs { get => _responseDelayMs; set => SetProperty(ref _responseDelayMs, value); }
    public bool UndefinedAddressException { get => _undefinedAddressException; set => SetProperty(ref _undefinedAddressException, value); }
    public string NewArea { get => _newArea; set => SetProperty(ref _newArea, value); }
    public IReadOnlyList<string> ModbusAreas { get; } = new[] { "线圈", "离散输入", "保持寄存器", "输入寄存器" };
    public string Transport { get => _transport; set => SetProperty(ref _transport, value); }
    public IReadOnlyList<string> Transports { get; } = new[] { "TCP", "串口" };
    public string SerialPort { get => _serialPort; set => SetProperty(ref _serialPort, value); }
    public int BaudRate { get => _baudRate; set => SetProperty(ref _baudRate, value); }
    public string Parity { get => _parity; set => SetProperty(ref _parity, value); }
    public IReadOnlyList<string> Parities { get; } = new[] { "None", "Even", "Odd" };
    public int DataBits { get => _dataBits; set => SetProperty(ref _dataBits, value); }
    public int StopBits { get => _stopBits; set => SetProperty(ref _stopBits, value); }

    // ---- 数据解释（与主站共用同一套编解码规则） ----
    public string DataType { get => _dataType; set => SetProperty(ref _dataType, value); }
    public IReadOnlyList<string> DataTypes { get; } = ModbusDataType.All;
    public string ByteOrder { get => _byteOrder; set => SetProperty(ref _byteOrder, value); }
    public IReadOnlyList<string> ByteOrders { get; } = ModbusByteOrder.All;
    public double Scale { get => _scale; set => SetProperty(ref _scale, value); }
    public double Offset { get => _offset; set => SetProperty(ref _offset, value); }
    public int Decimals { get => _decimals; set => SetProperty(ref _decimals, value); }
    public bool OneBasedAddress { get => _oneBasedAddress; set => SetProperty(ref _oneBasedAddress, value); }

    protected override PointKind ResolveNewKind() => NewArea switch
    {
        "离散输入" => PointKind.Double,
        "保持寄存器" => PointKind.Scaled,
        "输入寄存器" => PointKind.IntegratedTotal,
        _ => PointKind.Boolean
    };

    private MbArea NewAreaOf() => NewArea switch
    {
        "离散输入" => MbArea.DiscreteInput,
        "保持寄存器" => MbArea.HoldingRegister,
        "输入寄存器" => MbArea.InputRegister,
        _ => MbArea.Coil
    };

    protected override int ResolveNewIoA()
    {
        if (!OneBasedAddress) return base.ResolveNewIoA();
        if (!ModbusCodec.TryResolveAddress(NewIoA, NewAreaOf(), true, out int pdu, out var err))
            throw new FormatException(err);
        return pdu;
    }

    protected override void SyncNewIoAAfterAdd(int addedIoA)
    {
        base.SyncNewIoAAfterAdd(addedIoA);
        // 多寄存器类型按元素跨度递增，避免相邻点位寄存器重叠
        if (NewAreaOf() is MbArea.HoldingRegister or MbArea.InputRegister)
        {
            int step = ModbusCodec.WordsPerElement(DataType);
            NewIoA = addedIoA + step;
            while (Points.Any(p => p.IoA == NewIoA)) NewIoA += step;
        }
    }

    protected override void ApplyConfig()
    {
        base.ApplyConfig();
        var cfg = (ModbusConfig)Session.Config;
        cfg.Host = Host;
        cfg.LocalAddress = LocalAddress;
        cfg.Port = Port;
        cfg.SlaveId = SlaveId;
        cfg.SimEnabled = SimEnabled;
        cfg.TickMs = TickMs;
        cfg.ResponseDelayMs = ResponseDelayMs;
        cfg.UndefinedAddressException = UndefinedAddressException;
        cfg.Transport = Transport == "TCP" ? TransportMode.Tcp : TransportMode.Serial;
        cfg.SerialPort = SerialPort;
        cfg.BaudRate = BaudRate;
        cfg.Parity = Parity;
        cfg.DataBits = DataBits;
        cfg.StopBits = StopBits;
        cfg.DataType = DataType;
        cfg.ByteOrder = ByteOrder;
        cfg.Scale = Scale;
        cfg.Offset = Offset;
        cfg.Decimals = Decimals;
        cfg.OneBasedAddress = OneBasedAddress;
    }
}
