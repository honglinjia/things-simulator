using System.Collections.Concurrent;
using System.IO.Ports;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.Modbus;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.Protocols;

/// <summary>
/// Modbus 第三/四批：异常码与丢包注入、RTU CRC 错误注入、忽略站号、多站号独立点表、
/// FC43 设备标识、串口静默时间与 CSV 点表导入导出。
/// </summary>
public class ModbusAdvancedTests
{
    private static ModbusConfig TcpSlave(int port) => new()
    {
        Protocol = ProtocolKind.ModbusTcp,
        Role = StationRole.Slave,
        Transport = TransportMode.Tcp,
        LocalAddress = "127.0.0.1",
        Port = port,
        SlaveId = 1,
        SimEnabled = false,
        TickMs = 10000
    };

    private static ModbusConfig TcpMaster(int port, int slaveId = 1, int readTimeoutMs = 500) => new()
    {
        Protocol = ProtocolKind.ModbusTcp,
        Role = StationRole.Master,
        Transport = TransportMode.Tcp,
        Host = "127.0.0.1",
        Port = port,
        SlaveId = slaveId,
        AutoPoll = false,
        AutoReconnect = false,
        ConnectTimeoutMs = 500,
        ReadTimeoutMs = readTimeoutMs,
        WriteTimeoutMs = readTimeoutMs,
        Retries = 0,
        WaitToRetryMs = 50
    };

    [Fact]
    public async Task Slave_InjectsFixedAndRandomExceptionCodes()
    {
        int port = Iec104TestHarness.FreePort();
        var slaveCfg = TcpSlave(port);
        using var slave = new ModbusTcpSlaveSession(slaveCfg);
        using var master = new ModbusTcpMasterSession(TcpMaster(port));
        var notices = new ConcurrentQueue<string>();
        var slaveNotices = new ConcurrentQueue<string>();
        master.Notification += (_, s) => notices.Enqueue(s);
        slave.Notification += (_, s) => slaveNotices.Enqueue(s);

        await slave.StartAsync();
        await master.StartAsync();
        await WaitHelper.AssertUntilAsync(() => master.State == LinkState.Online, "主站应连接成功");

        // 百分比为 0 时不注入
        slaveCfg.ExceptionInjectCode = 6;
        slaveCfg.ExceptionInjectPercent = 0;
        await master.ReadHoldingRegistersAsync(200, 1);
        await WaitHelper.AssertUntilAsync(() =>
            master.Points.FirstOrDefault(p => p.IoA == 200)?.Value == "25",
            "异常注入概率为 0 时应正常读取");

        // 固定异常码 06
        slaveCfg.ExceptionInjectPercent = 100;
        await master.ReadHoldingRegistersAsync(201, 1);
        await WaitHelper.AssertUntilAsync(() =>
            notices.Any(n => n.Contains("从站设备忙 (06)")),
            "应返回指定的异常码 06");

        // 随机异常码：命中 01/02/03/04/06 之一，且请求不应被正常处理
        slaveCfg.ExceptionInjectCode = -1;
        notices.Clear();
        slaveNotices.Clear();
        await master.ReadHoldingRegistersAsync(202, 1);
        await WaitHelper.AssertUntilAsync(() =>
            slaveNotices.Any(n => n.Contains("异常注入") && n.Contains("FC=0x03")),
            "随机异常码注入应产生注入日志");
        Assert.Contains(notices, n => n.Contains("从站异常响应"));
        Assert.DoesNotContain(notices, n => n.Contains("应答超时"));
    }

