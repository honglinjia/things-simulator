using NModbus;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.Modbus;

/// <summary>
/// Modbus 从站公共逻辑：把请求 PDU 交给 NModbus 从站引擎（功能码分发、参数校验、异常码生成），
/// 数据区由 <see cref="SimulatorDataStore"/> 映射到点位表。子类只负责链路（TCP 服务端 / RTU 串口）。
/// </summary>
public abstract class ModbusSlaveSessionBase : ModbusSessionBase, ISlaveSession
{
    private IModbusSlave? _engine;

    protected ModbusSlaveSessionBase(SessionConfig config) : base(config)
    {
        CommandApplied += (_, command) => CommandReceived?.Invoke(this, command);
    }

    public event EventHandler<CommandReceived>? CommandReceived;

    protected byte UnitId => (byte)Math.Clamp(Cfg.SlaveId, 0, 247);

    private IModbusSlave Engine =>
        _engine ??= NModbusHost.Factory.CreateSlave(UnitId == 0 ? (byte)1 : UnitId, new SimulatorDataStore(this));

    /// <summary>
    /// 用 NModbus 从站引擎处理一帧请求，返回应答 PDU。
    /// 返回 null 表示不应答：广播帧、非本站站号、或帧本身不合法。
    /// </summary>
    protected byte[]? ProcessRequest(byte unitId, byte[] pdu)
    {
        if (pdu.Length < 2) return null;

        if (Cfg.SlaveId != 0 && unitId != Cfg.SlaveId)
        {
            Notify($"非本站请求 站号={unitId}，本站={Cfg.SlaveId}");
            return null;
        }

        byte function = pdu[0];
        try
        {
            var service = NModbusHost.Factory.GetFunctionService(function);
            if (service is null)
            {
                Notify($"不支持的功能码 0x{function:X2}");
                return ModbusFraming.ExceptionPdu(function, 0x01);
            }

            var frame = new byte[pdu.Length + 1];
            frame[0] = unitId;
            pdu.CopyTo(frame, 1);

            var request = service.CreateRequest(frame);
            var response = Engine.ApplyRequest(request);

            // 广播（站号 0）：执行动作但不回包
            return unitId == 0 ? null : response?.ProtocolDataUnit;
        }
        catch (ArgumentOutOfRangeException ex)
        {
            Notify($"请求参数越界：{ex.Message}");
            return ModbusFraming.ExceptionPdu(function, 0x03);
        }
        catch (SlaveException ex)
        {
            return ModbusFraming.ExceptionPdu(function, ex.SlaveExceptionCode);
        }
        catch (Exception ex)
        {
            Notify($"处理请求失败：{ex.Message}");
            return ModbusFraming.ExceptionPdu(function, 0x04);
        }
    }

    protected async Task SimLoopAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Max(50, Cfg.TickMs)));
        while (!token.IsCancellationRequested)
        {
            try { await timer.WaitForNextTickAsync(token); } catch (OperationCanceledException) { break; }
            SimulateTick();
        }
    }

    // ---------------------------------------------------------------- ISlaveSession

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
}
