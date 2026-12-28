# 组件说明

> 本文描述 ThingsSimulator 的分层结构、各程序集职责、依赖关系与扩展方式。
> 许可证与第三方声明见根目录 `LICENSE` 与 `THIRD-PARTY-NOTICES.md`。

## 1. 项目概览

ThingsSimulator 是一个面向工业物联网的**协议主从模拟器**。它把「主站」和「从站」拆成两个独立界面，
在同一台机器上即可完成点表配置 → 链路建立 → 报文收发 → 时序验证的完整闭环，不需要任何真实设备。

当前覆盖：

| 协议族 | 传输方式 | 角色 | 界面数 |
| --- | --- | --- | --- |
| IEC 60870-5-104 | TCP（RFC 1006 / 端口 2404） | 主站 / 从站 | 2 |
| IEC 60870-5-101 | 串口 / TCP | 主站 / 从站 | 2 |
| IEC 60870-5-102 | 串口 / TCP（端口 10200）· FT1.2 电能累计量 | 主站 / 从站 | 2 |
| IEC 60870-5-103 | 串口 / TCP（端口 10300）· FUN/INF 继电保护接口 | 主站 / 从站 | 2 |
| DL/T 719-2000 | 串口 / TCP（端口 7190）· 独立 FT1.2 累计量栈 | 主站 / 从站 | 2 |
| DL/T 667-1999 | 串口 / TCP（端口 6670）· 独立 FUN/INF 保护栈 | 主站 / 从站 | 2 |
| DL/T 698.45 | TCP（端口 6980）· OAD 面向对象数据交换 | 主站 / 从站 | 2 |
| Modbus | TCP（MBAP）、RTU（CRC16） | 主站 / 从站 | 4 |
| 裸串口 | UART 文本帧 | 主站 / 从站 | 2 |
| DL/T645-2007 | 串口（2400bps 8E1）/ TCP 虚拟串口 | 主站 / 从站 | 2 |

合计 **10 个协议族、22 个独立页面**。点表按协议常用业务区分：104/101 用 31 点变电站表，102/719 用 8 点电能累计量表，103/667 用 20 点 FUN/INF 保护测控表，698 用 OI 对象表（电能/电压/电流/功率/对时），645/Modbus/裸串口使用各自专属点位。

## 2. 技术栈

| 层 | 选型 | 版本 |
| --- | --- | --- |
| 运行时 | .NET | 10.0（SDK 11.x 可编译） |
| 桌面框架 | Avalonia UI | 12.1.6 |
| 视觉主题 | Material.Avalonia + 自研 `Theme.axaml` | 3.21.0 |
| MVVM | CommunityToolkit.Mvvm（源生成） | 8.4.2 |
| 依赖注入 | Microsoft.Extensions.DependencyInjection | 11.0.0 |
| IEC 60870-5-101/102/103/104 | 自研（IecSpec / Iec102Spec / Iec103Spec / Iec104Link / Iec101Link / IecFt12Link） | - |
| DL/T 645-2007 / 719-2000 / 667-1999 | 自研（Dlt645Framing / Dlt719Spec / Dlt667Spec / DltFt12SessionBase） | - |
| Modbus TCP/RTU | NModbus | 3.0.83 |
| 串口 | System.IO.Ports | 10.0.0 |
| 发布形态 | NativeAOT（`win-x64`，非单文件） | — |

## 3. 分层架构