    [Fact]
    public async Task Slave_DropsResponse_MasterTimesOut()
    {
        int port = Iec104TestHarness.FreePort();
        var slaveCfg = TcpSlave(port);
        slaveCfg.DropResponsePercent = 100;
        using var slave = new ModbusTcpSlaveSession(slaveCfg);
        using var master = new ModbusTcpMasterSession(TcpMaster(port, readTimeoutMs: 250));
        var notices = new ConcurrentQueue<string>();
        var slaveNotices = new ConcurrentQueue<string>();
        master.Notification += (_, s) => notices.Enqueue(s);
        slave.Notification += (_, s) => slaveNotices.Enqueue(s);

        await slave.StartAsync();
        await master.StartAsync();
        await WaitHelper.AssertUntilAsync(() => master.State == LinkState.Online, "主站应连接成功");

        await master.ReadHoldingRegistersAsync(205, 1);
        await WaitHelper.AssertUntilAsync(() => notices.Any(n => n.Contains("应答超时")),
            "丢包注入后主站读请求应超时", 3000);
        Assert.Contains(slaveNotices, n => n.Contains("丢包注入"));
        Assert.Null(master.Points.FirstOrDefault(p => p.IoA == 205));
    }

    [Fact]
    public async Task Slave_RtuCorruptCrc_IsRejectedByMaster()
    {
        int port = Iec104TestHarness.FreePort();
        var slaveCfg = new ModbusConfig
        {
            Protocol = ProtocolKind.ModbusRtu,
            Role = StationRole.Slave,
            Transport = TransportMode.Tcp,
            LocalAddress = "127.0.0.1",
            Port = port,
            SlaveId = 1,
            SimEnabled = false,
            TickMs = 10000
        };
        var masterCfg = new ModbusConfig
        {
            Protocol = ProtocolKind.ModbusRtu,
            Role = StationRole.Master,
            Transport = TransportMode.Tcp,
            Host = "127.0.0.1",
            Port = port,
            SlaveId = 1,
            AutoPoll = false,
            AutoReconnect = false,
            ConnectTimeoutMs = 500,
            ReadTimeoutMs = 300,
            WriteTimeoutMs = 300,
            Retries = 0,
            WaitToRetryMs = 50
        };

        using var slave = new ModbusRtuSlaveSession(slaveCfg);
        using var master = new ModbusRtuMasterSession(masterCfg);
        var notices = new ConcurrentQueue<string>();
        master.Notification += (_, s) => notices.Enqueue(s);

        await slave.StartAsync();
        await master.StartAsync();
        await WaitHelper.AssertUntilAsync(() => master.State == LinkState.Online, "RTU 主站应连接成功");

        await master.ReadHoldingRegistersAsync(200, 1);
        await WaitHelper.AssertUntilAsync(() =>
            master.Points.FirstOrDefault(p => p.IoA == 200)?.Value == "25",
            "正常 RTU 帧应读取到 HR1=25");

        slaveCfg.CorruptRtuCrc = true;
        notices.Clear();
        await master.ReadHoldingRegistersAsync(205, 1);
        await WaitHelper.AssertUntilAsync(() =>
            notices.Any(n => n.Contains("Checksums failed") || n.Contains("校验") || n.Contains("失败")),
            "CRC 错误注入后主站应丢弃应答并报错/超时", 3000);
        Assert.Null(master.Points.FirstOrDefault(p => p.IoA == 205));
    }

    [Fact]
    public async Task Slave_IgnoreUnitId_AnswersAnyStation_AndFiltersWhenOff()
    {
        int port = Iec104TestHarness.FreePort();
        var slaveCfg = TcpSlave(port);
        slaveCfg.IgnoreUnitId = true;
        using var slave = new ModbusTcpSlaveSession(slaveCfg);
        using var masterOther = new ModbusTcpMasterSession(TcpMaster(port, slaveId: 9));
        var masterNotices = new ConcurrentQueue<string>();
        masterOther.Notification += (_, s) => masterNotices.Enqueue(s);

        await slave.StartAsync();
        await masterOther.StartAsync();
        await WaitHelper.AssertUntilAsync(() => masterOther.State == LinkState.Online, "主站应连接成功");

        await masterOther.ReadHoldingRegistersAsync(200, 1);
        await WaitHelper.AssertUntilAsync(() =>
            masterOther.Points.FirstOrDefault(p => p.IoA == 200)?.Value == "25",
            "忽略站号开启后，站号 9 的请求也应按本站点表应答");

        // 关闭忽略站号：非本站站号不应答
        slaveCfg.IgnoreUnitId = false;
        masterNotices.Clear();
        await masterOther.ReadHoldingRegistersAsync(205, 1);
        await WaitHelper.AssertUntilAsync(() =>
            masterNotices.Any(n => n.Contains("应答超时")),
            "关闭忽略站号后非本站站号请求应无应答", 3000);
    }

