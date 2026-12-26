using System.Text;
using ThingsSimulator.Protocols.Dlt;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.FrameCodec;

public class Dlt698FramingTests
{
    [Fact]
    public void Golden_ReadAndResponse_ParseAndBuild()
    {
        var req = GoldenSamples.Get("698-read-voltage");
        var parsedReq = Dlt698Framing.TryExtract(req, out var consumed1);
        Assert.NotNull(parsedReq);
        Assert.Equal(req.Length, consumed1);
        Assert.Equal((byte)0x43, parsedReq.Control);
        Assert.False(parsedReq.FromSlave);
        Assert.True(parsedReq.ClientInitiated);
        Assert.Equal(Dlt698Framing.ControlFunctionData, parsedReq.ControlFunction);
        Assert.Equal((byte)0x05, parsedReq.Service);
        Assert.Equal(Dlt698Framing.NormalSubType, parsedReq.SubType);
        Assert.False(parsedReq.TimeTagPresent);
        Assert.Equal((byte)0x01, parsedReq.Piid);
        Assert.Equal("02", parsedReq.AddressText);
        Assert.Equal((byte)0x01, parsedReq.ClientAddress);
        Assert.Equal(0x2000, parsedReq.OiOfFrame);
        Assert.Equal("2000/02/00", parsedReq.OadText);
        Assert.Equal("GET-Request 读对象", parsedReq.FunctionName);
        Assert.Equal(req, Dlt698Framing.BuildRequest("02", 0x01, Dlt698Service.GetRequest, 0x01, Dlt698Framing.BuildOad(0x2000)));

        var resp = GoldenSamples.Get("698-resp-voltage");
        var parsedResp = Dlt698Framing.TryExtract(resp, out var consumed2);
        Assert.NotNull(parsedResp);
        Assert.Equal(resp.Length, consumed2);
        Assert.True(parsedResp.FromSlave);
        Assert.True(parsedResp.IsResponse);
        Assert.Equal((byte)0xC3, parsedResp.Control); // 服务器对客户机请求的响应：DIR=1、PRM=1、功能码 3
        Assert.Equal((byte)0x05, parsedResp.RequestService);
        Assert.True(parsedResp.Success);
        Assert.Equal((byte)0x00, parsedResp.Dar);
        Assert.Equal((byte)0x85, parsedResp.Service);
        Assert.Equal((byte)0x01, parsedResp.Piid);
        Assert.Equal("220.0", Dlt698Framing.DecodeValue(0x2000, parsedResp.Data));
        Assert.Contains("220.0 V", Dlt698Framing.Describe(parsedResp.Oad, parsedResp.Data));
        Assert.Equal(resp, Dlt698Framing.BuildResponse("02", 0x01, Dlt698Service.GetRequest, 0x01,
            Dlt698Framing.BuildOad(0x2000), data: parsedResp.Data));

        var setReq = GoldenSamples.Get("698-write-voltage");
        var parsedSet = Dlt698Framing.TryExtract(setReq, out _);
        Assert.NotNull(parsedSet);
        Assert.Equal((byte)0x06, parsedSet.Service);
        Assert.Equal((byte)0x02, parsedSet.Piid);
        Assert.Equal("220.5", Dlt698Framing.DecodeValue(0x2000, parsedSet.Data));
        Assert.Equal(setReq, Dlt698Framing.BuildRequest("02", 0x01, Dlt698Service.SetRequest, 0x02,
            Dlt698Framing.BuildOad(0x2000), parsedSet.Data));

        var setResp = GoldenSamples.Get("698-resp-set-voltage");
        var parsedSetResp = Dlt698Framing.TryExtract(setResp, out _);
        Assert.NotNull(parsedSetResp);
        Assert.Equal((byte)0x86, parsedSetResp.Service);
        Assert.Equal((byte)0x06, parsedSetResp.RequestService);
        Assert.True(parsedSetResp.Success);
        Assert.Equal(setResp, Dlt698Framing.BuildResponse("02", 0x01, Dlt698Service.SetRequest, 0x02,
            Dlt698Framing.BuildOad(0x2000)));
    }

