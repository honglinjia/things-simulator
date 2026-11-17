using NModbus;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.Modbus;

/// <summary>
/// Modbus 主站公共逻辑：读写功能码、应答落点、自动轮询。
/// 请求组帧、应答解析、重试与超时全部由 NModbus 的 IModbusMaster 完成，
/// 子类只负责把链路（TCP 客户端 / RTU 串口）准备好并产出 IModbusMaster。
/// </summary>
public abstract class ModbusMasterSessionBase : ModbusSessionBase, IModbusMasterSession
{
    private CancellationTokenSource? _pollCts;
    private Task? _pollTask;
    protected bool Running;

    protected ModbusMasterSessionBase(SessionConfig config) : base(config) { }

    /// <summary>NModbus 主站设备；链路未就绪时为 null。</summary>
    protected IModbusMaster? Master { get; set; }

    protected byte UnitId => (byte)Math.Clamp(Cfg.SlaveId, 1, 247);

    public override async Task StartAsync()
    {
        StopCore();
        Running = true;
        await OpenTransportAsync();
        if (Master is null)
        {
            Running = false;
            return;
        }

        ApplyTransportOptions();
        _pollCts = new CancellationTokenSource();
        var token = _pollCts.Token;
        if (Cfg.AutoPoll)
            _pollTask = PollLoop(token);
    }

    protected abstract Task OpenTransportAsync();
    protected abstract void CloseTransport();

    private void ApplyTransportOptions()
    {
        var transport = Master!.Transport;
        transport.Retries = 1;                       // 轮询失败快速返回，避免卡住 UI
        transport.ReadTimeout = 3000;
        transport.WriteTimeout = 3000;
        transport.WaitToRetryMilliseconds = 150;
    }