    [Fact]
    public async Task Slave_MultiUnit_HasIndependentPointTables()
    {
        int port = Iec104TestHarness.FreePort();
        var slaveCfg = TcpSlave(port);
        slaveCfg.MultiUnitEnabled = true;
        slaveCfg.MultiUnitList = "1, 2";
        using var slave = new ModbusTcpSlaveSession(slaveCfg);
        using var master1 = new ModbusTcpMasterSession(TcpMaster(port, slaveId: 1));
        using var master2 = new ModbusTcpMasterSession(TcpMaster(port, slaveId: 2));

        Assert.Equal(new[] { 1, 2 }, slave.Units);
        await slave.StartAsync();
        await master1.StartAsync();
        await master2.StartAsync();
        await WaitHelper.AssertUntilAsync(() =>
            master1.State == LinkState.Online && master2.State == LinkState.Online, "两个主站均应连接成功");

        // 站号 2 点位表独立设置，默认点位自动播种
        Assert.True(slave.SetActiveUnit(2));
        Assert.Equal(2, slave.ActiveUnit);
        ((ISlaveSession)slave).SetPointValue(200, "222");
        Assert.True(slave.SetActiveUnit(1));
        ((ISlaveSession)slave).SetPointValue(200, "111");

        await master1.ReadHoldingRegistersAsync(200, 1);
        await master2.ReadHoldingRegistersAsync(201, 1);
        await master2.ReadHoldingRegistersAsync(200, 1);
        await WaitHelper.AssertUntilAsync(() =>
            master1.Points.FirstOrDefault(p => p.IoA == 200)?.Value == "111" &&
            master2.Points.FirstOrDefault(p => p.IoA == 200)?.Value == "222" &&
            master2.Points.FirstOrDefault(p => p.IoA == 201)?.Value == "125",
            "站号 1/2 应各自读取到独立点表（站号 2 默认点位自动初始化）");

        // 主站 2 写入只影响站号 2 的点表
        await master2.WriteSingleRegisterAsync(200, 333);
        await WaitHelper.AssertUntilAsync(() =>
        {
            slave.SetActiveUnit(2);
            return slave.Points.FirstOrDefault(p => p.IoA == 200)?.Value == "333";
        }, "主站 2 写入应更新站号 2 点表");
        slave.SetActiveUnit(1);
        Assert.Equal("111", slave.Points.FirstOrDefault(p => p.IoA == 200)?.Value);
    }

    [Fact]
    public async Task Slave_DeviceIdentification_Fc43_ReturnsConfiguredObjects()
    {
        int port = Iec104TestHarness.FreePort();
        var slaveCfg = TcpSlave(port);
        slaveCfg.DeviceVendorName = "ACME";
        slaveCfg.DeviceProductCode = "M-100";
        slaveCfg.DeviceRevision = "2.3";
        using var slave = new ModbusTcpSlaveSession(slaveCfg);
        using var master = new ModbusTcpMasterSession(TcpMaster(port));
        var notices = new ConcurrentQueue<string>();
        master.Notification += (_, s) => notices.Enqueue(s);

        await slave.StartAsync();
        await master.StartAsync();
        await WaitHelper.AssertUntilAsync(() => master.State == LinkState.Online, "主站应连接成功");

        var objects = await master.ReadDeviceIdentificationAsync();
        Assert.Equal("ACME", objects[0x00]);
        Assert.Equal("M-100", objects[0x01]);
        Assert.Equal("2.3", objects[0x02]);
        Assert.Contains(notices, n => n.Contains("43 读设备标识 成功") && n.Contains("厂商名称=ACME"));

        var regular = await master.ReadDeviceIdentificationAsync(2);
        Assert.Equal(7, regular.Count);
        Assert.Contains("things-simulator", regular[0x03]);
        Assert.Equal("ThingsSimulator Modbus Simulator", regular[0x04]);
        Assert.True(regular.ContainsKey(0x06));
    }

