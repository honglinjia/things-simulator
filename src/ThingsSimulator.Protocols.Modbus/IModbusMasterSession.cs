using ThingsSimulator.Protocols.Abstractions;

namespace ThingsSimulator.Protocols.Modbus;

/// <summary>Modbus 主站专用契约：标准功能码读写。</summary>
public interface IModbusMasterSession : IProtocolSession
{
    Task ReadCoilsAsync(int start, int quantity);
    Task ReadDiscreteInputsAsync(int start, int quantity);
    Task ReadHoldingRegistersAsync(int start, int quantity);
    Task ReadInputRegistersAsync(int start, int quantity);
    Task WriteSingleCoilAsync(int address, bool on);
    Task WriteSingleRegisterAsync(int address, int value);
    /// <summary>按当前数据类型/字节序/倍率偏移把工程值文本编码并写入保持寄存器。</summary>
    Task WriteTypedValueAsync(int address, string engineeringText);
    Task WriteMultipleCoilsAsync(int start, IReadOnlyList<bool> values);
    Task WriteMultipleRegistersAsync(int start, IReadOnlyList<int> values);
}