    private async Task PollLoop(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Max(100, Cfg.PollIntervalMs)));
        while (!token.IsCancellationRequested && Running)
        {
            try { await timer.WaitForNextTickAsync(token); } catch (OperationCanceledException) { break; }
            if (!token.IsCancellationRequested && Running)
                await PollOnceAsync();
        }
    }

    private async Task PollOnceAsync()
    {
        if (!Running || Master is null) return;
        await ReadCoilsAsync(Cfg.ReadStartAddress, Math.Min(Cfg.ReadQuantity, 8));
        await ReadHoldingRegistersAsync(200, 4);
        await ReadDiscreteInputsAsync(100, 4);
        await ReadInputRegistersAsync(300, 2);
    }

    // ---------------------------------------------------------------- 功能码实现

    public async Task ReadCoilsAsync(int start, int quantity)
    {
        if (!ValidateRange(start, quantity, 2000)) return;
        const string label = "01 读线圈";
        try
        {
            var bits = await Require().ReadCoilsAsync(UnitId, (ushort)start, (ushort)quantity);
            ApplyBits(MbArea.Coil, start, bits);
            Notify($"{label} 成功：{bits.Length} 位");
        }
        catch (Exception ex) { Notify($"{label} 失败：{Describe(ex)}"); }
    }

    public async Task ReadDiscreteInputsAsync(int start, int quantity)
    {
        if (!ValidateRange(start, quantity, 2000)) return;
        const string label = "02 读离散输入";
        try
        {
            var bits = await Require().ReadInputsAsync(UnitId, (ushort)start, (ushort)quantity);
            ApplyBits(MbArea.DiscreteInput, start, bits);
            Notify($"{label} 成功：{bits.Length} 位");
        }
        catch (Exception ex) { Notify($"{label} 失败：{Describe(ex)}"); }
    }

    public async Task ReadHoldingRegistersAsync(int start, int quantity)
    {
        if (!ValidateRange(start, quantity, 125)) return;
        const string label = "03 读保持寄存器";
        try
        {
            var regs = await Require().ReadHoldingRegistersAsync(UnitId, (ushort)start, (ushort)quantity);
            ApplyRegisters(MbArea.HoldingRegister, start, regs);
            Notify($"{label} 成功：{regs.Length} 寄存器");
        }
        catch (Exception ex) { Notify($"{label} 失败：{Describe(ex)}"); }
    }

    public async Task ReadInputRegistersAsync(int start, int quantity)
    {
        if (!ValidateRange(start, quantity, 125)) return;
        const string label = "04 读输入寄存器";
        try
        {
            var regs = await Require().ReadInputRegistersAsync(UnitId, (ushort)start, (ushort)quantity);
            ApplyRegisters(MbArea.InputRegister, start, regs);
            Notify($"{label} 成功：{regs.Length} 寄存器");
        }
        catch (Exception ex) { Notify($"{label} 失败：{Describe(ex)}"); }
    }

    public async Task WriteSingleCoilAsync(int address, bool on)
    {
        const string label = "05 写单线圈";
        try
        {
            await Require().WriteSingleCoilAsync(UnitId, (ushort)address, on);
            var point = FindPoint(address) ?? NewPoint(address, PointKind.Boolean, "线圈");
            point.Value = on ? "合" : "分";
            point.Time = DateTime.Now;
            point.Good = true;
            point.Source = "Modbus 主站";
            ApplyPoint(point);
            Notify($"{label} 成功：地址={address} = {(on ? "合" : "分")}");
        }
        catch (Exception ex) { Notify($"{label} 失败：{Describe(ex)}"); }
    }

    public async Task WriteSingleRegisterAsync(int address, int value)
    {
        const string label = "06 写单寄存器";
        try
        {
            await Require().WriteSingleRegisterAsync(UnitId, (ushort)address, (ushort)value);
            var point = FindPoint(address) ?? NewPoint(address, PointKind.Scaled, "保持寄存器");
            point.Value = value.ToString();
            point.Time = DateTime.Now;
            point.Good = true;
            point.Source = "Modbus 主站";
            ApplyPoint(point);
            Notify($"{label} 成功：地址={address} = {value}");
        }
        catch (Exception ex) { Notify($"{label} 失败：{Describe(ex)}"); }
    }

    // ---------------------------------------------------------------- 应答落点

    private void ApplyBits(MbArea area, int start, bool[] bits)
    {
        for (int i = 0; i < bits.Length; i++)
        {
            int addr = start + i;
            var point = FindPoint(addr);
            if (point is null || AreaOf(point.Kind) != area)
                point = NewPoint(addr, area == MbArea.Coil ? PointKind.Boolean : PointKind.Double,
                    area == MbArea.Coil ? "线圈" : "离散输入");

            point.Value = bits[i] ? "合" : "分";
            point.Good = true;
            point.Time = DateTime.Now;
            point.Source = "Modbus 主站";
            ApplyPoint(point);
        }
    }

    private void ApplyRegisters(MbArea area, int start, ushort[] registers)
    {
        for (int i = 0; i < registers.Length; i++)
        {
            int addr = start + i;
            var point = FindPoint(addr);
            if (point is null || AreaOf(point.Kind) != area)
                point = NewPoint(addr, area == MbArea.HoldingRegister ? PointKind.Scaled : PointKind.IntegratedTotal,
                    area == MbArea.HoldingRegister ? "保持寄存器" : "输入寄存器");

            point.Value = registers[i].ToString();
            point.Good = true;
            point.Time = DateTime.Now;
            point.Source = "Modbus 主站";
            ApplyPoint(point);
        }
    }

    private static PointItem NewPoint(int address, PointKind kind, string label) => new()
    {
        IoA = address,
        Name = $"{label} {address}",
        Kind = kind,
        Value = "0",
        Good = true,
        Source = "Modbus 主站",
        AutoChange = false
    };

    // ---------------------------------------------------------------- 工具

    private IModbusMaster Require() =>
        Master ?? throw new InvalidOperationException("链路未连接，请先启动");

    private bool ValidateRange(int start, int quantity, int maxQuantity)
    {
        if (quantity is < 1 || quantity > maxQuantity)
        {
            Notify($"数量超出范围：1~{maxQuantity}，当前 {quantity}");
            return false;
        }
        if (start < 0 || start + quantity > 65536)
        {
            Notify($"起始地址超出范围：{start}+{quantity}");
            return false;
        }
        return true;
    }

    private static string Describe(Exception ex) => ex switch
    {
        SlaveException slave => $"从站异常响应 {ModbusFraming.ExceptionText(slave.SlaveExceptionCode)}",
        TimeoutException => "应答超时",
        IOException io => $"链路异常：{io.Message}",
        _ => ex.Message
    };

    protected void StopCore()
    {
        Running = false;
        try { _pollCts?.Cancel(); } catch { /* ignore */ }
        try { Master?.Dispose(); } catch { /* ignore */ }
        Master = null;
        CloseTransport();
        _pollTask = null;
        SetState(LinkState.Offline);
    }

    public override Task StopAsync()
    {
        StopCore();
        return Task.CompletedTask;
    }
}
