using ThingsSimulator.Protocols.IEC60870;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.FrameCodec;

public class Iec104FrameTests
{
    [Theory]
    [InlineData(Iec104Frame.StartDtAct, "68 04 07 00 00 00")]
    [InlineData(Iec104Frame.StartDtCon, "68 04 0B 00 00 00")]
    [InlineData(Iec104Frame.StopDtAct, "68 04 13 00 00 00")]
    [InlineData(Iec104Frame.StopDtCon, "68 04 17 00 00 00")]
    [InlineData(Iec104Frame.TestFrAct, "68 04 43 00 00 00")]
    [InlineData(Iec104Frame.TestFrCon, "68 04 83 00 00 00")]
    public void UFrame_EncodeMatchesStandard(byte function, string expectedHex)
    {
        var frame = Iec104Frame.Control(function);
        Assert.Equal(Iec104FrameKind.U, frame.Kind);
        Assert.Equal(Hex.Parse(expectedHex), frame.Encode());
        Assert.Equal(frame, Iec104Frame.Decode(frame.Encode()));
    }

    [Fact]
    public void SFrame_EncodeDecode_RoundTrip()
    {
        var frame = Iec104Frame.Ack(3);
        Assert.Equal(Iec104FrameKind.S, frame.Kind);
        Assert.Equal(Hex.Parse("68 04 01 00 06 00"), frame.Encode());
        var decoded = Iec104Frame.Decode(frame.Encode());
        Assert.NotNull(decoded);
        Assert.Equal(Iec104FrameKind.S, decoded.Kind);
        Assert.Equal(3, decoded.RecvSeq);
    }

    [Fact]
    public void IFrame_EncodeDecode_SequenceAndAsdu()
    {
        var asdu = Hex.Parse("64 01 06 01 00 00 00 00 14");
        var frame = Iec104Frame.Data(0, 1, asdu);
        Assert.Equal(Hex.Parse("68 0D 00 00 02 00 64 01 06 01 00 00 00 00 14"), frame.Encode());

        var decoded = Iec104Frame.Decode(frame.Encode());
        Assert.NotNull(decoded);
        Assert.Equal(Iec104FrameKind.I, decoded.Kind);
        Assert.Equal(0, decoded.SendSeq);
        Assert.Equal(1, decoded.RecvSeq);
        Assert.Equal(asdu, decoded.Asdu);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 32767)]
    [InlineData(32767, 1)]
    [InlineData(12345, 23456)]
    public void IFrame_SequenceBoundary_RoundTrip(int sendSeq, int recvSeq)
    {
        var frame = Iec104Frame.Data(sendSeq, recvSeq, [0x01, 0x02]);
        var decoded = Iec104Frame.Decode(frame.Encode());
        Assert.NotNull(decoded);
        Assert.Equal(sendSeq, decoded.SendSeq);
        Assert.Equal(recvSeq, decoded.RecvSeq);
        Assert.Equal(new byte[] { 0x01, 0x02 }, decoded.Asdu);
    }

    [Theory]
    [InlineData("")]
    [InlineData("68")]
    [InlineData("68 04")]
    [InlineData("69 04 07 00 00 00")]
    [InlineData("68 04 03 01 00 00")]
    [InlineData("68 04 01 01 00 00")]
    public void Decode_InvalidFrames_ReturnsNull(string badHex)
    {
        Assert.Null(Iec104Frame.Decode(Hex.Parse(badHex)));
    }

    [Fact]
    public void Encode_LengthFieldEqualsFourPlusAsdu()
    {
        for (int asduLen = 0; asduLen <= 249; asduLen++)
        {
            var frame = Iec104Frame.Data(1, 1, new byte[asduLen]).Encode();
            Assert.Equal(0x68, frame[0]);
            Assert.Equal(4 + asduLen, frame[1]);
            Assert.Equal(6 + asduLen, frame.Length);
        }
    }
}