    [Fact]
    public void SerialHelpers_ComputeFrameSilenceAndParseHandshake()
    {
        var cfg = new ModbusConfig { BaudRate = 9600, DataBits = 8, Parity = "None", StopBits = 1 };
        Assert.Equal(3.6458, RtuLink.FrameSilenceMs(cfg), 3);

        cfg.BaudRate = 19200;
        Assert.Equal(1.8229, RtuLink.FrameSilenceMs(cfg), 3);

        cfg.BaudRate = 115200;
        Assert.Equal(1.75, RtuLink.FrameSilenceMs(cfg), 3);   // 规范兜底 1.75ms

        cfg = new ModbusConfig { BaudRate = 9600, DataBits = 8, Parity = "Even", StopBits = 2 };
        Assert.Equal(4.375, RtuLink.FrameSilenceMs(cfg), 3);  // 1+8+1+2=12 位

        Assert.Equal(Handshake.None, RtuLink.ParseHandshake("None"));
        Assert.Equal(Handshake.XOnXOff, RtuLink.ParseHandshake("XOnXOff"));
        Assert.Equal(Handshake.RequestToSend, RtuLink.ParseHandshake("RequestToSend"));
        Assert.NotNull(RtuLink.GetPortNames());
    }

    [Fact]
    public void Csv_RoundTrip_WithQuotesAndOneBasedAddresses()
    {
        var points = new List<PointItem>
        {
            new() { IoA = 0, Name = "线圈,带逗号", Value = "合", Kind = PointKind.Boolean, AutoChange = true, PeriodMs = 1500 },
            new() { IoA = 100, Name = "离散\"引号\"", Value = "分", Kind = PointKind.Double },
            new() { IoA = 200, Name = "保持寄存器", Value = "123", Kind = PointKind.Scaled, PeriodMs = 3000 },
            new() { IoA = 300, Name = "输入寄存器", Value = "10", Kind = PointKind.IntegratedTotal }
        };

        string csv = ModbusPointCsv.Export(points);
        Assert.True(ModbusPointCsv.TryParse(csv, oneBased: false, out var parsed, out var error), error);
        Assert.Equal(4, parsed.Count);
        Assert.Equal("线圈,带逗号", parsed[0].Name);
        Assert.Equal("离散\"引号\"", parsed[1].Name);
        Assert.True(parsed[0].AutoChange);
        Assert.Equal(1500, parsed[0].PeriodMs);
        Assert.Equal(PointKind.Scaled, parsed[2].Kind);
        Assert.Equal("123", parsed[2].Value);

        // 1-based：线圈 00001 → PDU 0；保持寄存器 40201 → PDU 200
        const string oneBased = "地址,名称,数据区,当前值\r\n" +
                                "1,Q1,线圈,合\r\n" +
                                "10101,DI1,离散输入,分\r\n" +
                                "40201,HR1,保持寄存器,55\r\n" +
                                "30301,IR1,输入寄存器,66\r\n";
        Assert.True(ModbusPointCsv.TryParse(oneBased, oneBased: true, out var ob, out error), error);
        Assert.Equal(new[] { 0, 100, 200, 300 }, ob.Select(p => p.IoA).ToArray());
        Assert.Equal(new[] { "合", "分", "55", "66" }, ob.Select(p => p.Value).ToArray());

        // 错误定位到行号与跨区错误
        Assert.False(ModbusPointCsv.TryParse("地址,名称,数据区,当前值\r\n10001,A,保持寄存器,1\r\n", true, out _, out var cross));
        Assert.Contains("属于离散输入", cross);
        Assert.False(ModbusPointCsv.TryParse("地址,名称,数据区,当前值\r\nabc,A,保持寄存器,1\r\n", false, out _, out var bad));
        Assert.Contains("第 2 行", bad);
    }
}