    [Fact]
    public void Golden_OfficialAppendixD_ApdusMatchByteForByte()
    {
        // 附录 D.3.1：读通信地址（OI=4001，属性 2，octet-string 压缩 BCD）
        Assert.Equal("05 01 01 40 01 02 00 00", Dlt698Framing.FormatHex(Dlt698Framing.BuildRequestApdu(
            Dlt698Service.GetRequest, 0x01, Dlt698Framing.BuildOad(0x4001))));
        var getAddrResp = Dlt698Framing.TryExtract(GoldenSamples.Get("698-d31-get-addr-resp"), out _);
        Assert.NotNull(getAddrResp);
        Assert.Equal("4001/02/00", getAddrResp.OadText);
        Assert.True(Dlt698Framing.TryDecodeValue(0x4001, getAddrResp.Data, out var addrValue));
        Assert.Equal("123456789012", addrValue);

        // 附录 D.4.1：设置日期时间（OI=4000，date_time_s = 1C + 年 BE + 月 日 时 分 秒）
        var clockData = Dlt698Framing.EncodeValue(Dlt698Framing.ClockOi, "2016-01-20 16:27:11");
        Assert.Equal("1C 07 E0 01 14 10 1B 0B", Dlt698Framing.FormatHex(clockData));
        Assert.Equal("06 01 02 40 00 02 00 1C 07 E0 01 14 10 1B 0B 00",
            Dlt698Framing.FormatHex(Dlt698Framing.BuildRequestApdu(Dlt698Service.SetRequest, 0x02,
                Dlt698Framing.BuildOad(Dlt698Framing.ClockOi), clockData)));
        Assert.Equal("86 01 02 40 00 02 00 00 00 00",
            Dlt698Framing.FormatHex(Dlt698Framing.BuildResponseApdu(Dlt698Service.SetRequest, 0x02,
                Dlt698Framing.BuildOad(Dlt698Framing.ClockOi))));

        var clockReq = Dlt698Framing.TryExtract(GoldenSamples.Get("698-d41-set-clock-req"), out _);
        Assert.NotNull(clockReq);
        Assert.Equal("4000/02/00", clockReq.OadText);
        Assert.Equal("2016-01-20 16:27:11", Dlt698Framing.DecodeValue(Dlt698Framing.ClockOi, clockReq.Data));
    }

    [Fact]
    public void Golden_OfficialAppendixD_LinkManagementAndReport()
    {
        var loginReq = Dlt698Framing.TryExtract(GoldenSamples.Get("698-d1-login-req"), out var c1);
        Assert.NotNull(loginReq);
        Assert.Equal(32, c1);
        Assert.True(loginReq.IsLinkManagement);
        Assert.Equal((byte)0x81, loginReq.Control);
        Assert.Equal((byte)0x01, loginReq.Service);
        Assert.Equal("070919051620", loginReq.AddressText);
        Assert.Equal((byte)0x00, loginReq.ClientAddress);
        Assert.Equal(0, loginReq.Data[0]); // 0 = 建立连接（登录）

        var loginResp = Dlt698Framing.TryExtract(GoldenSamples.Get("698-d1-login-resp"), out var c2);
        Assert.NotNull(loginResp);
        Assert.Equal(50, c2);
        Assert.Equal((byte)0x01, loginResp.Control);
        Assert.Equal((byte)0x81, loginResp.Service);
        Assert.True(loginResp.IsResponse); // 0x81 >= 0x80 属响应类标签（但 IsLinkManagement 优先分支）
        Assert.Equal(0x80, loginResp.Data[0]); // Result bit7=时钟可信，bit0..6=0 成功

        var report = Dlt698Framing.TryExtract(GoldenSamples.Get("698-report-voltage"), out var c3);
        Assert.NotNull(report);
        Assert.Equal(25, c3);
        Assert.Equal((byte)0x83, report.Control); // 服务器主动上报：DIR=1、PRM=0
        Assert.False(report.Prm);
        Assert.True(report.IsResponse);
        Assert.Equal((byte)0x88, report.Service);
        Assert.Equal("2000/02/00", report.OadText);
        Assert.Equal("220.0", Dlt698Framing.DecodeValue(0x2000, report.Data));
    }

    [Fact]
    public void Golden_RealCapture_ValidatesStandardHeaderAndCrc()
    {
        // 真实抓包：SA 描述符 0x05 → 6 字节地址，CA=0x10，HCS=B5 0B，FCS=05 69
        var frame = GoldenSamples.Get("698-capture-set-request");
        var parsed = Dlt698Framing.TryExtract(frame, out var consumed);
        Assert.NotNull(parsed);
        Assert.Equal(frame.Length, consumed);
        Assert.Equal((byte)0x43, parsed.Control);
        Assert.Equal((byte)0x05, parsed.AddressDescriptor);
        Assert.Equal(6, parsed.Address.Length);
        Assert.Equal("080000000000", parsed.AddressText);
        Assert.Equal((byte)0x10, parsed.ClientAddress);
        Assert.Equal((byte)0x06, parsed.Service);
        Assert.Equal((byte)0x04, parsed.Piid);   // APDU 中 PIID 位于子类型 01 之后（apdu[2]）
        Assert.Equal("4000/02/00", parsed.OadText);
        Assert.Equal("2016-09-11 18:30:00", Dlt698Framing.DecodeValue(Dlt698Framing.ClockOi, parsed.Data));

        // 篡改 HCS（第 12 字节）或 FCS（第 30 字节）都必须被拒绝
        foreach (int pos in new[] { 12, 30 })
        {
            var bad = frame.ToArray();
            bad[pos] ^= 0xFF;
            Assert.Null(Dlt698Framing.TryExtract(bad, out var skipped));
            Assert.Equal(1, skipped);
        }
    }

