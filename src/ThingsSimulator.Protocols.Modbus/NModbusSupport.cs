using NModbus;
using NModbus.IO;
using ThingsSimulator.Core.Models;

namespace ThingsSimulator.Protocols.Modbus;

/// <summary>NModbus 内部日志无需进入 UI，报文由 <see cref="FrameLoggingStream"/> 直接旁路。</summary>
internal sealed class SilentModbusLogger : IModbusLogger
{
    public static readonly SilentModbusLogger Instance = new();
    private SilentModbusLogger() { }
    public bool ShouldLog(LoggingLevel level) => false;
    public void Log(LoggingLevel level, string message) { }
}

/// <summary>全局唯一的 NModbus 工厂（功能码服务表 + 静默日志）。</summary>
internal static class NModbusHost
{
    public static readonly IModbusFactory Factory = new ModbusFactory(logger: SilentModbusLogger.Instance);
}

/// <summary>
/// 套在真实串口/网络流上的 NModbus 流资源：字节原样透传，
/// 同时按 MBAP / RTU 帧边界切出完整帧交给 UI 报文监视。
/// </summary>
internal sealed class FrameLoggingStream : IStreamResource
{
    private readonly Stream _stream;
    private readonly bool _tcp;
    private readonly Action<FrameDirection, string, byte[]> _log;
    private readonly string _txLabel;
    private readonly string _rxLabel;
    private readonly Action? _discard;
    private readonly List<byte> _pending = new();
    private readonly object _gate = new();
    private int _readTimeout = 3000;
    private int _writeTimeout = 3000;

    public FrameLoggingStream(Stream stream, bool tcp, Action<FrameDirection, string, byte[]> log,
        string txLabel, string rxLabel, Action? discard = null)
    {
        _stream = stream;
        _tcp = tcp;
        _log = log;
        _txLabel = txLabel;
        _rxLabel = rxLabel;
        _discard = discard;
    }

    public int InfiniteTimeout => Timeout.Infinite;

    public int ReadTimeout
    {
        get => _readTimeout;
        set { _readTimeout = value; TrySetStream(() => _stream.ReadTimeout = value); }
    }

    public int WriteTimeout
    {
        get => _writeTimeout;
        set { _writeTimeout = value; TrySetStream(() => _stream.WriteTimeout = value); }
    }

    public int Read(byte[] buffer, int offset, int count)
    {
        int read = _stream.Read(buffer, offset, count);
        if (read > 0)
        {
            lock (_gate)
            {
                for (int i = 0; i < read; i++) _pending.Add(buffer[offset + i]);
                SplitFrames();
            }
        }
        return read;
    }

    public void Write(byte[] buffer, int offset, int count)
    {
        var frame = buffer.AsSpan(offset, count).ToArray();
        _log(FrameDirection.Tx, _txLabel, frame);
        _stream.Write(buffer, offset, count);
    }

    public void DiscardInBuffer()
    {
        lock (_gate) _pending.Clear();
        try { _discard?.Invoke(); } catch { /* ignore */ }
    }

    /// <summary>把累积字节按帧长切分，凑够一帧就写一条报文日志。</summary>
    private void SplitFrames()
    {
        while (_pending.Count > 0)
        {
            var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_pending);
            if (!ModbusFraming.TryResponseLength(span, _tcp, out int length))
            {
                // 帧头异常（长度域非法/功能码未知）：丢弃残留，避免缓冲无界增长
                if (_pending.Count > 512) _pending.Clear();
                return;
            }
            if (_pending.Count < length) return;

            var frame = span[..length].ToArray();
            _pending.RemoveRange(0, length);
            _log(FrameDirection.Rx, _rxLabel, frame);
        }
    }

    private static void TrySetStream(Action action)
    {
        try { action(); } catch { /* 流不支持超时设置 */ }
    }

    public void Dispose()
    {
        try { _stream.Dispose(); } catch { /* ignore */ }
    }
}

/// <summary>
/// 把模拟器的点位表包装成 NModbus 从站数据区：
/// 读 → 点位当前值；写 → 更新点位并回传命令事件。
/// 点位不存在时抛 <see cref="InvalidModbusRequestException"/>，由 NModbus 生成 02 异常应答。
/// </summary>
internal sealed class SimulatorDataStore : ISlaveDataStore
{
    public SimulatorDataStore(ModbusSessionBase session, int unit)
    {
        CoilDiscretes = new BitSource(session, unit, MbArea.Coil);
        CoilInputs = new BitSource(session, unit, MbArea.DiscreteInput);
        HoldingRegisters = new RegisterSource(session, unit, MbArea.HoldingRegister);
        InputRegisters = new RegisterSource(session, unit, MbArea.InputRegister);
    }

    public IPointSource<bool> CoilDiscretes { get; }
    public IPointSource<bool> CoilInputs { get; }
    public IPointSource<ushort> HoldingRegisters { get; }
    public IPointSource<ushort> InputRegisters { get; }

    private sealed class BitSource(ModbusSessionBase session, int unit, MbArea area) : IPointSource<bool>
    {
        public bool[] ReadPoints(ushort startAddress, ushort numberOfPoints) =>
            session.ReadAreaBits(unit, area, startAddress, numberOfPoints);

        public void WritePoints(ushort startAddress, bool[] points) =>
            session.WriteAreaBits(unit, area, startAddress, points);
    }

    private sealed class RegisterSource(ModbusSessionBase session, int unit, MbArea area) : IPointSource<ushort>
    {
        public ushort[] ReadPoints(ushort startAddress, ushort numberOfPoints) =>
            session.ReadAreaRegisters(unit, area, startAddress, numberOfPoints);

        public void WritePoints(ushort startAddress, ushort[] points) =>
            session.WriteAreaRegisters(unit, area, startAddress, points);
    }
}
