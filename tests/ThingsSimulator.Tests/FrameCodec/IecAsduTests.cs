using System.Buffers.Binary;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.IEC60870;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.FrameCodec;

public class IecAsduTests
{
    private static readonly IecAppParameters Default = new();

    [Fact]
    public void Asdu_EncodeDecode_StandardSpNa1()
    {
        var asdu = new IecAsdu(IecTypeId.M_SP_NA_1, IecCot.SPONTANEOUS, Default, 1) { Test = false, Negative = false };
        asdu.Add(1, [0x01]);
        Assert.Equal(Hex.Parse("01 01 03 01 01 00 00 01"), asdu.Encode(Default));

        var decoded = IecAsdu.Decode(asdu.Encode(Default), Default);
        Assert.NotNull(decoded);
        Assert.Equal(IecTypeId.M_SP_NA_1, decoded.TypeId);
        Assert.Equal(IecCot.SPONTANEOUS, decoded.Cot);
        Assert.Equal(1, decoded.Ca);
        Assert.Single(decoded.Objects);
        Assert.Equal(1, decoded.Objects[0].IoA);
        Assert.Equal(new byte[] { 0x01 }, decoded.Objects[0].Data);
    }

    [Fact]
    public void Asdu_TestAndNegativeBits_RoundTrip()
    {
        var asdu = new IecAsdu(IecTypeId.C_IC_NA_1, IecCot.ACTIVATION, Default, 1)
        { Test = true, Negative = true };
        asdu.Add(0, [20]);
        var decoded = IecAsdu.Decode(asdu.Encode(Default), Default);
        Assert.NotNull(decoded);
        Assert.True(decoded.Test);
        Assert.True(decoded.Negative);
        Assert.Equal(IecCot.ACTIVATION, decoded.Cot);
    }

    [Fact]
    public void Asdu_TwoByteCot_IncludesOa()
    {
        var par = new IecAppParameters(SizeOfCa: 2, SizeOfIoa: 3, SizeOfCot: 2, Oa: 7);
        var asdu = new IecAsdu(IecTypeId.M_SP_NA_1, IecCot.PERIODIC, par, 0x1234)
        { Oa = 7 };
        asdu.Add(0x010203, [0x81]);
        var bytes = asdu.Encode(par);
        Assert.Equal((byte)7, bytes[3]);
        var decoded = IecAsdu.Decode(bytes, par);
        Assert.NotNull(decoded);
        Assert.Equal(7, decoded.Oa);
        Assert.Equal(0x1234, decoded.Ca);
        Assert.Equal(0x010203, decoded.Objects[0].IoA);
    }

    [Fact]
    public void Asdu_SequencedObjects_IncrementIoa()
    {
        var par = Default;
        var asdu = new IecAsdu(IecTypeId.M_SP_NA_1, IecCot.PERIODIC, par, 1) { Sequenced = true };
        asdu.Add(100, [0x01]);
        asdu.Add(101, [0x00]);
        asdu.Add(102, [0x81]);
        var decoded = IecAsdu.Decode(asdu.Encode(par), par);
        Assert.NotNull(decoded);
        Assert.True(decoded.Sequenced);
        Assert.Equal([100, 101, 102], decoded.Objects.Select(o => o.IoA).ToArray());
    }

    [Theory]
    [InlineData("01")]
    [InlineData("01 01 03")]
    [InlineData("01 01 03 01 01 00 00")]
    [InlineData("01 01 03 01 01 00 00 01 02")]
    public void Asdu_Truncated_ReturnsNullOrPartial(string hex)
    {
        var result = IecAsdu.Decode(Hex.Parse(hex), Default);
        if (result is not null)
            Assert.True(result.Objects.Count < 2);
    }

    [Fact]
    public void IecTime_Cp56_RoundTrip()
    {
        var time = new DateTime(2024, 12, 27, 16, 2, 19, 260);
        var bytes = IecTime.Encode(time);
        Assert.Equal(7, bytes.Length);
        var decoded = IecTime.Decode(bytes);
        Assert.Equal(time.Year, decoded.Year);
        Assert.Equal(time.Month, decoded.Month);
        Assert.Equal(time.Day, decoded.Day);
        Assert.Equal(time.Hour, decoded.Hour);
        Assert.Equal(time.Minute, decoded.Minute);
        Assert.Equal(time.Second, decoded.Second);
        Assert.Equal(time.Millisecond, decoded.Millisecond);
    }

    [Fact]
    public void IecElements_Commands_EncodeAndParse()
    {
        var sc = new IecAsdu(IecTypeId.C_SC_NA_1, IecCot.ACTIVATION, Default, 1);
        sc.Add(245, IecElements.Single(true, false));
        Assert.Equal(new byte[] { 0x01 }, sc.Objects[0].Data);
        Assert.Equal(("单点命令", "合闸"), IecElements.ParseCommand(sc, sc.Objects[0]));

        var dc = new IecAsdu(IecTypeId.C_DC_NA_1, IecCot.ACTIVATION, Default, 1);
        dc.Add(246, IecElements.Double(2, true));
        Assert.Equal(new byte[] { 0x82 }, dc.Objects[0].Data);
        Assert.Equal(("双点命令", "合闸"), IecElements.ParseCommand(dc, dc.Objects[0]));

        var se = new IecAsdu(IecTypeId.C_SE_NC_1, IecCot.ACTIVATION, Default, 1);
        se.Add(300, IecElements.SetpointShort(12.5f, true));
        var data = se.Objects[0].Data;
        Assert.Equal(12.5f, BinaryPrimitives.ReadSingleLittleEndian(data));
        Assert.Equal(0x80, data[4]);
        Assert.Equal(("浮点设点", "12.500"), IecElements.ParseCommand(se, se.Objects[0]));
    }

    [Fact]
    public void IecAsduCodec_PointRoundTrip()
    {
        var par = Default;
        foreach (var (value, type) in new[]
        {
            ("合", IecTypeId.M_SP_NA_1),
            ("2", IecTypeId.M_DP_NA_1),
            ("-5", IecTypeId.M_ST_NA_1),
            ("0.5000", IecTypeId.M_ME_NA_1),
            ("1234", IecTypeId.M_ME_NB_1),
            ("12.500", IecTypeId.M_ME_NC_1),
            ("98765", IecTypeId.M_IT_NA_1)
        })
        {
            var point = new PointItem { IoA = 1, Value = value, Good = true };
            var data = IecAsduCodec.BuildInformationObject(point, type);
            Assert.NotNull(data);
            var asdu = new IecAsdu(type, IecCot.PERIODIC, par, 1);
            asdu.Add(1, data);
            var decoded = IecAsduCodec.Decode(asdu, par);
            Assert.Single(decoded);
            Assert.True(decoded[0].Good);
        }
    }

    [Fact]
    public void IecAsduCodec_InvalidQuality_MarksBad()
    {
        var par = Default;
        var asdu = new IecAsdu(IecTypeId.M_SP_NA_1, IecCot.PERIODIC, par, 1);
        asdu.Add(1, [0x81]); // IV=1
        var points = IecAsduCodec.Decode(asdu, par);
        Assert.False(points[0].Good);
        Assert.Equal("合", points[0].Value);
    }
}
