using System.Net.Sockets;
using NModbus;
using NModbus.Data;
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

    /// <summary>把界面地址按当前 0/1-based 模式与功能区换算为 0-based PDU 地址。</summary>
    protected bool TryResolve(int input, MbArea area, out int pdu)
    {
        if (ModbusCodec.TryResolveAddress(input, area, Cfg.OneBasedAddress, out pdu, out var err))
            return true;
        Notify($"地址换算失败：{err}（当前为 {(Cfg.OneBasedAddress ? "1-based 参考地址" : "0-based PDU 地址")} 模式）");
        return false;
    }

    public override async Task StartAsync()
    {
        StopCore();
        Running = true;
        await OpenTransportAsync();
        if (Master is null)
        {
            // 初次连接失败：交给子类按 AutoReconnect 决定是否后台重连（TCP/RTU 统一入口）
            if (Cfg.AutoReconnect) OnTransportError(new IOException("链路未就绪"));
            else Running = false;
            return;
        }

        ApplyMasterOptions();
        _pollCts = new CancellationTokenSource();
        if (Cfg.AutoPoll)
            _pollTask = PollLoop(_pollCts.Token);
    }

    protected abstract Task OpenTransportAsync();
    protected abstract void CloseTransport();

    /// <summary>把 ModbusConfig 中的超时/重试参数应用到 NModbus 传输层（连接与重连成功后均调用）。</summary>
    protected void ApplyMasterOptions()
    {
        if (Master is null) return;
        var transport = Master.Transport;
        transport.Retries = Math.Clamp(Cfg.Retries, 0, 10);
        transport.ReadTimeout = Math.Clamp(Cfg.ReadTimeoutMs, 100, 60000);
        transport.WriteTimeout = Math.Clamp(Cfg.WriteTimeoutMs, 100, 60000);
        transport.WaitToRetryMilliseconds = Math.Clamp(Cfg.WaitToRetryMs, 0, 10000);
        // NModbus 默认对异常码 06（从站设备忙）无限重试；改为受重试次数约束，避免主站卡死
        transport.SlaveBusyUsesRetryCount = true;
    }

    /// <summary>链路层异常（非从站异常/超时）时由子类决定是否触发自动重连。</summary>
    protected virtual void OnTransportError(Exception ex) { }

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
        if (Cfg.PollCoils) await ReadCoilsAsync(Cfg.ReadStartAddress, Cfg.ReadQuantity);
        if (Cfg.PollHoldingRegisters) await ReadHoldingRegistersAsync(Cfg.HoldingStartAddress, Cfg.HoldingQuantity);
        if (Cfg.PollDiscreteInputs) await ReadDiscreteInputsAsync(Cfg.DiscreteStartAddress, Cfg.DiscreteQuantity);
        if (Cfg.PollInputRegisters) await ReadInputRegistersAsync(Cfg.InputStartAddress, Cfg.InputQuantity);
    }

    // ---------------------------------------------------------------- 功能码实现

    public async Task ReadCoilsAsync(int start, int quantity)
    {
        if (!TryResolve(start, MbArea.Coil, out int pdu) || !ValidateRange(pdu, quantity, 2000)) return;
        const string label = "01 读线圈";
        try
        {
            var bits = await Require().ReadCoilsAsync(UnitId, (ushort)pdu, (ushort)quantity);
            ApplyBits(MbArea.Coil, pdu, bits);
            Notify($"{label} 成功：{bits.Length} 位");
        }
        catch (Exception ex) { Fail(label, ex); }
    }

    public async Task ReadDiscreteInputsAsync(int start, int quantity)
    {
        if (!TryResolve(start, MbArea.DiscreteInput, out int pdu) || !ValidateRange(pdu, quantity, 2000)) return;
        const string label = "02 读离散输入";
        try
        {
            var bits = await Require().ReadInputsAsync(UnitId, (ushort)pdu, (ushort)quantity);
            ApplyBits(MbArea.DiscreteInput, pdu, bits);
            Notify($"{label} 成功：{bits.Length} 位");
        }
        catch (Exception ex) { Fail(label, ex); }
    }

    public async Task ReadHoldingRegistersAsync(int start, int quantity)
    {
        if (!TryResolve(start, MbArea.HoldingRegister, out int pdu) || !ValidateRange(pdu, quantity, 125)) return;
        const string label = "03 读保持寄存器";
        try
        {
            var regs = await Require().ReadHoldingRegistersAsync(UnitId, (ushort)pdu, (ushort)quantity);
            ApplyRegisters(MbArea.HoldingRegister, pdu, regs);
            Notify($"{label} 成功：{regs.Length} 寄存器，按 {Cfg.DataType}/{Cfg.ByteOrder} 解码");
        }
        catch (Exception ex) { Fail(label, ex); }
    }

    public async Task ReadInputRegistersAsync(int start, int quantity)
    {
        if (!TryResolve(start, MbArea.InputRegister, out int pdu) || !ValidateRange(pdu, quantity, 125)) return;
        const string label = "04 读输入寄存器";
        try
        {
            var regs = await Require().ReadInputRegistersAsync(UnitId, (ushort)pdu, (ushort)quantity);
            ApplyRegisters(MbArea.InputRegister, pdu, regs);
            Notify($"{label} 成功：{regs.Length} 寄存器，按 {Cfg.DataType}/{Cfg.ByteOrder} 解码");
        }
        catch (Exception ex) { Fail(label, ex); }
    }

    public async Task WriteSingleCoilAsync(int address, bool on)
    {
        const string label = "05 写单线圈";
        if (!TryResolve(address, MbArea.Coil, out int pdu)) return;
        try
        {
            await Require().WriteSingleCoilAsync(UnitId, (ushort)pdu, on);
            var point = FindPoint(pdu) ?? NewPoint(pdu, PointKind.Boolean, "线圈");
            point.Value = on ? "合" : "分";
            point.Time = DateTime.Now;
            point.Good = true;
            point.Source = "Modbus 主站";
            ApplyPoint(point);
            Notify($"{label} 成功：地址={pdu} = {(on ? "合" : "分")}");
        }
        catch (Exception ex) { Fail(label, ex); }
    }

    public async Task WriteSingleRegisterAsync(int address, int value)
    {
        const string label = "06 写单寄存器";
        if (!TryResolve(address, MbArea.HoldingRegister, out int pdu)) return;
        if (value is < ushort.MinValue or > ushort.MaxValue)
        {
            Notify($"{label} 失败：数值超出范围 0~65535，当前 {value}");
            return;
        }
        try
        {
            await Require().WriteSingleRegisterAsync(UnitId, (ushort)pdu, (ushort)value);
            ApplyEngineering(MbArea.HoldingRegister, pdu, value);
            Notify($"{label} 成功：地址={pdu} = {value}");
        }
        catch (Exception ex) { Fail(label, ex); }
    }

    /// <summary>按当前数据类型/字节序/倍率偏移把工程值写入保持寄存器（16 位用 06，32 位用 16）。</summary>
    public async Task WriteTypedValueAsync(int address, string engineeringText)
    {
        const string label = "写入工程值";
        if (!TryResolve(address, MbArea.HoldingRegister, out int pdu)) return;
        if (!ModbusCodec.TryParseEngineering(engineeringText, out double engineering))
        {
            Notify($"{label} 失败：请输入有效数值，当前「{engineeringText}」");
            return;
        }

        var regs = ModbusCodec.Encode(Cfg.DataType, Cfg.ByteOrder, engineering, Cfg.Scale, Cfg.Offset);
        if (!ValidateRange(pdu, regs.Length, 123)) return;
        try
        {
            if (regs.Length == 1)
                await Require().WriteSingleRegisterAsync(UnitId, (ushort)pdu, regs[0]);
            else
                await Require().WriteMultipleRegistersAsync(UnitId, (ushort)pdu, regs);

            ApplyEngineering(MbArea.HoldingRegister, pdu, engineering);
            Notify($"{label} 成功：地址={pdu} 工程值={engineeringText} → 寄存器 [{string.Join(" ", regs.Select(r => r.ToString("X4")))}]");
        }
        catch (Exception ex) { Fail(label, ex); }
    }

    public async Task WriteMultipleCoilsAsync(int start, IReadOnlyList<bool> values)
    {
        const string label = "15 写多线圈";
        if (!TryResolve(start, MbArea.Coil, out int pdu) || !ValidateRange(pdu, values.Count, 1968)) return;
        try
        {
            var bits = values.ToArray();
            await Require().WriteMultipleCoilsAsync(UnitId, (ushort)pdu, bits);
            ApplyBits(MbArea.Coil, pdu, bits);
            Notify($"{label} 成功：起始={pdu}，数量={bits.Length}");
        }
        catch (Exception ex) { Fail(label, ex); }
    }

    public async Task WriteMultipleRegistersAsync(int start, IReadOnlyList<int> values)
    {
        const string label = "16 写多寄存器";
        if (!TryResolve(start, MbArea.HoldingRegister, out int pdu) || !ValidateRange(pdu, values.Count, 123)) return;
        if (values.Any(v => v is < ushort.MinValue or > ushort.MaxValue))
        {
            Notify($"{label} 失败：每个寄存器数值需在 0~65535");
            return;
        }
        try
        {
            var regs = values.Select(v => (ushort)v).ToArray();
            await Require().WriteMultipleRegistersAsync(UnitId, (ushort)pdu, regs);
            ApplyRegisters(MbArea.HoldingRegister, pdu, regs);
            Notify($"{label} 成功：起始={pdu}，数量={regs.Length}（原始寄存器值）");
        }
        catch (Exception ex) { Fail(label, ex); }
    }

    public async Task<IReadOnlyDictionary<byte, string>> ReadDeviceIdentificationAsync(byte category = 1, byte objectId = 0)
    {
        const string label = "43 读设备标识";
        var idCategory = (DeviceIdCategory)Math.Clamp(category, (byte)1, (byte)4);
        try
        {
            var map = await Require().ReadDeviceIdentificationAsync(UnitId, idCategory, objectId);
            var text = string.Join("；", map.OrderBy(kv => kv.Key)
                .Select(kv => $"{ModbusDeviceId.ObjectName(kv.Key)}={kv.Value}"));
            Notify($"{label} 成功：{text}");
            return map;
        }
        catch (Exception ex)
        {
            Fail(label, ex);
            return new Dictionary<byte, string>();
        }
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
        int words = ModbusCodec.WordsPerElement(Cfg.DataType);
        if (registers.Length < words)
        {
            Notify($"读取到 {registers.Length} 个寄存器，不足 {Cfg.DataType} 所需的 {words} 个，无法解码");
            return;
        }
        for (int i = 0; i + words <= registers.Length; i += words)
        {
            int addr = start + i;
            double raw = ModbusCodec.DecodeRaw(Cfg.DataType, Cfg.ByteOrder, registers, i);
            double engineering = ModbusCodec.ToEngineering(raw, Cfg.Scale, Cfg.Offset);
            ApplyEngineering(area, addr, engineering);
        }
    }

    private void ApplyEngineering(MbArea area, int addr, double engineering)
    {
        var point = FindPoint(addr);
        if (point is null || AreaOf(point.Kind) != area)
            point = NewPoint(addr, area == MbArea.HoldingRegister ? PointKind.Scaled : PointKind.IntegratedTotal,
                area == MbArea.HoldingRegister ? "保持寄存器" : "输入寄存器");

        point.Value = ModbusCodec.FormatEngineering(engineering, Cfg);
        point.Good = true;
        point.Time = DateTime.Now;
        point.Source = "Modbus 主站";
        ApplyPoint(point);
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

    private void Fail(string label, Exception ex)
    {
        Notify($"{label} 失败：{Describe(ex)}");
        // 从站异常码、应答超时与应答校验失败不代表链路断开；真正的链路异常交给子类触发重连
        bool linkBroken = ex is IOException or SocketException or ObjectDisposedException;
        if (linkBroken && !IsTimeout(ex) && !IsChecksumError(ex))
            OnTransportError(ex);
    }

    /// <summary>
    /// 识别应答超时：NModbus 在 TCP 读超时时会抛 IOException（内层 SocketException 为 TimedOut），
    /// 串口/网络也可能直接抛 TimeoutException，需要与真正的断链 IOException 区分。
    /// </summary>
    private static bool IsTimeout(Exception ex) =>
        ex is TimeoutException ||
        (ex is IOException &&
         (ex.InnerException is TimeoutException ||
          ex.InnerException is SocketException { SocketErrorCode: SocketError.TimedOut }));

    /// <summary>NModbus RTU 校验失败（Checksums failed to match）抛的是 IOException，但链路本身仍可用。</summary>
    private static bool IsChecksumError(Exception ex) =>
        ex is IOException && ex.Message.Contains("Checksum", StringComparison.OrdinalIgnoreCase);

    private static string Describe(Exception ex) => ex switch
    {
        SlaveException slave => $"从站异常响应 {ModbusFraming.ExceptionText(slave.SlaveExceptionCode)}",
        TimeoutException => "应答超时",
        IOException io when IsTimeout(io) => "应答超时",
        IOException io when IsChecksumError(io) => $"应答校验失败：{io.Message}",
        IOException io => $"链路异常：{io.Message}",
        _ when IsTimeout(ex) => "应答超时",
        _ => ex.Message
    };

    protected void StopCore()
    {
        Running = false;
        try { _pollCts?.Cancel(); } catch { /* ignore */ }
        _pollCts?.Dispose();
        _pollCts = null;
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
