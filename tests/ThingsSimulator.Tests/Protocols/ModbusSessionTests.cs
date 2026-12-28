using System.Collections.Concurrent;
using ThingsSimulator.Core.Models;
using ThingsSimulator.Protocols.Abstractions;
using ThingsSimulator.Protocols.Modbus;
using ThingsSimulator.Tests.Infrastructure;
using Xunit;

namespace ThingsSimulator.Tests.Protocols;

/// <summary>Modbus 会话级测试：超时/重试配置、四区独立轮询、批量写、异常 02、负数与断线重连。</summary>
public class ModbusSessionTests
{
    private static ModbusConfig TcpSlave(int port, bool undefined02 = false) => new()
    {
        Protocol = ProtocolKind.ModbusTcp,
        Role = StationRole.Slave,
        Transport = TransportMode.Tcp,
        LocalAddress = "127.0.0.1",
        Port = port,
        SlaveId = 1,
        SimEnabled = false,
        TickMs = 10000,
        UndefinedAddressException = undefined02
    };

    private static ModbusConfig TcpMaster(int port, bool autoPoll = false,
        int pollIntervalMs = 80, bool autoReconnect = true) => new()
    {
        Protocol = ProtocolKind.ModbusTcp,
        Role = StationRole.Master,
        Transport = TransportMode.Tcp,
        Host = "127.0.0.1",
        Port = port,
        SlaveId = 1,
        AutoPoll = autoPoll,
        PollIntervalMs = pollIntervalMs,
        AutoReconnect = autoReconnect,
        ConnectTimeoutMs = 500,
        ReadTimeoutMs = 500,
        WriteTimeoutMs = 500,
        Retries = 0,
        WaitToRetryMs = 50,
        ReconnectDelayMs = 200,
        PollCoils = true,
        ReadStartAddress = 0,
        ReadQuantity = 8,
        PollDiscreteInputs = true,
        DiscreteStartAddress = 100,
        DiscreteQuantity = 4,
        PollHoldingRegisters = true,
        HoldingStartAddress = 200,
        HoldingQuantity = 4,
        PollInputRegisters = true,
        InputStartAddress = 300,
        InputQuantity = 2
    };

    [Fact]
    public void Config_ExposesTimeoutRetryAndFourPollAreas()
    {
        var cfg = new ModbusConfig();
        Assert.Equal(3000, cfg.ConnectTimeoutMs);
        Assert.Equal(3000, cfg.ReadTimeoutMs);
        Assert.Equal(3000, cfg.WriteTimeoutMs);
        Assert.Equal(1, cfg.Retries);
        Assert.Equal(150, cfg.WaitToRetryMs);
        Assert.Equal(3000, cfg.ReconnectDelayMs);
        Assert.True(cfg.AutoReconnect);
        Assert.Equal(8, cfg.ReadQuantity);
        Assert.Equal(100, cfg.DiscreteStartAddress);
        Assert.Equal(200, cfg.HoldingStartAddress);
        Assert.Equal(300, cfg.InputStartAddress);
        Assert.False(cfg.UndefinedAddressException);
    }

    [Fact]
    public async Task AutoPoll_UsesConfiguredFourAreas_NoHardcodedAddressesOr8CoilCap()
    {
        int port = Iec104TestHarness.FreePort();
        var slaveCfg = TcpSlave(port);
        var masterCfg = TcpMaster(port, autoPoll: true);
        masterCfg.ReadStartAddress = 16;
        masterCfg.ReadQuantity = 12;          // 超过旧版 8 位截断
        masterCfg.DiscreteStartAddress = 114;
        masterCfg.DiscreteQuantity = 3;
        masterCfg.HoldingStartAddress = 215;
        masterCfg.HoldingQuantity = 2;
        masterCfg.InputStartAddress = 312;
        masterCfg.InputQuantity = 2;

        using var slave = new ModbusTcpSlaveSession(slaveCfg);
        using var master = new ModbusTcpMasterSession(masterCfg);
        slave.AddPoint(16, "C16", "合", PointKind.Boolean);
        slave.AddPoint(27, "C27", "合", PointKind.Boolean);
        slave.AddPoint(114, "DI114", "合", PointKind.Double);
        slave.AddPoint(215, "HR215", "77", PointKind.Scaled);
        slave.AddPoint(312, "IR312", "88", PointKind.IntegratedTotal);
        slave.AddPoint(200, "HR200", "777", PointKind.Scaled);   // 旧版写死轮询地址，若仍存在会被读到

        await slave.StartAsync();
        await master.StartAsync();
        await WaitHelper.AssertUntilAsync(() =>
            master.Points.Any(p => p.IoA == 16 && p.Value == "合") &&
            master.Points.Any(p => p.IoA == 27 && p.Value == "合") &&
            master.Points.Any(p => p.IoA == 114 && p.Value == "合") &&
            master.Points.Any(p => p.IoA == 215 && p.Value == "77") &&
            master.Points.Any(p => p.IoA == 312 && p.Value == "88"),
            "自动轮询应按四区独立配置读取，且线圈数量不应被截断为 8", 3000);

        Assert.NotEqual("777", master.Points.FirstOrDefault(p => p.IoA == 200)?.Value);
    }

