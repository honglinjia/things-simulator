using CommunityToolkit.Mvvm.Input;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.Modbus;

namespace ThingsSimulator.UI.ViewModels;

/// <summary>Modbus 从站标签页（TCP/RTU 共用）：配置、异常注入、多站号点表、FC43 标识与点位模拟。</summary>
public sealed partial class ModbusSlaveViewModel : SlaveViewModelBase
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

    private bool _showAdvanced;
    private string _exceptionInjectMode = "关闭";
    private int _exceptionInjectPercent = 100;
    private int _dropResponsePercent;
    private bool _corruptRtuCrc;
    private bool _ignoreUnitId;
    private bool _multiUnitEnabled;
    private string _multiUnitList = "1,2,3";
    private IReadOnlyList<int> _unitIds = Array.Empty<int>();
    private int _selectedUnit = 1;
    private string _deviceVendorName = "ThingsSimulator";
    private string _deviceProductCode = "TS-MB";
    private string _deviceRevision = "1.0";
    private string _handshake = "None";
    private bool _rtsEnable;
    private bool _dtrEnable;
    private IReadOnlyList<string> _serialPorts = Array.Empty<string>();

    private static readonly string[] InjectModeList =
    {
        "关闭", "随机异常码", "01 非法功能码", "02 非法数据地址", "03 非法数据值", "04 从站设备故障", "06 从站设备忙"
    };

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

        _exceptionInjectMode = InjectModeText(cfg.ExceptionInjectCode);
        _exceptionInjectPercent = cfg.ExceptionInjectPercent;
        _dropResponsePercent = cfg.DropResponsePercent;
        _corruptRtuCrc = cfg.CorruptRtuCrc;
        _ignoreUnitId = cfg.IgnoreUnitId;
        _multiUnitEnabled = cfg.MultiUnitEnabled;
        _multiUnitList = string.IsNullOrWhiteSpace(cfg.MultiUnitList) ? "1,2,3" : cfg.MultiUnitList;
        _deviceVendorName = cfg.DeviceVendorName;
        _deviceProductCode = cfg.DeviceProductCode;
        _deviceRevision = cfg.DeviceRevision;
        _handshake = NormalizeHandshake(cfg.Handshake);
        _rtsEnable = cfg.RtsEnable;
        _dtrEnable = cfg.DtrEnable;

        RefreshSerialPortsList();
        var units = ModbusUnits.Parse(cfg);
        _unitIds = units;
        _selectedUnit = units.Count > 0 ? units[0] : 1;
        if (session is ModbusSlaveSessionBase sb) sb.SetActiveUnit(_selectedUnit);
    }

    private ModbusConfig Cfg => (ModbusConfig)Session.Config;
    private ModbusSlaveSessionBase? SlaveSession => Session as ModbusSlaveSessionBase;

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
    public IReadOnlyList<string> SerialPorts { get => _serialPorts; private set => SetProperty(ref _serialPorts, value); }
    public string Handshake { get => _handshake; set => SetProperty(ref _handshake, value); }
    public IReadOnlyList<string> Handshakes { get; } = new[] { "None", "XOnXOff", "RequestToSend" };
    public bool RtsEnable { get => _rtsEnable; set => SetProperty(ref _rtsEnable, value); }
    public bool DtrEnable { get => _dtrEnable; set => SetProperty(ref _dtrEnable, value); }

    // ---- 数据解释（与主站共用同一套编解码规则） ----
    public string DataType { get => _dataType; set => SetProperty(ref _dataType, value); }
    public IReadOnlyList<string> DataTypes { get; } = ModbusDataType.All;
    public string ByteOrder { get => _byteOrder; set => SetProperty(ref _byteOrder, value); }
    public IReadOnlyList<string> ByteOrders { get; } = ModbusByteOrder.All;
    public double Scale { get => _scale; set => SetProperty(ref _scale, value); }
    public double Offset { get => _offset; set => SetProperty(ref _offset, value); }
    public int Decimals { get => _decimals; set => SetProperty(ref _decimals, value); }
    public bool OneBasedAddress { get => _oneBasedAddress; set => SetProperty(ref _oneBasedAddress, value); }

    // ---- 从站异常注入 ----
    /// <summary>是否展开「高级仿真设置」（串口流控 / 注入 / 多站号），默认折叠避免挤压点位表。</summary>
    public bool ShowAdvanced { get => _showAdvanced; set => SetProperty(ref _showAdvanced, value); }
    public string ExceptionInjectMode { get => _exceptionInjectMode; set => SetProperty(ref _exceptionInjectMode, value); }
    public IReadOnlyList<string> ExceptionInjectModes => InjectModeList;
    public int ExceptionInjectPercent { get => _exceptionInjectPercent; set => SetProperty(ref _exceptionInjectPercent, value); }
    public int DropResponsePercent { get => _dropResponsePercent; set => SetProperty(ref _dropResponsePercent, value); }
    public bool CorruptRtuCrc { get => _corruptRtuCrc; set => SetProperty(ref _corruptRtuCrc, value); }
    public bool IgnoreUnitId { get => _ignoreUnitId; set => SetProperty(ref _ignoreUnitId, value); }

    // ---- 多站号模拟（每个站号独立点表） ----
    public bool MultiUnitEnabled
    {
        get => _multiUnitEnabled;
        set { if (SetProperty(ref _multiUnitEnabled, value)) RefreshUnitList(); }
    }
    public string MultiUnitList
    {
        get => _multiUnitList;
        set { if (SetProperty(ref _multiUnitList, value)) RefreshUnitList(); }
    }
    public IReadOnlyList<int> UnitIds { get => _unitIds; private set => SetProperty(ref _unitIds, value); }
    public int SelectedUnit
    {
        get => _selectedUnit;
        set
        {
            if (value == _selectedUnit || !_unitIds.Contains(value)) return;
            if (!SetProperty(ref _selectedUnit, value)) return;
            SlaveSession?.SetActiveUnit(value);
        }
    }

    // ---- FC43 设备标识 ----
    public string DeviceVendorName { get => _deviceVendorName; set => SetProperty(ref _deviceVendorName, value); }
    public string DeviceProductCode { get => _deviceProductCode; set => SetProperty(ref _deviceProductCode, value); }
    public string DeviceRevision { get => _deviceRevision; set => SetProperty(ref _deviceRevision, value); }

    private void RefreshUnitList()
    {
        var cfg = Cfg;
        cfg.MultiUnitEnabled = MultiUnitEnabled;
        cfg.MultiUnitList = MultiUnitList;
        var units = ModbusUnits.Parse(cfg);
        if (!units.SequenceEqual(_unitIds))
        {
            _unitIds = units;
            OnPropertyChanged(nameof(UnitIds));
        }
        int target = _unitIds.Contains(_selectedUnit) ? _selectedUnit : _unitIds[0];
        if (target != _selectedUnit)
        {
            _selectedUnit = target;
            OnPropertyChanged(nameof(SelectedUnit));
        }
        SlaveSession?.SetActiveUnit(_selectedUnit);
    }

    private void RefreshSerialPortsList()
    {
        var list = RtuLink.GetPortNames().ToList();
        if (!string.IsNullOrWhiteSpace(SerialPort) && !list.Contains(SerialPort)) list.Insert(0, SerialPort);
        if (list.Count == 0) list.Add("COM1");
        SerialPorts = list;
    }

    [RelayCommand]
    private void RefreshSerialPorts() => RefreshSerialPortsList();

    private static string NormalizeHandshake(string? value) => value?.Trim().ToUpperInvariant() switch
    {
        "XONXOFF" or "XON/XOFF" => "XOnXOff",
        "REQUESTTOSEND" or "RTSCTS" => "RequestToSend",
        _ => "None"
    };

    private static string InjectModeText(int code) => code switch
    {
        -1 => "随机异常码",
        1 => "01 非法功能码",
        2 => "02 非法数据地址",
        3 => "03 非法数据值",
        4 => "04 从站设备故障",
        6 => "06 从站设备忙",
        _ => "关闭"
    };

    private static int InjectModeCode(string? mode) => mode switch
    {
        "随机异常码" => -1,
        "01 非法功能码" => 1,
        "02 非法数据地址" => 2,
        "03 非法数据值" => 3,
        "04 从站设备故障" => 4,
        "06 从站设备忙" => 6,
        _ => 0
    };

    // ---- CSV 点表导入导出（作用于当前聚焦站号） ----
    public string ExportPointsCsv() => ModbusPointCsv.Export(Points);

    public void ImportPointsCsv(string? text)
    {
        if (!ModbusPointCsv.TryParse(text, OneBasedAddress, out var rows, out var error))
        {
            Report("CSV 导入失败：" + error);
            return;
        }
        if (SlaveSession is { } sb)
        {
            sb.ImportPoints(rows);
        }
        else
        {
            Slave.ClearPoints();
            foreach (var p in rows) Slave.AddPoint(p.IoA, p.Name, p.Value, p.Kind);
        }
        Report($"已从 CSV 导入 {rows.Count} 个点位（站号 {SelectedUnit}）");
    }

    public void ReportCsvMessage(string message) => Report(message);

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
        var cfg = Cfg;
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
        cfg.Handshake = Handshake;
        cfg.RtsEnable = RtsEnable;
        cfg.DtrEnable = DtrEnable;
        cfg.DataType = DataType;
        cfg.ByteOrder = ByteOrder;
        cfg.Scale = Scale;
        cfg.Offset = Offset;
        cfg.Decimals = Decimals;
        cfg.OneBasedAddress = OneBasedAddress;
        cfg.ExceptionInjectCode = InjectModeCode(ExceptionInjectMode);
        cfg.ExceptionInjectPercent = ExceptionInjectPercent;
        cfg.DropResponsePercent = DropResponsePercent;
        cfg.CorruptRtuCrc = CorruptRtuCrc;
        cfg.IgnoreUnitId = IgnoreUnitId;
        cfg.MultiUnitEnabled = MultiUnitEnabled;
        cfg.MultiUnitList = MultiUnitList;
        cfg.DeviceVendorName = DeviceVendorName;
        cfg.DeviceProductCode = DeviceProductCode;
        cfg.DeviceRevision = DeviceRevision;
    }
}