```
┌──────────────────────────────────────────────────────────────┐
│ ThingsSimulator.App        进程入口 / DI / 插件注册 / 主题装载 │
└───────────────┬──────────────────────────────────────────────┘
                │ 引用
┌───────────────▼──────────────────────────────────────────────┐
│ ThingsSimulator.UI        主窗口 · 标签页 · 20 套主从界面      │
│                            ViewModel ↔ View（编译绑定）        │
└───────────────┬──────────────────────────────────────────────┘
                │ 只依赖抽象，不感知具体协议
┌───────────────▼──────────────────────────────────────────────┐
│ ThingsSimulator.Protocols.Abstractions                       │
│   IProtocolPlugin / IProtocolSession / IMasterSession ...     │
└───────┬───────────────┬───────────────┬──────────────────────┘
        │               │               │
┌───────▼──────┐ ┌──────▼───────┐ ┌─────▼────────┐ ┌─────▼────────┐
│ Protocols.   │ │ Protocols.   │ │ Protocols.   │ │ Protocols.   │
│ IEC60870     │ │ Dlt          │ │ Modbus       │ │ RawSerial    │
│ 101/102/103/ │ │ 645/719/667  │ │ (NModbus)    │ │ (SerialPort) │
│ 104 (自研)   │ │ (全自研)     │ │              │ │              │
└───────┬──────┘ └──────┬───────┘ └─────┬────────┘ └─────┬────────┘
        └───────────────┴───────────────┴────────────────┘
                        │
┌───────────────────────▼──────────────────────────────────────┐
│ ThingsSimulator.Core   领域模型 · 默认点表工厂（无第三方依赖） │
└──────────────────────────────────────────────────────────────┘
```

依赖方向单向向下：`Core` 不引用任何上层，`Abstractions` 只引用 `Core`。四个协议实现中，
`Dlt` 复用 `IEC60870` 的 FT1.2 / TCP / 时间编码工具，但 719、667 的 ASDU、配置、会话、插件和界面均独立；
`Modbus`、`RawSerial` 与它们彼此不可见。`UI` 通过抽象与 `ViewModelFactory` 拿到具体会话，
`App` 负责把协议实现「接线」进来。

## 4. 组件逐个说明

### 4.1 ThingsSimulator.Core

领域模型与静态数据，**零第三方依赖**，可被任何层安全引用。

| 文件 | 关键内容 |
| --- | --- |
| `Models/AppModels.cs` | `ProtocolKind`（104/101/102/103/719/667/645/ModbusTcp/ModbusRtu/RawSerial）、`StationRole`、`LinkState`、`PointKind`（布尔/双点/归一化/标度化/浮点/累计量）、`SessionConfig` 及其子类 `Iec60870Config` / `Iec102Config` / `Iec103Config` / `Dlt719Config` / `Dlt667Config` / `Dlt645Config` / `ModbusConfig` / `RawSerialConfig`、`PointItem`、`FrameLog`、`CommandReceived` |
| `Services/PointTableFactory.cs` | `CreateDefault()` 为 104/101 的 31 点变电站表（IOA 1–100 开关量、101–200 双点、1001+ 测量值、3001+ 浮点、4001+ 电度）；`CreateEnergyTotals()` 为 102/719 的 8 点累计量表；`CreateProtection(makeIoa)` 为 103/667 的 20 点 FUN/INF 保护测控表 |

### 4.2 ThingsSimulator.Protocols.Abstractions

协议插件契约。**新增一种协议只需让实现类满足这里的两三个接口。**

| 类型 | 职责 |
| --- | --- |
| `IProtocolSession` | 会话统一契约：`StartAsync` / `StopAsync`、`State`、`Points`，以及 `StateChanged` / `PointChanged` / `PointRemoved` / `PointsCleared` / `FrameLogged` / `Notification` 六类事件 |
| `IMasterSession` | 主站能力：总召、读、单点/双点遥控、归一化/标度化/短浮点设点、电度召唤、时钟同步 |
| `ISlaveSession` | 从站能力：点位改值/翻转、增删点、清空，并对外抛 `CommandReceived` |
| `IProtocolPlugin` | 插件描述：名称、`Variants`（协议 × 角色）、`CreateDefaultConfig`、`CreateSession` |
| `ProtocolVariant` | 一条可打开的菜单项（如「IEC 60870-5-104 主站」），含 `Kind` / `Role` / 标题 / 副标题；图标由视图层按 `Kind + Role` 推导；标题统一显示完整协议名 |
| `ProtocolCatalog` | 静态插件目录，`App` 启动时 `Register(...)`，`UI` 读它生成左侧菜单与主页卡片 |