    [Fact]
    public async Task BatchWrite15And16_AndUndefinedAddress02Switch()
    {
        int port = Iec104TestHarness.FreePort();
        var slaveCfg = TcpSlave(port);
        using var slave = new ModbusTcpSlaveSession(slaveCfg);
        using var master = new ModbusTcpMasterSession(TcpMaster(port));
        var notices = new ConcurrentQueue<string>();
        master.Notification += (_, s) => notices.Enqueue(s);

        await slave.StartAsync();
        await master.StartAsync();
        await WaitHelper.AssertUntilAsync(() => master.State == LinkState.Online, "主站应连接成功");

        await master.WriteMultipleCoilsAsync(0, new[] { true, false, true });
        await WaitHelper.AssertUntilAsync(() =>
            slave.Points.FirstOrDefault(p => p.IoA == 0)?.Value == "合" &&
            slave.Points.FirstOrDefault(p => p.IoA == 1)?.Value == "分" &&
            slave.Points.FirstOrDefault(p => p.IoA == 2)?.Value == "合",
            "15 写多线圈应更新从站线圈");

        await master.WriteMultipleRegistersAsync(200, new[] { 11, 22, 33 });
        await WaitHelper.AssertUntilAsync(() =>
            slave.Points.FirstOrDefault(p => p.IoA == 200)?.Value == "11" &&
            slave.Points.FirstOrDefault(p => p.IoA == 201)?.Value == "22" &&
            slave.Points.FirstOrDefault(p => p.IoA == 202)?.Value == "33",
            "16 写多寄存器应更新从站保持寄存器");

        // 默认行为：读未定义地址返回 0；开启开关后应回标准异常 02
        await master.ReadHoldingRegistersAsync(999, 1);
        await WaitHelper.AssertUntilAsync(() =>
            master.Points.FirstOrDefault(p => p.IoA == 999)?.Value == "0",
            "默认未定义地址按 0 返回");

        slaveCfg.UndefinedAddressException = true;
        await master.ReadHoldingRegistersAsync(999, 1);
        await WaitHelper.AssertUntilAsync(() => notices.Any(n => n.Contains("02")),
            "开启开关后读未定义地址应返回非法数据地址 (02)");
    }

    [Fact]
    public async Task Slave_NegativeRegisterValue_TransmitsTwosComplement()
    {
        int port = Iec104TestHarness.FreePort();
        using var slave = new ModbusTcpSlaveSession(TcpSlave(port));
        using var master = new ModbusTcpMasterSession(TcpMaster(port));
        slave.AddPoint(205, "温度", "-25", PointKind.Scaled);

        await slave.StartAsync();
        await master.StartAsync();
        await WaitHelper.AssertUntilAsync(() => master.State == LinkState.Online, "主站应连接成功");

        await master.ReadHoldingRegistersAsync(205, 1);
        await WaitHelper.AssertUntilAsync(() =>
            master.Points.FirstOrDefault(p => p.IoA == 205)?.Value == unchecked((ushort)(-25)).ToString(),
            "负值 -25 应以 16 位补码 65511 读出");
    }

    [Fact]
    public async Task TcpMaster_ReconnectsAfterRuntimeDisconnect()
    {
        int port = Iec104TestHarness.FreePort();
        using var slave = new ModbusTcpSlaveSession(TcpSlave(port));
        using var master = new ModbusTcpMasterSession(TcpMaster(port, autoPoll: true, autoReconnect: true));

        await slave.StartAsync();
        await master.StartAsync();
        await WaitHelper.AssertUntilAsync(() => master.State == LinkState.Online, "主站应首次连接成功");

        await slave.StopAsync();
        await WaitHelper.AssertUntilAsync(() => master.State is LinkState.Starting or LinkState.Fault,
            "从站断开后主站应进入重连/故障态", 3000);

        ((ISlaveSession)slave).SetPointValue(200, "999");
        await slave.StartAsync();
        await WaitHelper.AssertUntilAsync(() =>
            master.State == LinkState.Online &&
            master.Points.FirstOrDefault(p => p.IoA == 200)?.Value == "999",
            "从站恢复后主站应自动重连并恢复轮询", 5000);
    }

    [Theory]
    [InlineData(ModbusByteOrder.ABCD)]
    [InlineData(ModbusByteOrder.CDAB)]
    [InlineData(ModbusByteOrder.BADC)]
    [InlineData(ModbusByteOrder.DCBA)]
    public async Task Float32_AllByteOrders_EndToEnd(string order)
    {
        int port = Iec104TestHarness.FreePort();
        var slaveCfg = TcpSlave(port);
        var masterCfg = TcpMaster(port);
        foreach (var cfg in new[] { slaveCfg, masterCfg })
        {
            cfg.DataType = ModbusDataType.Float32;
            cfg.ByteOrder = order;
        }

        using var slave = new ModbusTcpSlaveSession(slaveCfg);
        using var master = new ModbusTcpMasterSession(masterCfg);
        slave.AddPoint(200, "电压A", "220.5", PointKind.Scaled);

        await slave.StartAsync();
        await master.StartAsync();
        await WaitHelper.AssertUntilAsync(() => master.State == LinkState.Online, "主站应连接成功");

        await master.ReadHoldingRegistersAsync(200, 2);
        await WaitHelper.AssertUntilAsync(() =>
            master.Points.FirstOrDefault(p => p.IoA == 200)?.Value == "220.5",
            $"Float32/{order} 应正确解码为 220.5");
    }

