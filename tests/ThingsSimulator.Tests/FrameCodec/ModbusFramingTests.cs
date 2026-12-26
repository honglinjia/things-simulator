using ThingsSimulator.Protocols.Modbus;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.FrameCodec;

public class ModbusFramingTests
{
    [Fact]
    public void Crc16_StandardVector()
    {
        Assert.Equal(0x1774, ModbusFraming.Crc16(Hex.Parse("01 03 00 6B 00 03")));
        Assert.Equal(0x7A05, ModbusFraming.Crc16(Hex.Parse("01 03 06 02 2B 00 00 00 64")));
    }

    [Theory]
    [InlineData("modbus-rtu-read-req", "01", "03 00 6B 00 03")]
    [InlineData("modbus-rtu-read-resp", "01", "03 06 02 2B 00 00 00 64")]
    [InlineData("modbus-rtu-exception", "01", "83 02")]
    public void Rtu_Golden_RoundTrip(string sample, string unit, string pduHex)
    {
        var bytes = GoldenSamples.Get(sample);
        Assert.True(ModbusFraming.TryParseRtu(bytes, out var parsedUnit, out var parsedPdu));
        Assert.Equal(byte.Parse(unit, System.Globalization.NumberStyles.HexNumber), parsedUnit);
        Assert.Equal(Hex.Parse(pduHex), parsedPdu);
        Assert.Equal(bytes, ModbusFraming.WrapRtu(parsedUnit, parsedPdu));
    }

    [Fact]
    public void Rtu_CorruptedCrc_Rejected()
    {
        var frame = GoldenSamples.Get("modbus-rtu-read-req");
        frame[^1] ^= 0xFF;
        Assert.False(ModbusFraming.TryParseRtu(frame, out _, out _));
        Assert.False(ModbusFraming.TryParseRtu([0x01, 0x03], out _, out _));
    }

    [Fact]
    public void Mbap_Golden_RoundTrip()
    {
        var req = GoldenSamples.Get("modbus-tcp-read-req");
        var (tid, unit, pdu) = ModbusFraming.ParseMbap(req);
        Assert.Equal((ushort)1, tid);
        Assert.Equal((byte)1, unit);
        Assert.Equal(Hex.Parse("03 00 6B 00 03"), pdu);
        Assert.Equal(req, ModbusFraming.WrapMbap(tid, unit, pdu));
        Assert.Equal(12, ModbusFraming.MbapLength(req));
        Assert.True(ModbusFraming.IsMbapComplete(req));

        var resp = GoldenSamples.Get("modbus-tcp-read-resp");
        Assert.Equal(15, ModbusFraming.MbapLength(resp));
        Assert.Equal(Hex.Parse("03 06 02 2B 00 00 00 64"), ModbusFraming.ParseMbap(resp).Pdu);
    }

    [Fact]
    public void Mbap_Truncated_NotComplete()
    {
        var req = GoldenSamples.Get("modbus-tcp-read-req");
        for (int len = 0; len < req.Length; len++)
            Assert.False(ModbusFraming.IsMbapComplete(req.AsSpan(0, len)));
        Assert.True(ModbusFraming.IsMbapComplete(req));
    }

    [Fact]
    public void ExceptionPdu_AndText()
    {
        Assert.Equal(new byte[] { 0x83, 0x02 }, ModbusFraming.ExceptionPdu(0x03, 0x02));
        Assert.Contains("非法数据地址", ModbusFraming.ExceptionText(0x02));
        Assert.Equal(Hex.Parse("00 01 00 00 00 03 01 83 02"),
            ModbusFraming.WrapMbap(1, 1, ModbusFraming.ExceptionPdu(3, 2)));
    }

    [Theory]
    [InlineData("modbus-tcp-read-req", true, 12)]
    [InlineData("modbus-tcp-read-resp", true, 15)]
    [InlineData("modbus-tcp-exception", true, 9)]
    [InlineData("modbus-rtu-read-resp", false, 11)]
    [InlineData("modbus-rtu-exception", false, 5)]
    public void TryResponseLength_GoldenFrames(string sample, bool tcp, int expected)
    {
        Assert.True(ModbusFraming.TryResponseLength(GoldenSamples.Get(sample), tcp, out var length));
        Assert.Equal(expected, length);
    }

    [Fact]
    public void TryResponseLength_Truncated_ReturnsFalse()
    {
        var tcp = GoldenSamples.Get("modbus-tcp-read-resp");
        Assert.False(ModbusFraming.TryResponseLength(tcp.AsSpan(0, tcp.Length - 1), true, out _));
        var rtu = GoldenSamples.Get("modbus-rtu-read-resp");
        Assert.False(ModbusFraming.TryResponseLength(rtu.AsSpan(0, 10), false, out _));
    }
}