### 4.3 ThingsSimulator.Protocols.IEC60870

全自研 IEC 60870-5-101/102/103/104 栈：IecSpec（ASDU/COT/CP56Time2a）、Iec104Link（APCI I/S/U 帧与序号窗口）、Iec101Link（FT1.2 可变/固定帧）、Iec102Spec / Iec103Spec（电能累计量与继电保护 ASDU）、IecFt12Link（102/103 共用的 FT1.2 原始字节链路）。DL/T 719/667 不在此程序集中实现，仅复用这里的通用链路工具。不含任何第三方协议库。

| 文件 | 说明 |
| --- | --- |
| `Iec60870Plugin.cs` | `Iec104Plugin` / `Iec101Plugin` 各声明主/从两个变体并创建对应会话；共用默认配置与会话分发逻辑 |
| `Dlt698Plugin.cs` | 声明主/从两个变体；`Dlt698Framing` 按 DL/T 698.45-2017 标准帧 `68 L C A(SA描述符+压缩BCD SA+CA) HCS APDU FCS 16` 编解码（HCS=L+C+A、FCS=L+C+A+HCS+APDU 的 CRC-16/X-25，控制域 SC 扰码 +33H，APDU 双层 CHOICE `服务 01 PIID OAD ...` 与末尾可选域 `00`，标准表 34 DAR、附录 E 9 个标准 OI、大端 A-XDR 与 `1C` date_time_s，链路管理 LINK-Request/Response），`Dlt698SessionBase` 管理点表与帧日志；主站支持 PIID/服务/OAD 匹配与指数退避重连，从站按 (CA, PIID, 服务, OAD, DATA) 做 5 s 去重缓存 |
| `Iec102103Plugin.cs` | 声明 IEC 102 与 IEC 103 各主/从共 4 个变体；DL/T 719/667 在 `Protocols.Dlt` 中独立声明 |
| `IecSessionBase.cs` | 101/104 公共部分：点表快照、事件转发、报文日志、状态机、通知文案 |
| `Ft12SessionBase.cs` | 102/103 公共部分：FT1.2 链路建立、点表快照、日志转发；按配置类型分发专用默认点表（102 累计量 / 103 FUN/INF 保护测控） |
| `Iec104MasterSession.cs` / `Iec104SlaveSession.cs` | TCP 主站（主动连接、周期总召）/ 从站（监听、应答） |
| `Iec101MasterSession.cs` / `Iec101SlaveSession.cs` | 串口或 TCP 承载的 101 平衡/非平衡链路 |
| `Iec102MasterSession.cs` / `Iec102SlaveSession.cs` | 102 电能累计量召唤（C_CI_NA_2）/ 电表累计量应答（M_IT_TA_2 + CP40） |
| `Iec103MasterSession.cs` / `Iec103SlaveSession.cs` | 103 总查询（C_IGI_NA_3）/ 保护装置 FUN/INF 遥信遥测与通用命令 |
| `IecSpec.cs` / `IecAsduCodec.cs` | 101/104 ASDU 类型解析与报文区可读描述 |
| `Iec102Spec.cs` / `Iec103Spec.cs` | 102/103 ASDU 编解码、BCR 累计量、CP40 时标、FUN/INF 映射 |

> 该程序集为全自研实现，可整体以 MIT 分发。

### 4.4 ThingsSimulator.Protocols.Modbus

基于 **NModbus** 的 TCP / RTU 主从实现，并自建了一层帧旁路，用于**显示真实 HEX 报文**。

