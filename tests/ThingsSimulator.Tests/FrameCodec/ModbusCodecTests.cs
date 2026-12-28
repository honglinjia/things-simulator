using NModbus;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Modbus;
using Xunit;

namespace ThingsSimulator.Tests.FrameCodec;

/// <summary>Modbus 数据解释层单测：数据类型、字节序、工程量换算与 0/1-based 参考地址。</summary>
public class ModbusCodecTests
{
    private static ModbusConfig Cfg(string type = ModbusDataType.UInt16, string order = ModbusByteOrder.ABCD,
        double scale = 1, double offset = 0, int decimals = 2, bool oneBased = false) => new()
    {
        DataType = type, ByteOrder = order, Scale = scale, Offset = offset,
        Decimals = decimals, OneBasedAddress = oneBased
    };

    [Fact]
    public void Config_DefaultDataInterpretationIsBackwardCompatible()
    {
        var cfg = new ModbusConfig();
        Assert.Equal("UInt16", cfg.DataType);
        Assert.Equal("ABCD", cfg.ByteOrder);
        Assert.Equal(1, cfg.Scale);
        Assert.Equal(0, cfg.Offset);
        Assert.Equal(2, cfg.Decimals);
        Assert.False(cfg.OneBasedAddress);
    }

    [Theory]
    [InlineData(ModbusDataType.UInt16, 1)]
    [InlineData(ModbusDataType.Int16, 1)]
    [InlineData(ModbusDataType.UInt32, 2)]
    [InlineData(ModbusDataType.Int32, 2)]
    [InlineData(ModbusDataType.Float32, 2)]
    public void WordsPerElement_MatchesRegisterSpan(string type, int expected) =>
        Assert.Equal(expected, ModbusCodec.WordsPerElement(type));

    [Fact]
    public void Int16_NegativeValue_UsesTwosComplement()
    {
        var regs = ModbusCodec.Encode(ModbusDataType.Int16, ModbusByteOrder.ABCD, -25, 1, 0);
        Assert.Equal(new ushort[] { 65511 }, regs);
        Assert.Equal(-25, ModbusCodec.DecodeRaw(ModbusDataType.Int16, ModbusByteOrder.ABCD, regs, 0));

        // UInt16 兼容旧惯例：负值同样按 16 位补码写入
        Assert.Equal(new ushort[] { 65511 }, ModbusCodec.Encode(ModbusDataType.UInt16, ModbusByteOrder.ABCD, -25, 1, 0));
    }

    [Fact]
    public void Int32_And_UInt32_BigEndianRoundTrip()
    {
        var i32 = ModbusCodec.Encode(ModbusDataType.Int32, ModbusByteOrder.ABCD, -123456, 1, 0);
        Assert.Equal(new ushort[] { 0xFFFE, 0x1DC0 }, i32);
        Assert.Equal(-123456, ModbusCodec.DecodeRaw(ModbusDataType.Int32, ModbusByteOrder.ABCD, i32, 0));

        var u32 = ModbusCodec.Encode(ModbusDataType.UInt32, ModbusByteOrder.ABCD, 4000000000, 1, 0);
        Assert.Equal(new ushort[] { 0xEE6B, 0x2800 }, u32);
        Assert.Equal(4000000000d, ModbusCodec.DecodeRaw(ModbusDataType.UInt32, ModbusByteOrder.ABCD, u32, 0));
    }

    [Theory]
    [InlineData(ModbusByteOrder.ABCD, 0x42F6, 0xE979)]
    [InlineData(ModbusByteOrder.CDAB, 0xE979, 0x42F6)]
    [InlineData(ModbusByteOrder.BADC, 0xF642, 0x79E9)]
    [InlineData(ModbusByteOrder.DCBA, 0x79E9, 0xF642)]
    public void Float32_ByteOrderVectors_EncodeAndDecode(string order, ushort hi, ushort lo)
    {
        var expected = new[] { hi, lo };
        var regs = ModbusCodec.Encode(ModbusDataType.Float32, order, 123.456, 1, 0);
        Assert.Equal(expected, regs);
        Assert.Equal(123.456f, (float)ModbusCodec.DecodeRaw(ModbusDataType.Float32, order, regs, 0));
    }

    [Fact]
    public void Float32_And_ScaleOffset_RoundTrip()
    {
        const double engineering = 17.05;
        var cfg = Cfg(ModbusDataType.Float32, ModbusByteOrder.CDAB, 0.1, -5);
        var regs = ModbusCodec.Encode(cfg.DataType, cfg.ByteOrder, engineering, cfg.Scale, cfg.Offset);
        double raw = ModbusCodec.DecodeRaw(cfg.DataType, cfg.ByteOrder, regs, 0);
        Assert.Equal(220.5, raw, 3);
        Assert.Equal(engineering, ModbusCodec.ToEngineering(raw, cfg.Scale, cfg.Offset), 6);
        Assert.Equal("17.05", ModbusCodec.FormatEngineering(ModbusCodec.ToEngineering(raw, cfg.Scale, cfg.Offset), cfg));
    }

    [Fact]
    public void FormatEngineering_DefaultUInt16KeepsIntegerString()
    {
        Assert.Equal("77", ModbusCodec.FormatEngineering(77, Cfg()));
        Assert.Equal("-25", ModbusCodec.FormatEngineering(-25, Cfg(ModbusDataType.Int16)));
        Assert.Equal("220.5", ModbusCodec.FormatEngineering(220.5, Cfg(ModbusDataType.Float32)));
        Assert.Equal("0", ModbusCodec.FormatEngineering(-0.000001, Cfg(ModbusDataType.Float32)));
    }

    [Theory]
    [InlineData(MbArea.Coil, 1, 0)]
    [InlineData(MbArea.Coil, 9999, 9998)]
    [InlineData(MbArea.DiscreteInput, 10001, 0)]
    [InlineData(MbArea.DiscreteInput, 1001, 0)]
    [InlineData(MbArea.InputRegister, 30001, 0)]
    [InlineData(MbArea.InputRegister, 3001, 0)]
    [InlineData(MbArea.HoldingRegister, 40001, 0)]
    [InlineData(MbArea.HoldingRegister, 40201, 200)]
    [InlineData(MbArea.HoldingRegister, 4001, 0)]
    [InlineData(MbArea.HoldingRegister, 4201, 200)]
    public void TryResolveAddress_OneBasedReferenceMapsToPdu(MbArea area, int input, int expectedPdu)
    {
        Assert.True(ModbusCodec.TryResolveAddress(input, area, true, out int pdu, out _));
        Assert.Equal(expectedPdu, pdu);
    }

    [Fact]
    public void TryResolveAddress_RejectsWrongAreaAndOutOfRange()
    {
        Assert.False(ModbusCodec.TryResolveAddress(40001, MbArea.Coil, true, out _, out var err));
        Assert.Contains("线圈(0x)", err);
        Assert.False(ModbusCodec.TryResolveAddress(30001, MbArea.HoldingRegister, true, out _, out err));
        Assert.Contains("保持寄存器(4x)", err);
        Assert.False(ModbusCodec.TryResolveAddress(-1, MbArea.HoldingRegister, false, out _, out _));
        Assert.True(ModbusCodec.TryResolveAddress(200, MbArea.HoldingRegister, false, out int pdu, out _));
        Assert.Equal(200, pdu);
    }
}