    [Fact]
    public void Crc16X25_KnownVector()
    {
        // CRC-16/X-25（PPP FCS-16）标准校验向量："123456789" → 0x906E
        Assert.Equal(0x906E, Dlt698Framing.Crc16(Encoding.ASCII.GetBytes("123456789")));
    }

    [Fact]
    public void OadAndAddress_Helpers()
    {
        Assert.Equal(new byte[] { 0x20, 0x00, 0x02, 0x03 }, Dlt698Framing.BuildOad(0x2000, 2, 3));
        Assert.Equal(Dlt698Framing.ValueProperty, Dlt698Framing.BuildOad(0x2000)[2]);
        Assert.Equal(0x2000, Dlt698Framing.OiOf(Dlt698Framing.BuildOad(0x2000)));
        Assert.Equal("2000/02/03", Dlt698Framing.OadText(Dlt698Framing.BuildOad(0x2000, 2, 3)));

        Assert.Equal(new byte[] { 0x12, 0x34 }, Dlt698Framing.ParseAddress("1234"));
        Assert.Equal(new byte[] { 0x12, 0x34, 0x56, 0x78, 0x9F }, Dlt698Framing.ParseAddress("123456789")); // 奇数位补 F
        Assert.Equal(new byte[] { 0x1F }, Dlt698Framing.ParseAddress("zz1"));
        Assert.Equal(new byte[] { 0x02 }, Dlt698Framing.ParseAddress("02"));
        Assert.Equal(new byte[] { 0x00 }, Dlt698Framing.ParseAddress(""));
        Assert.Equal((byte)0x1A, Dlt698Framing.ParseClientAddress("1A"));

        Assert.Equal((byte)0x01, Dlt698Framing.BuildAddressDescriptor(2));       // 单地址，2 字节
        Assert.Equal((byte)0xC5, Dlt698Framing.BuildAddressDescriptor(6, 3, 0)); // 广播地址，6 字节
        Assert.Equal(6, Dlt698Framing.AddressLengthOf(0x05));
        Assert.Equal((byte)0x43, Dlt698Framing.BuildControl(false));
        Assert.Equal((byte)0xC3, Dlt698Framing.BuildControl(true));              // 默认服务器响应 PRM=1
        Assert.Equal((byte)0x83, Dlt698Framing.BuildControl(true, serverResponse: false));
        Assert.Equal(9, Dlt698Framing.KnownObjects.Length); // 附录 E 标准 OI
    }

    [Fact]
    public void Value_EncodeDecode_RoundTrip()
    {
        var bytes = Dlt698Framing.EncodeValue(0x2000, "220.5");
        Assert.Equal(new byte[] { 0x12, 0x08, 0x9D }, bytes); // long-unsigned 2205 大端
        Assert.True(Dlt698Framing.TryDecodeValue(0x2000, bytes, out var v));
        Assert.Equal("220.5", v);

        var energy = Dlt698Framing.EncodeValue(0x0010, "123.45"); // 正向有功电能 double-long-unsigned，换算 -2
        Assert.Equal(new byte[] { 0x06, 0x00, 0x00, 0x30, 0x39 }, energy);
        Assert.True(Dlt698Framing.TryDecodeValue(0x0010, energy, out var eText));
        Assert.Equal("123.45", eText);

        var neg = Dlt698Framing.EncodeValue(0x2001, "-0.500"); // 电流 double-long，换算 -3
        Assert.Equal(Dlt698Framing.TagDoubleLong, neg[0]);
        Assert.Equal(new byte[] { 0x05, 0xFF, 0xFF, 0xFE, 0x0C }, neg);
        Assert.True(Dlt698Framing.TryDecodeValue(0x2001, neg, out var negText));
        Assert.Equal("-0.500", negText);

        var time = Dlt698Framing.EncodeValue(Dlt698Framing.ClockOi, "2026-12-26 10:30:45");
        Assert.Equal(8, time.Length);
        Assert.Equal(new byte[] { 0x1C, 0x07, 0xEA, 0x0C, 0x1A, 0x0A, 0x1E, 0x2D }, time);
        Assert.True(Dlt698Framing.TryDecodeValue(Dlt698Framing.ClockOi, time, out var dt));
        Assert.Equal("2026-12-26 10:30:45", dt);

        // 类型标签未知或截断时拒绝解码
        Assert.False(Dlt698Framing.TryDecodeValue(0x2000, new byte[] { 0x7F, 0x01 }, out _));
        Assert.False(Dlt698Framing.TryDecodeValue(0x0010, new byte[] { 0x06, 0x01 }, out _));
        Assert.Equal("--", Dlt698Framing.DecodeValue(0x2000, new byte[] { 0x7F }));
    }