| 文件 | 说明 |
| --- | --- |
| `ModbusPlugin.cs` | 4 个变体（TCP/RTU × 主/从），共用同一套界面 |
| `ModbusSessionBase.cs` | 公共基类：点位模型映射（线圈 / 离散输入 / 保持寄存器 / 输入寄存器）、写非法地址抛 `0x02`；读非法地址由 `UndefinedAddressException` 决定返回 0 或 `0x02`；寄存器数据区按 `ModbusCodec` 成组编解码工程值 |
| `ModbusCodec.cs` | 数据解释层：UInt16/Int16/UInt32/Int32/Float32 数据类型与寄存器跨度、ABCD/CDAB/BADC/DCBA 字节序、工程量换算（`工程值 = 原始值 × Scale + Offset`）、0/1-based 参考地址解析（00001/10001/30001/40001 及短写 4001，含跨区误填校验） |
| `ModbusMasterSessionBase.cs` | 主站侧轮询与功能码下发（01/02/03/04 读、05/06/15/16 写、按类型编码的工程值写入、FC43/0x2B 读设备标识 `ReadDeviceIdentificationAsync`）；`ApplyMasterOptions` 按配置应用连接/读写超时与重试参数；四区独立轮询地址与数量；`IModbusMasterSession` 定义 UI 可调用的命令集 |
| `ModbusSlaveSessionBase.cs` | 从站侧 `IModbusSlave.ApplyRequest` 驱动，把请求落到 `ISlaveDataStore`；支持异常码注入（指定/随机，按概率）、丢包（只丢应答不取消写入）、忽略站号（回显请求站号，0 广播不回包）与多站号独立点表 |
| `ModbusUnits.cs` | 站号列表解析与归一化（逗号分隔 1~247，最多 8 个，未含主站号时自动补入） |
| `ModbusPointCsv.cs` | Modbus 点表 CSV 导出与容错导入（地址/名称/数据区/当前值/自动变化/周期，1-based 参考地址与跨区校验，报错定位到行号） |
| `ModbusDeviceId.cs` | FC43 设备标识对象名映射（0x00 厂商名称 / 0x01 产品代码 / 0x02 版本） |
| `ModbusTcpMasterSession.cs` / `ModbusTcpSlaveSession.cs` | MBAP 头封装、监听端口、连接管理；TCP 主站支持连接超时、按 `ReconnectDelayMs` 在首次及运行中断线后自动重连 |
| `ModbusRtuMasterSession.cs` / `ModbusRtuSlaveSession.cs` | CRC16 组帧、串口收发；RTU 主站同样支持运行中断线自动重连；从站支持应答 CRC 错误注入（翻转校验字节） |
| `RtuTransport.cs` | 串口打开/关闭/参数应用、串口枚举与流控（None/XOnXOff/RequestToSend、RTS/DTR）、连接超时、按波特率计算的 3.5 字符静默判帧，RTU 与裸串口共用同一套串口模型 |
| `ModbusFraming.cs` | MBAP / RTU 组帧、CRC16 计算、异常 PDU、`TryResponseLength`（按功能码推算应答长度） |
| `NModbusSupport.cs` | 共享 `ModbusFactory`、静默 `IModbusLogger`、`SimulatorDataStore`，以及核心的 `FrameLoggingStream` —— 包装 `NetworkStream` / `SerialPort.BaseStream`，按帧长切分后旁路到报文监视区 |

### 4.5 ThingsSimulator.Protocols.RawSerial

不解析协议的裸串口通道，用于把任意设备/脚本接进来做链路对照。

| 文件 | 说明 |
| --- | --- |
| `RawSerialPlugin.cs` | 主/从两个变体 |
| `SerialSessionBase.cs` | 串口参数、收发循环、HEX / 文本双视图、`FrameLog` 上报 |
| `RawSerialMasterSession.cs` | 主动发送自定义帧，支持定时发送 |
| `RawSerialSlaveSession.cs` | 回显或按规则自动应答 |

### 4.6 ThingsSimulator.Protocols.Dlt

自行实现的 DL/T 协议族（645 / 719 / 667），与 IEC 60870 类库分开，无第三方协议库，可闭源商用：

