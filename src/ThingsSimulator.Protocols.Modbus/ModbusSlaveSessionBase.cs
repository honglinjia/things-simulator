using System.Text;
using NModbus;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.Modbus;

/// <summary>
/// Modbus 从站公共逻辑：站号过滤、多站号独立点表、异常/丢包注入、FC43 设备标识，
/// 其余功能码把请求 PDU 交给 NModbus 从站引擎（功能码分发、参数校验、异常码生成），
/// 数据区由 <see cref="SimulatorDataStore"/> 映射到对应站号的点位表。子类只负责链路（TCP 服务端 / RTU 串口）。
/// </summary>
public abstract class ModbusSlaveSessionBase : ModbusSessionBase, ISlaveSession
{
    private readonly Dictionary<int, IModbusSlave> _engines = new();
    private static readonly byte[] InjectableCodes = { 0x01, 0x02, 0x03, 0x04, 0x06 };

    protected ModbusSlaveSessionBase(SessionConfig config) : base(config)
    {
        CommandApplied += (_, command) => CommandReceived?.Invoke(this, command);
    }

    public event EventHandler<CommandReceived>? CommandReceived;

    /// <summary>当前生效的站号列表（单站号模式只有主站号；多站号模式为独立点表站点集合）。</summary>
    public IReadOnlyList<int> Units => ModbusUnits.Parse(Cfg);

    /// <summary>切换界面/命令聚焦的站号：点表与事件随 ActiveUnit 切换。</summary>
    public bool SetActiveUnit(int unit)
    {
        if (!Units.Contains(unit)) return false;
        EnsureDefaultPoints(unit);
        SwitchActiveUnit(unit);
        return true;
    }

    /// <summary>启动前确保多站号模式下每个站号都有初始点位表。</summary>
    protected void EnsureConfiguredUnits()
    {
        var units = Units;
        foreach (var unit in units) EnsureDefaultPoints(unit);
        if (!units.Contains(ActiveUnit)) SwitchActiveUnit(units[0]);
    }

    private IModbusSlave GetEngine(int unit)
    {
        if (_engines.TryGetValue(unit, out var engine)) return engine;
        engine = NModbusHost.Factory.CreateSlave((byte)Math.Clamp(unit, 1, 247), new SimulatorDataStore(this, unit));
        _engines[unit] = engine;
        return engine;
    }

    /// <summary>
    /// 处理一帧请求，返回应答 PDU。
    /// 返回 null 表示不应答：广播帧、非本站站号、帧本身不合法或命中丢包注入。
    /// 支持多站号独立点表、忽略站号、异常码/丢包注入与 FC43 设备标识。
    /// </summary>
    protected byte[]? ProcessRequest(byte unitId, byte[] pdu)
    {
        if (pdu.Length < 2) return null;
        byte function = pdu[0];
        var units = Units;
        bool ignoreUnit = Cfg.IgnoreUnitId || Cfg.SlaveId == 0;

        // 站号 0：广播写，对全部仿真站点执行但不回包
        if (unitId == 0)
        {
            foreach (var unit in units) ProcessForUnit(unit, pdu, wantReply: false);
            return null;
        }

        int target;
        if (!ignoreUnit)
        {
            if (!units.Contains(unitId))
            {
                Notify($"非本站请求 站号={unitId}，本站={string.Join("/", units)}");
                return null;
            }
            target = unitId;
        }
        else
        {
            // 忽略站号：已知站号用各自点表，未知站号按主站号点表应答
            target = units.Contains(unitId) ? unitId : PrimaryUnit;
        }

        byte[]? responsePdu;
        if (TryInjectException(function, out var injected))
            responsePdu = injected;
        else if (function == ModbusDeviceId.Function)
            responsePdu = HandleDeviceIdentification(pdu);
        else
            responsePdu = ProcessForUnit(target, pdu, wantReply: true);

        if (responsePdu is null) return null;
        if (ShouldDropResponse())
        {
            Notify($"丢包注入：站号={unitId} FC=0x{function:X2} 应答已丢弃");
            return null;
        }
        return responsePdu;
    }

    private byte[]? ProcessForUnit(int unit, byte[] pdu, bool wantReply)
    {
        byte function = pdu[0];
        try
        {
            var service = NModbusHost.Factory.GetFunctionService(function);
            if (service is null)
            {
                Notify($"不支持的功能码 0x{function:X2}");
                return wantReply ? ModbusFraming.ExceptionPdu(function, 0x01) : null;
            }

            var frame = new byte[pdu.Length + 1];
            frame[0] = (byte)Math.Clamp(unit, 1, 247);
            pdu.CopyTo(frame, 1);

            var request = service.CreateRequest(frame);
            var response = GetEngine(unit).ApplyRequest(request);

            return wantReply ? response?.ProtocolDataUnit : null;
        }
        catch (ArgumentOutOfRangeException ex)
        {
            Notify($"请求参数越界：{ex.Message}");
            return wantReply ? ModbusFraming.ExceptionPdu(function, 0x03) : null;
        }
        catch (SlaveException ex)
        {
            return wantReply ? ModbusFraming.ExceptionPdu(function, ex.SlaveExceptionCode) : null;
        }
        catch (Exception ex)
        {
            Notify($"处理请求失败：{ex.Message}");
            return wantReply ? ModbusFraming.ExceptionPdu(function, 0x04) : null;
        }
    }