    [Fact]
    public void Scrambled_Apdu_Plus33RoundTrips()
    {
        var apdu = Dlt698Framing.BuildRequestApdu(Dlt698Service.GetRequest, 0x05, Dlt698Framing.BuildOad(0x2000));
        var frame = Dlt698Framing.BuildFrame("02", 0x01, apdu, scramble: true);
        Assert.Equal(0x4B, frame[3]); // 0x43 | SC(0x08) = 0x4B
        Assert.NotEqual(0x05, frame[9]); // APDU 字节已加 33H
        var parsed = Dlt698Framing.TryExtract(frame, out var used);
        Assert.NotNull(parsed);
        Assert.Equal(frame.Length, used);
        Assert.True(parsed.Scrambled);
        Assert.Equal((byte)0x05, parsed.Service);
        Assert.Equal("2000/02/00", parsed.OadText);
    }

    [Fact]
    public void TryExtract_Truncated_ReturnsNull()
    {
        var frame = GoldenSamples.Get("698-resp-voltage");
        for (int len = 1; len < frame.Length; len++)
            Assert.Null(Dlt698Framing.TryExtract(frame.AsSpan(0, len), out _));
    }

    [Fact]
    public void TryExtract_InvalidFrames_SkipOneByte()
    {
        var frame = GoldenSamples.Get("698-read-voltage").ToArray();
        // 布局：0=68 1..2=L 3=C 4=描述符 5=SA 6=CA 7..8=HCS 9..16=APDU 17..18=FCS 19=16
        void AssertRejected(Action<byte[]> tamper)
        {
            var bad = frame.ToArray();
            tamper(bad);
            Assert.Null(Dlt698Framing.TryExtract(bad, out var consumed));
            Assert.Equal(1, consumed);
        }

        AssertRejected(f => f[1] = 0x05);            // 长度小于最小值
        AssertRejected(f => f[7] ^= 0xFF);           // HCS 错
        AssertRejected(f => f[17] ^= 0xFF);          // FCS 错
        AssertRejected(f => f[^1] = 0x00);           // 结束符错
        AssertRejected(f => f[4] = 0x0F);            // 地址描述符声明的长度超出帧
        AssertRejected(f => f[2] = 0x40);            // 长度域 bit14 保留位非 0 → 超上限
    }

    [Fact]
    public void TryExtract_PreambleFe_IsSkipped()
    {
        var frame = GoldenSamples.Get("698-read-voltage");
        byte[] buffer = [0xFE, 0xFE, .. frame];
        Assert.Null(Dlt698Framing.TryExtract(buffer, out var consumed));
        Assert.Equal(2, consumed);
        var parsed = Dlt698Framing.TryExtract(buffer.AsSpan(consumed), out var used);
        Assert.NotNull(parsed);
        Assert.Equal(frame.Length, used);
    }

    [Fact]
    public void TryExtract_GarbageBeforeStart_ReportsSkip()
    {
        var frame = GoldenSamples.Get("698-read-voltage");
        byte[] buffer = [0x11, 0x22, .. frame];
        Assert.Null(Dlt698Framing.TryExtract(buffer, out var consumed));
        Assert.Equal(2, consumed);
        Assert.NotNull(Dlt698Framing.TryExtract(buffer.AsSpan(consumed), out _));
    }

    [Fact]
    public void TryExtract_ValidCrcButUnsupportedApdu_SkipsWholeFrame()
    {
        var oad = Dlt698Framing.BuildOad(0x2000);
        byte[] apdu = [0x85, 0x01, 0x01, .. oad]; // 缺少 Get-Result 与可选域，APDU 不完整但帧长与 CRC 正确
        var frame = Dlt698Framing.BuildFrame("02", 0x01, apdu, fromServer: true);
        Assert.Null(Dlt698Framing.TryExtract(frame, out var consumed));
        Assert.Equal(frame.Length, consumed); // CRC 通过但 APDU 不在支持子集：整帧跳过防误同步
    }
}