| 文件 | 职责 |
| --- | --- |
| `Dlt645Framing.cs` | 帧格式 `FE… 68 A0…A5 68 C L DATA CS 16`；地址/数据 ±0x33、BCD 编解码、CS 累加和；DI ↔ `PointItem.IoA`（8 位十进制 BCD）；14 个常用数据标识库、功能码与异常状态字文案 |
| `Dlt645Link.cs` | TCP 虚拟串口 / 物理串口（默认 2400bps 8E1），FE 唤醒字节丢弃、按 68…16 与长度切帧、发前清空接收缓冲 |
| `Dlt645SessionBase.cs` | 点表（IoA 即 DI）、事件、帧日志、数值模拟 |
| `Dlt645MasterSession.cs` | 周期轮询；01/02 读数据、03 读地址、04 写数据、05 写地址、06 广播校时、0F 冻结；串行化收发避免应答串帧 |
| `Dlt645SlaveSession.cs` | 多功能电表应答与异常状态字（无此 DI / 长度错 / 未知命令），实现 `ISlaveSession` 供界面改值 |
| `Dlt719Spec.cs` | DL/T 719-2000 ASDU 编解码：Type/VSQ/COT/CA(2)/IOA(2)、BCR 累计量、品质位、CP40 时标与可读报文描述 |
| `Dlt667Spec.cs` | DL/T 667-1999 ASDU 编解码：Type/VSQ/COT/CA(1)/FUN/INF、IoA = FUN×256 + INF、测量值 I/II、带时标报文、通用命令 |
| `DltFt12SessionBase.cs` | 719/667 共用会话基类：点表快照、状态、事件、帧日志、FT1.2 链路建立；按配置类型分发专用点表（719 累计量 / 667 FUN/INF 保护测控）；复用 IEC60870 的链路工具，不复用其 ASDU 或会话 |
| `Dlt719MasterSession.cs` / `Dlt719SlaveSession.cs` | 719 累计量召唤 / 抄读与电表累计量应答，默认端口 7190 |
| `Dlt667MasterSession.cs` / `Dlt667SlaveSession.cs` | 667 总查询 / 对时 / 通用命令与保护装置 FUN/INF 上送，默认端口 6670 |
| `Dlt719Plugin.cs` | 声明 DL/T 719 与 DL/T 667 各主/从共 4 个独立变体、独立配置与会话工厂 |

### 4.7 ThingsSimulator.UI

全部界面与视图模型。**只依赖 `Abstractions`，通过 `ViewModelFactory` 获得具体会话。**