    // ---------------------------------------------------------------- 异常 / 丢包注入

    private bool TryInjectException(byte function, out byte[] pdu)
    {
        pdu = Array.Empty<byte>();
        int code = Cfg.ExceptionInjectCode;
        if (code == 0) return false;
        int percent = Math.Clamp(Cfg.ExceptionInjectPercent, 0, 100);
        if (percent <= 0) return false;
        if (percent < 100 && Random.Shared.Next(100) >= percent) return false;

        byte actual;
        if (code == -1) actual = InjectableCodes[Random.Shared.Next(InjectableCodes.Length)];
        else if (code is 1 or 2 or 3 or 4 or 6) actual = (byte)code;
        else return false;

        Notify($"异常注入：FC=0x{function:X2} 返回 {ModbusFraming.ExceptionText(actual)}");
        pdu = ModbusFraming.ExceptionPdu(function, actual);
        return true;
    }

    private bool ShouldDropResponse()
    {
        int percent = Math.Clamp(Cfg.DropResponsePercent, 0, 100);
        return percent > 0 && Random.Shared.Next(100) < percent;
    }

    // ---------------------------------------------------------------- FC43 设备标识（从站应答）

    private byte[] HandleDeviceIdentification(byte[] pdu)
    {
        if (pdu.Length < 4 || pdu[1] != ModbusDeviceId.MeiType)
            return ModbusFraming.ExceptionPdu(ModbusDeviceId.Function, 0x03);

        byte category = pdu[2];
        byte objectId = pdu[3];
        if (category is < 1 or > 4)
            return ModbusFraming.ExceptionPdu(ModbusDeviceId.Function, 0x03);

        var all = DeviceObjects();
        List<(byte Id, string Value)> selected;
        if (category == 4)
        {
            selected = all.Where(o => o.Id == objectId).ToList();
            if (selected.Count == 0)
                return ModbusFraming.ExceptionPdu(ModbusDeviceId.Function, 0x02);
        }
        else
        {
            byte maxId = category == 1 ? (byte)0x02 : (byte)0x06;
            selected = all.Where(o => o.Id >= objectId && o.Id <= maxId).OrderBy(o => o.Id).ToList();
            if (selected.Count == 0)
                return ModbusFraming.ExceptionPdu(ModbusDeviceId.Function, 0x02);
        }

        byte conformity = category switch { 1 => 0x01, 2 => 0x02, 3 => 0x03, _ => 0x81 };
        var list = new List<byte>
        {
            ModbusDeviceId.Function, ModbusDeviceId.MeiType, category, conformity,
            0x00, 0x00, (byte)selected.Count
        };
        foreach (var (id, value) in selected)
        {
            var bytes = Encoding.ASCII.GetBytes(value ?? string.Empty);
            if (bytes.Length > 64) bytes = bytes[..64];
            list.Add(id);
            list.Add((byte)bytes.Length);
            list.AddRange(bytes);
        }

        if (list.Count > 253)
            return ModbusFraming.ExceptionPdu(ModbusDeviceId.Function, 0x04);
        return list.ToArray();
    }

    private List<(byte Id, string Value)> DeviceObjects() => new()
    {
        (0x00, NonEmpty(Cfg.DeviceVendorName, "ThingsSimulator")),
        (0x01, NonEmpty(Cfg.DeviceProductCode, "TS-MB")),
        (0x02, NonEmpty(Cfg.DeviceRevision, "1.0")),
        (0x03, "https://gitee.com/honglin/things-simulator"),
        (0x04, "ThingsSimulator Modbus Simulator"),
        (0x05, "Modbus"),
        (0x06, "ThingsSimulator")
    };

    private static string NonEmpty(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    protected async Task SimLoopAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Max(50, Cfg.TickMs)));
        while (!token.IsCancellationRequested)
        {
            try { await timer.WaitForNextTickAsync(token); } catch (OperationCanceledException) { break; }
            SimulateTick();
        }
    }

    // ---------------------------------------------------------------- ISlaveSession（作用于 ActiveUnit）

    public void SetPointValue(int ioa, string value)
    {
        SetLocalValue(ioa, value);
        Notify($"设置点位 {ioa}={value}");
    }

    public void TogglePoint(int ioa)
    {
        var point = FindPoint(ioa);
        if (point is not null) SetPointValue(ioa, IsOnValue(point.Value) ? "分" : "合");
    }

    public void AddPoint(int ioa, string name, string value, PointKind kind) => AddLocalPoint(ioa, name, value, kind);

    public void RemovePoint(int ioa)
    {
        if (!RemoveLocalPoint(ioa)) Notify($"点位 {ioa} 不存在");
    }

    public void ClearPoints() => ClearLocalPoints();

    /// <summary>整体替换当前聚焦站点的点表（CSV 导入）。</summary>
    public void ImportPoints(IEnumerable<PointItem> points) => ReplaceLocalPoints(points);
}