    [Fact]
    public async Task Int16_Int32_UInt32_AndScaleOffset_EndToEnd()
    {
        int port = Iec104TestHarness.FreePort();
        var slaveCfg = TcpSlave(port);
        var masterCfg = TcpMaster(port);
        slaveCfg.DataType = ModbusDataType.Int16;
        masterCfg.DataType = ModbusDataType.Int16;

        using var slave = new ModbusTcpSlaveSession(slaveCfg);
        using var master = new ModbusTcpMasterSession(masterCfg);
        var notices = new ConcurrentQueue<string>();
        master.Notification += (_, s) => notices.Enqueue(s);
        slave.AddPoint(200, "温度", "-25", PointKind.Scaled);

        await slave.StartAsync();
        await master.StartAsync();
        await WaitHelper.AssertUntilAsync(() => master.State == LinkState.Online, "主站应连接成功");

        await master.ReadHoldingRegistersAsync(200, 1);
        await WaitHelper.AssertUntilAsync(() =>
            master.Points.FirstOrDefault(p => p.IoA == 200)?.Value == "-25",
            "Int16 应正确解码负值 -25");

        // 32 位有符号 + 倍率：工程值 170.5 = (原始整数 1705) * 0.1
        slaveCfg.DataType = ModbusDataType.Int32;
        slaveCfg.Scale = 0.1;
        slaveCfg.Offset = 0;
        slaveCfg.Decimals = 2;
        masterCfg.DataType = ModbusDataType.Int32;
        masterCfg.Scale = 0.1;
        masterCfg.Offset = 0;
        masterCfg.Decimals = 2;
        slave.AddPoint(202, "带倍率功率", "170.5", PointKind.Scaled);

        await master.ReadHoldingRegistersAsync(202, 2);
        await WaitHelper.AssertUntilAsync(() =>
            master.Points.FirstOrDefault(p => p.IoA == 202)?.Value == "170.5",
            "Int32 + Scale=0.1 应正确解码工程值 170.5");

        Assert.Contains(notices, n => n.Contains("Int32/ABCD 解码"));
    }

    [Fact]
    public async Task OneBasedReferenceAddress_AndTypedWrite_EndToEnd()
    {
        int port = Iec104TestHarness.FreePort();
        var slaveCfg = TcpSlave(port);
        var masterCfg = TcpMaster(port);
        foreach (var cfg in new[] { slaveCfg, masterCfg })
        {
            cfg.OneBasedAddress = true;
            cfg.DataType = ModbusDataType.Float32;
            cfg.ByteOrder = ModbusByteOrder.CDAB;
        }

        using var slave = new ModbusTcpSlaveSession(slaveCfg);
        using var master = new ModbusTcpMasterSession(masterCfg);
        var notices = new ConcurrentQueue<string>();
        master.Notification += (_, s) => notices.Enqueue(s);
        slave.AddPoint(0, "线圈00001", "合", PointKind.Boolean);
        slave.AddPoint(100, "离散10101", "合", PointKind.Double);
        slave.AddPoint(300, "输入30301", "55", PointKind.IntegratedTotal);
        slave.AddPoint(200, "电压40201", "220.5", PointKind.Scaled);

        await slave.StartAsync();
        await master.StartAsync();
        await WaitHelper.AssertUntilAsync(() => master.State == LinkState.Online, "主站应连接成功");

        await master.ReadCoilsAsync(1, 1);
        await master.ReadDiscreteInputsAsync(10101, 1);
        await master.ReadInputRegistersAsync(30301, 2);
        await master.ReadHoldingRegistersAsync(40201, 2);
        await WaitHelper.AssertUntilAsync(() =>
            master.Points.FirstOrDefault(p => p.IoA == 0)?.Value == "合" &&
            master.Points.FirstOrDefault(p => p.IoA == 100)?.Value == "合" &&
            master.Points.FirstOrDefault(p => p.IoA == 300)?.Value == "55" &&
            master.Points.FirstOrDefault(p => p.IoA == 200)?.Value == "220.5",
            "1-based 参考地址应按功能区映射到正确的 PDU 地址");

        await master.WriteTypedValueAsync(40201, "123.45");
        await WaitHelper.AssertUntilAsync(() =>
            slave.Points.FirstOrDefault(p => p.IoA == 200)?.Value == "123.45",
            "Float32/CDAB 工程值写入应更新从站点位");

        await master.ReadHoldingRegistersAsync(30001, 1);
        await WaitHelper.AssertUntilAsync(() => notices.Any(n => n.Contains("地址换算失败") && n.Contains("保持寄存器(4x)")),
            "功能区不匹配的 1-based 地址应给出明确提示");
    }
}