| 分组 | 文件 | 说明 |
| --- | --- | --- |
| 主窗口 | `Views/MainWindow.axaml(.cs)` | 66px 顶栏（品牌 / 协议胶囊 / 系统状态 / 本地时钟）、282px 左侧菜单（选中项贴边光条 + 辉光）、自绘标签栏、34px 状态栏、整窗点阵 + 双径向光晕 + 工作区环境光；代码后置负责秒级时钟与 DWM 深色标题栏（非 Windows 或调用失败自动跳过） |
| 应用图标 | `Assets/app.ico` + `Assets/app-icon.png` | 参照车辆网模拟器构图：深色圆角外框 + 品牌青 `#22D3EE` 圆角内块 + 白色「物」字；多尺寸 ICO（16–256），`ApplicationIcon` 设 exe 图标，`avares://` 设窗口图标，顶栏徽章复用同一字形 || 主题 | `Styles/Theme.axaml` | 视觉系统 v2。①令牌：`PanelSheen`（面板顶端 1px 冷光）、`PageHeadGradient`（页头左沿钢蓝光带）、`ElevGradient`、`TabActiveGradient`、`CardGradient`、`DotGridBrush`、`HatchBrush`、`HeroGradient`、`SignalBarGradient`；②自绘 `Button` 模板（8px 圆角 + inset 高光，accent 带外辉光、danger 走描边红）；③`card / panel / page-head / subcard / stat-card` 统一圆角 9–13 + 1px 描边 + 上沿高光；④表格 33px 行高、可见横纵分割线、隔行底色、hover/选中分层；⑤`sect-mark` 分区标记；⑥所有悬停/按下走 120–200ms `BrushTransition`，卡片另加 `TransformOperationsTransition` 微浮起 |
| 主页 | `Views/HomeView.axaml` + `ViewModels/HomeViewModel.cs` | Hero 区 + 4 张统计卡 + 链路拓扑 + 协议矩阵（8 张卡）+ 快速开始（20 入口）+ 使用提示；所有数据取自 `ProtocolCatalog`，与左侧菜单同源 |
| 标签体系 | `ViewModels/WorkspaceTabViewModel.cs`、`SessionTabViewModel.cs` | 标签基类（标题、`Variant`、强调色、`IsActive`）、会话标签（持有 `IProtocolSession` 并桥接事件）；标签图标复用 `ProtocolGlyph` |
| 主窗口 VM | `ViewModels/MainWindowViewModel.cs` | 菜单分组（IEC 按 101 → 102 → 103 → 104 合并为「IEC 60870-5」；DL/T 645/667/698/719 合并为「DL/T」，页面仍各自独立）、顶部「工具」分组下两个独立入口（`ParserEntry` 报文解析器、`SequenceEntry` 协议时序图，均全局单开一个标签）、按 `Variant` 去重的单开逻辑、标签选中/关闭、状态栏文案 |
| 报文解析器 | `Services/ProtocolFrameParser.cs` + `Services/ParserDiagram.cs` + `ViewModels/ParserViewModel.cs` + `Views/ParserView.axaml(.cs)` | 与通信会话解耦的独立工具页。输入 HEX/文本帧，按协议输出分层字段：104 的 I/S/U 与序号、FT1.2 的 C/A/FC 与校验、102/719 的 BCR+CP40、103/667 的 FUN/INF、645 的 DI/BCD、698 的 OAD/OI/PI/索引与对象值、Modbus 的 MBAP/CRC/功能码/寄存器、裸串口的文本与分隔符。`ParserDiagram` 把字段列表还原为「上·帧头块 → 中·ASDU/PDU 块 → 下·字段/值/含义明细表」三层，界面用箭头串起；字段明细表含「字段 / 原始 / 值 / 含义」四列，原始列显示该字段在帧中的真实字节 HEX；内置示例一键载入，页面顶部协议下拉框可切换 11 种协议 |
| 协议时序图 | `Services/ParserSequenceDiagram.cs` + `ViewModels/SequenceViewModel.cs` + `Views/SequenceView.axaml(.cs)` | 「工具」分组下独立入口，不再嵌在报文解析器中。按协议生成主站/从站生命线、阶段条与逐阶段报文：101/102/103/645/667/719 按用户提供的参考图逐阶段复刻（101 为 5 段 17 步，含链路初始化、总召唤、时钟同步、正常轮询、ACD 突发；102 为 3 段 12 步，含链路初始化、读电能累计量、链路维持；103 为 4 段 15 步，含链路初始化、总召唤、时钟同步/轮询、ACD 突发；645 为 4 段 7 步，含唤醒前导符、读数据、连续抄读、异常与重试；667 为 4 段 17 步，含链路初始化、总召唤、正常轮询+ACD、链路维持；719 为 3 段 12 步，含链路初始化、读取电能量累计量、链路维持），104 为 4 段 18 步（TCP/STARTDT 握手、总召唤、突发上送与链路测试、停止与断开），698 为 4 段 9 步（TCP 连接与心跳、读对象、写对象、对时与事件上报），Modbus TCP/RTU 与裸串口仍给出典型请求/应答/确认流程。阶段报文保留参考图里的示意写法（xx / CS / 时标占位），并按协议设置角色名（如 103 为「控制系统 / 继电保护设备」）。页面内可切换全部 11 种协议；解析器的 `ParserResult.SequenceDiagram` 仍可单独复用，用于把某帧定位到时序步骤。界面优化：报文框中英文混排不再显示方块，阶段条与步骤间距加大，方向箭头按主/从站着色，BoxShadow 使用合法零阴影写法避免设计器 FormatException |
| 作品集截图 | 作品集 `assets/things/`（01–38） | 38 张窗口级截图，统一 1516×979，仅含应用本体：主页、22 个主从会话页、101/104/698 解析器、11 协议时序图、实时曲线；文件名按展示顺序编号，页面 gallery 逐张引用 |
| 会话标签 | `ViewModels/SessionTabViewModel.cs` | 会话生命周期、点表与报文事件桥接、页内「运行监视 / 实时曲线」切换、启动前把界面参数写回会话配置 |
| 主从基类 | `ViewModels/MasterViewModelBase.cs`、`SlaveViewModelBase.cs` | 点位集合与报文集合的线程安全同步、命令可用性、连接参数双向绑定；`SessionTabViewModel` 暴露 `HasFrames` / `HasEvents`，供报文与事件区在无数据时显示占位提示（避免大片空黑区） |
| 具体页面 | `Iec104Master/Slave`、`Iec101Master/Slave`、`Iec102Master/Slave`、`Iec103Master/Slave`、`Dlt719Master/Slave`、`Dlt667Master/Slave`、`Dlt645Master/Slave`、`Dlt698Master/Slave`、`ModbusMaster/Slave`、`RawSerialMaster/Slave`（各一套 `.axaml` + VM） | 统一「页头卡 + 参数卡 + 主表 + 报文区」骨架，22 个页面各自独立；DL/T 719/667 不与 IEC 102/103 共用界面 |
| 协议图标 | `Controls/ProtocolGlyph.cs` | 按 `ProtocolVariant` 在 24×24 网格上用 `DrawingContext` 画圆/线/圆角矩形，22 个协议变体各有独立图形（拓扑、机架、插头、水晶头、芯片、总线、终端、方波、累计量仓、保护机箱…）；不依赖图标字体或几何字符串，AOT 裁剪无反射风险 |
| 实时曲线 | `Views/TrendView.axaml(.cs)` + `ViewModels/TrendViewModel.cs` | 主站页内「运行监视 / 实时曲线」切换。`TrendViewModel` 每 500 ms 采样点表写入各点的环形缓冲（2400 样本/点）；`TrendView` 用 ScottPlot 5（`AvaPlot`）绘制，负责深色样式、曲线形态（模拟量走 `CubicSpline` 平滑；开关量按阶梯补点——每个采样点补一个同 X 的拐点，ScottPlot 5.1 无现成阶梯图元）、归一化/绝对值两套纵轴、横轴按真实时刻标注（从 1 s 到 1 h 的候选步长里取够用的最小整步长，刻度对齐整秒/整分，标签 `HH:mm:ss`），图例侧栏负责可见性与实时值 |
| 工厂 | `ViewModels/ViewModelFactory.cs` | `(ProtocolKind, StationRole) → ViewModel` 注册表，`App` 启动时填充 |

界面约定：全部启用编译绑定（`AvaloniaUseCompiledBindingsByDefault=true`），根节点与 `DataTemplate`
必须标注 `x:DataType`；`DataGridColumn` 与 `$parent[Window]` 场景使用 `{ReflectionBinding}`。

### 4.8 ThingsSimulator.App

可执行入口，只做「接线」不做业务。

| 文件 | 说明 |
| --- | --- |
| `Program.cs` | `ConfigureServices()`：注册 10 个协议插件（IEC104、IEC101、IEC102、IEC103、DL/T719、DL/T667、DL/T698.45、Modbus、RawSerial、DL/T645）→ `ProtocolCatalog.Register` → 逐条登记 `ViewModelFactory` → 注册 `MainWindowViewModel`；AOT 下保留 DI 描述符，避免裁剪 |
| `App.axaml` | 装载主题资源，并为 19 个视图模型类型登记 `DataTemplate`（主页 + 18 类页面，Modbus TCP/RTU 复用） |
| `app.manifest` | Windows 清单（DPI 感知、Win10/11 兼容声明） |
| `ThingsSimulator.App.csproj` | Release 下 `PublishAot=true`、`TrimMode=full`、`IlcOptimizationPreference=Speed`、7 个 `TrimmerRootAssembly`、`RuntimeIdentifier=win-x64` |

### 4.9 构建工具

| 文件 | 说明 |
| --- | --- |
| `tools/publish-aot.ps1` | AOT 发布脚本（兼容 Windows PowerShell 5.1 与 PowerShell 7）。自动探测本机 MSVC / Windows SDK 工具链；若缺 `link.exe` 会自动从微软官方下载 26 MB MSVC 14.44 工具链缓存到 `%LOCALAPPDATA%`，若缺 Windows SDK 则回退使用 NuGet 的 `Microsoft.Windows.SDK.CPP.x64` + MSVC `lib/onecore/x64`，并注入 `LIB` 与 `IlcUseEnvironmentalTools` / `CppLinker` / `CppLibCreator` 参数 |
| `ThingsSimulator.slnx` | 新版解决方案文件（XML 格式），聚合 8 个项目 |

## 5. 插件注册的三处改动点

新增协议时**至少动这三处**（插件契约层），另外还要同步 `Program.cs` 的页面工厂、`App.axaml` 的 `DataTemplate`、菜单/主页/图标的族名映射，以及验证工装的计数断言：

1. `Program.cs` → 把新插件加入 `IProtocolPlugin[] plugins`；
2. `Program.cs` → 为每个 `(Kind, Role)` 调用 `ViewModelFactory.Register(...)`；
3. `App.axaml` → 为新视图模型加一行 `DataTemplate`（另外在 `.slnx` 里登记新项目）。

`ProtocolCatalog` 会把它自动带进左侧菜单、主页统计卡、协议矩阵与快速开始。

## 6. 运行时数据流

```
Session.StartAsync()
   ├─ 链路建立 → StateChanged(Connected)  → 页头状态灯 / 状态栏
   ├─ 收到帧    → FrameLoggingStream 切帧 → FrameLogged → 报文区（HEX + 解析）
   └─ 值变化    → PointChanged(PointItem) → 点位表对应行刷新（IOA 匹配）

UI 侧
   ├─ 主站按钮 → IMasterSession.Send*Async() → 协议栈编码 → 链路
   └─ 从站改值 → ISlaveSession.SetPointValue() → 点表 → 应答时上送
```

线程模型：协议线程只负责抛事件，`SessionTabViewModel` / `MasterViewModelBase` 统一
`Dispatcher.UIThread.Post` 回主线程更新集合，避免跨线程操作 `ObservableCollection`。

## 7. 目录结构

```
ThingsSimulator/
├─ ThingsSimulator.slnx
├─ src/
│  ├─ ThingsSimulator.App/                  入口 · DI · 插件注册 · 清单
│  ├─ ThingsSimulator.Core/                 模型 · 默认点表
│  ├─ ThingsSimulator.Protocols.Abstractions/ 协议契约
│  ├─ ThingsSimulator.Protocols.IEC60870/   101/102/103/104 主从（全自研栈）
│  ├─ ThingsSimulator.Protocols.Dlt/        645/719/667 主从（全自研栈）
│  ├─ ThingsSimulator.Protocols.Modbus/     TCP/RTU 主从（NModbus）
│  ├─ ThingsSimulator.Protocols.RawSerial/  裸串口主从
│  └─ ThingsSimulator.UI/                   主窗口 · 20 套页面 · 主题
├─ tools/publish-aot.ps1                    AOT 发布脚本
├─ docs/
│  ├─ COMPONENTS.md                         本文
│  └─ images/                               README 用截图
├─ LICENSE                                  MIT（仅覆盖原创代码）
└─ THIRD-PARTY-NOTICES.md                   第三方组件许可声明
```

## 8. 构建

```bash
# 调试构建
dotnet build ThingsSimulator.slnx -c Debug

# 运行
dotnet run --project src/ThingsSimulator.App

# AOT 发布（产物落在 publish/win-x64）
powershell -ExecutionPolicy Bypass -File tools\publish-aot.ps1
```

AOT 发布后的典型产物：`ThingsSimulator.exe`（约 26 MB）+ `libSkiaSharp.dll` +
`libHarfBuzzSharp.dll` + `av_libglesv2.dll`，合计约 44 MB，无需安装 .NET 运行时。
