# ThingsSimulator · 工业协议模拟器

> 主从双端，一屏联调。IEC 60870-5-101/102/103/104、DL/T 645/667/698.45/719、Modbus TCP/RTU、裸串口全内置，共 10 个协议族 / 11 种协议 / 22 个主从页面，全栈自研、MIT 许可，无需任何硬件即可在本机跑通完整链路。

基于 **.NET 10 + Avalonia 12** 的跨平台桌面应用，NativeAOT 发布，双击即用。

![主页](docs/images/home.png)

## 特性

- **主从分离**：每个协议的主站与从站都是独立页面，可同时打开、同屏对照
- **单开标签页**：同一菜单项只保留一个标签，重复点击只是激活已打开页面
- **真实报文**：报文监视区显示收发原始帧（HEX）与协议解析结果，不是模拟文本
- **报文解析器**：左侧菜单顶部「工具」分组下单一入口，页面内可切换全部 11 种协议（101/102/103/104、645/667/698/719、Modbus TCP/RTU、裸串口），粘贴 HEX 或文本即可逐层查看控制域、地址、功能码、点位值和校验结果，内置示例一键载入
- **协议时序图**：同在「工具」分组下的独立「时序图」入口，页面内可切换全部 11 种协议；101/102/103/645/667/719 均按配套参考图逐阶段生成（101：链路初始化→总召唤→时钟同步→正常轮询→突发；102：链路初始化→读电能累计量→链路维持；103：链路初始化→总召唤→时钟同步/轮询→ACD 突发；645：唤醒→读数据→连续抄读→异常重试；667：链路初始化→总召唤→正常轮询+ACD→链路维持；719：链路初始化→读取电能量累计量→链路维持；698：TCP 连接→链路心跳→读对象→写对象→对时与事件上报），104 展示 TCP/STARTDT 握手、总召唤、突发上送与链路测试、停止断开；黄色阶段条 + 主站/从站生命线 + 每阶段报文，看到每一步发什么、回什么
- **点表编辑**：按协议给出常用点位——104/101 为 31 点变电站遥信/遥测/遥控表，102/719 为 8 点电能累计量表，103/667 为 20 点 FUN/INF 保护测控表，698 为 12 个 OI 对象（电能/电压/电流/功率/功率因数/日期时间），645/Modbus/裸串口各有专属点位；从站均可增删改
- **实时曲线**：主站页头的「实时曲线」Tab 把点表全部点位画成随时间变化的曲线（模拟量平滑曲线、开关量阶梯），支持时间窗口、归一化、暂停、双击只看单条
- **完整命令集**：104/101 支持总召、单点/双点遥控、三类设点、电度召唤、时钟同步；102/719 各自支持电度总召与单表抄读；103/667 各自支持总查询、对时、带时标报文与通用命令；698 支持读取全部对象、读对象、写对象、系统对时（解析器与时序图另演示链路心跳、事件上报与异常应答）；Modbus 支持 FC01/02/03/04/05/06/15/16；645 支持 01 读数据 / 02 读后续 / 03 读地址 / 04 写数据 / 05 写地址 / 06 广播校时 / 0F 冻结
- **多标签并行**：22 个会话界面 + 报文解析器 + 协议时序图两个工具页随意组合，做对拷、跨协议对照、故障复现都方便
- **作品集截图**：线上作品集收录 56 张真实界面截图，统一 1516×979 窗口边界，覆盖 22 个主从会话页、101/104/698 报文解析、11 种协议时序图与实时曲线；左侧「工具」分组内两张卡片间距与协议菜单一致（[在线浏览](https://protocol-simulators.app.workbuddy.host/?sharecode=SNV3ZP2N42)）
- **统一视觉系统**：自绘按钮模板（渐变 + 内高光 + 主操作外辉光）、`sect-mark` 分区标记、表格隔行底色与可见分割线、120–200ms 悬停过渡、深色系统标题栏；报文/事件为空时给占位提示而不是大片空黑
- **免运行时部署**：协议图标由 `Controls/ProtocolGlyph` 自绘，应用图标为内置 `Assets/app.ico`（深色外框 + 品牌青圆角块 + 白色「物」字，与顶栏徽章同源），AOT 单目录发布，目标机无需安装 .NET 运行时

## 项目价值

ThingsSimulator 的价值在于把“工业协议学习、联调、演示、交付”压缩进一个零硬件依赖的桌面应用：无需真实设备和 .NET 运行时，双击即可跑通 IEC 60870-5-101/102/103/104、DL/T 645/667/698/719、Modbus TCP/RTU 与裸串口共 10 个协议族、11 种协议的主从链路；点表、参数、原始报文、逐字段解析和分阶段时序图同屏对照，初学者能直观看到“谁发起、谁应答、每一帧是什么”，工程师也能把现场难复现的帧级问题变成可粘贴、可定位的样例。配套入门手册、组件说明、56 张真实窗口截图与在线作品集，可直接用于课程实验、内部培训或项目汇报；协议栈全自研、MIT 许可、不含 GPL，NativeAOT 单目录发布目标机免运行时，插件架构让新增协议只需按约定接入几处代码，因此它既是一个开箱即用的学习/调试工具，也是一套可嵌入自有产品、可继续扩展的工程底座。

## 协议支持

共 **10 个协议族 / 11 种协议 / 22 个主从页面**（Modbus 分 TCP、RTU 两种）。

| 协议族 | 传输 | 角色 | 页面 |
| --- | --- | --- | --- |
| IEC 60870-5-101 | 串口 / TCP · FT1.2 | 主站 / 从站 | 2 |
| IEC 60870-5-102 | 串口 / TCP（端口 10200）· FT1.2 电能累计量 | 主站 / 从站 | 2 |
| IEC 60870-5-103 | 串口 / TCP（端口 10300）· FUN/INF 继电保护接口 | 主站 / 从站 | 2 |
| IEC 60870-5-104 | TCP（端口 2404）· APCI / ASDU | 主站 / 从站 | 2 |
| DL/T645-2007 | 串口（2400bps 8E1）/ TCP 虚拟串口 · DI 电能表 | 主站 / 从站 | 2 |
| DL/T 667-1999 | 串口 / TCP（端口 6670）· 独立 FUN/INF 保护栈 | 主站 / 从站 | 2 |
| DL/T 698.45 | TCP（端口 6980）· OAD 面向对象数据交换 | 主站 / 从站 | 2 |
| DL/T 719-2000 | 串口 / TCP（端口 7190）· 独立 FT1.2 累计量栈 | 主站 / 从站 | 2 |
| Modbus | TCP（MBAP）/ RTU（CRC16） | 主站 / 从站 | 4 |
| 裸串口 | UART 文本帧 | 主站 / 从站 | 2 |

### 界面预览

以下 **56 张真实截图** 全部取自本项目实际运行界面（统一 1516×979 窗口边界），按三款产品分组，覆盖主从会话、报文解析、时序图与实时曲线。

#### 一、ThingsSimulator · 工业协议（38 张）

| **主页** | **IEC 60870-5-101 主站** |
| --- | --- |
| ![](docs/images/things/01-home.png) | ![](docs/images/things/02-101-master.png) |

| **IEC 60870-5-101 从站** | **IEC 60870-5-102 主站** |
| --- | --- |
| ![](docs/images/things/03-101-slave.png) | ![](docs/images/things/04-102-master.png) |

| **IEC 60870-5-102 从站** | **IEC 60870-5-103 主站** |
| --- | --- |
| ![](docs/images/things/05-102-slave.png) | ![](docs/images/things/06-103-master.png) |

| **IEC 60870-5-103 从站** | **IEC 60870-5-104 主站** |
| --- | --- |
| ![](docs/images/things/07-103-slave.png) | ![](docs/images/things/08-104-master.png) |

| **IEC 60870-5-104 从站** | **DL/T645-2007 主站** |
| --- | --- |
| ![](docs/images/things/09-104-slave.png) | ![](docs/images/things/10-645-master.png) |

| **DL/T645-2007 从站** | **DL/T 667-1999 主站** |
| --- | --- |
| ![](docs/images/things/11-645-slave.png) | ![](docs/images/things/12-667-master.png) |

| **DL/T 667-1999 从站** | **DL/T 719-2000 主站** |
| --- | --- |
| ![](docs/images/things/13-667-slave.png) | ![](docs/images/things/14-719-master.png) |

| **DL/T 719-2000 从站** | **DL/T 698.45 主站** |
| --- | --- |
| ![](docs/images/things/15-719-slave.png) | ![](docs/images/things/16-698-master.png) |

| **DL/T 698.45 从站** | **Modbus TCP 主站** |
| --- | --- |
| ![](docs/images/things/17-698-slave.png) | ![](docs/images/things/18-modbustcp-master.png) |

| **Modbus TCP 从站** | **Modbus RTU 主站** |
| --- | --- |
| ![](docs/images/things/19-modbustcp-slave.png) | ![](docs/images/things/20-modbusrtu-master.png) |

| **Modbus RTU 从站** | **裸串口 主站** |
| --- | --- |
| ![](docs/images/things/21-modbusrtu-slave.png) | ![](docs/images/things/22-raw-master.png) |

| **裸串口 从站** | **报文解析器 · IEC 101** |
| --- | --- |
| ![](docs/images/things/23-raw-slave.png) | ![](docs/images/things/24-parser-101.png) |

| **报文解析器 · IEC 104** | **报文解析器 · DL/T 698.45** |
| --- | --- |
| ![](docs/images/things/25-parser-104.png) | ![](docs/images/things/26-parser-698.png) |

| **时序图 · IEC 101** | **时序图 · IEC 102** |
| --- | --- |
| ![](docs/images/things/27-sequence-101.png) | ![](docs/images/things/28-sequence-102.png) |

| **时序图 · IEC 103** | **时序图 · IEC 104** |
| --- | --- |
| ![](docs/images/things/29-sequence-103.png) | ![](docs/images/things/30-sequence-104.png) |

| **时序图 · DL/T645** | **时序图 · DL/T 667** |
| --- | --- |
| ![](docs/images/things/31-sequence-645.png) | ![](docs/images/things/32-sequence-667.png) |

| **时序图 · DL/T 719** | **时序图 · DL/T 698.45** |
| --- | --- |
| ![](docs/images/things/33-sequence-719.png) | ![](docs/images/things/34-sequence-698.png) |

| **时序图 · Modbus TCP** | **时序图 · Modbus RTU** |
| --- | --- |
| ![](docs/images/things/35-sequence-modbustcp.png) | ![](docs/images/things/36-sequence-modbusrtu.png) |

| **时序图 · 裸串口** | **主站实时曲线** |
| --- | --- |
| ![](docs/images/things/37-sequence-rawserial.png) | ![](docs/images/things/38-trend.png) |

#### 二、车联网协议模拟器（9 张）

| **主页** | **JT/T 808-2019 通信平台** |
| --- | --- |
| ![](docs/images/vehicles/01-home.png) | ![](docs/images/vehicles/02-jt808-2019-platform.png) |

| **GB/T 32960-2025 监控平台** | **JT/T 809-2019 数据转发平台** |
| --- | --- |
| ![](docs/images/vehicles/03-gb32960-2025-platform.png) | ![](docs/images/vehicles/04-jt809-2019-platform.png) |

| **JT/T 1078-2016 视频平台** | **JT/T 808 实时曲线** |
| --- | --- |
| ![](docs/images/vehicles/05-jt1078-2016-platform.png) | ![](docs/images/vehicles/06-jt808-trend.png) |

| **JT/T 808 轨迹地图** | **JT/T 1078 多媒体** |
| --- | --- |
| ![](docs/images/vehicles/07-jt808-map.png) | ![](docs/images/vehicles/08-jt1078-media.png) |

| **车联网报文解析器** |  |
| --- | --- |
| ![](docs/images/vehicles/09-frame-parser.png) |  |

#### 三、视联网仿真（9 张）

| **主页** | **GB/T 28181 网关** |
| --- | --- |
| ![](docs/images/vision/home.png) | ![](docs/images/vision/gateway-28181.png) |

| **域间电路** | **翡翠绿主题** |
| --- | --- |
| ![](docs/images/vision/domain-circuit.png) | ![](docs/images/vision/theme-emerald.png) |

| **曜石黑主题** | **钢灰主题** |
| --- | --- |
| ![](docs/images/vision/theme-obsidian.png) | ![](docs/images/vision/theme-steel.png) |

| **视频容灾** | **端到端仿真** |
| --- | --- |
| ![](docs/images/vision/video-dr.png) | ![](docs/images/vision/video-e2e.png) |

| **弱网仿真** |  |
| --- | --- |
| ![](docs/images/vision/video-weak.png) |  |

### 主站实时曲线

主站页面右上角的「运行监视 / 实时曲线」切换，曲线页把点表**全部点位**同时绘出：
模拟量用三次样条平滑过渡（`CubicSpline`，Tension 0.35），读数变化看起来是连续曲线；
开关量/双点遥信仍按阶梯绘制（离散量插值会凭空造出中间值）。
右侧图例是点位清单（色块、实时值、勾选可见性，双击只看单条）。

- **时间窗口**：1 / 2 / 5 / 10 分钟，采样 500 ms；历史不足时横轴按实际采集时长自适应铺满
- **横轴标注真实时刻**：刻度落在整秒/整分上（1 分钟内 1–10 s、2 分钟 20 s、5 分钟 30–60 s 自动取整），标签为 `时:分:秒`，右端即「现在」
- **归一化**（默认开）：每条曲线按自身量程铺满，便于同时比较量纲不同的点位；关掉后所有曲线共用一条数值轴
- **暂停 / 清空 / 全选 / 全不选**：暂停只停止采样，不清历史
- 绘图基于 **ScottPlot 5**（`ScottPlot.Avalonia.AvaPlot`，MIT），深色主题与刻度由项目定制，NativeAOT 发布已验证通过

裸串口只有文本帧、没有点位表，因此该页不提供曲线 Tab。

## 快速开始

环境：.NET 10 SDK（Windows 10/11 或 Linux 桌面）

```bash
git clone https://gitee.com/honglin/things-simulator.git
cd things-simulator

# 编译并运行
dotnet run --project src/ThingsSimulator.App

# 或直接构建
dotnet build ThingsSimulator.slnx -c Debug
```

**跑通一次 104 联调（本机自环）：**

1. 左侧菜单 → `IEC 60870-5-104 从站` → 点「启动连接」（默认监听 `2404`）；
2. 左侧菜单 → `IEC 60870-5-104 主站` → 目标地址填 `127.0.0.1:2404` → 点「启动连接」；
3. 主站点「总召」，从站点位会同步到主站点表；
4. 主站下发遥控/设点，从站报文区可见收到的命令，从站改值后主站侧值随之刷新。

Modbus TCP、Modbus RTU（需虚拟串口对）、裸串口同理，先起从站再起主站。

### IEC 60870-5-102 电能累计量

- 102 主站按会计累计量召唤（C_CI_NA_2）读取各累计时段电量，从站以 M_IT_TA_2 回 4 字节二进制累计量（BCR）+ 顺序号 / CY / CA / IV 品质 + CP40 时标；
- 支持单个累计量抄读（C_RD_NA_2）与系统时间读取（C_TI_NA_2）；点表 IoA 为 2 字节信息对象地址，累计量按模拟周期递增。

### IEC 60870-5-103 继电保护接口

- 103 主站发起总查询（C_IGI_NA_3）与对时（C_SYN_TA_3），从站按 FUN / INF 逐点上送带时标报文（M_TTM_TA_3）、测量值 I/II（M_MEI_NA_3 / M_MEII_NA_3），总查询结束发 M_TGI_NA_3；
- 通用命令（C_GRC_NA_3）带肯定 / 否定确认；点表 IoA 编码为 `FUN×256 + INF`，如 FUN=0x20、INF=1 → IoA 8193。

### DL/T645-2007 多功能电表

- 主站按数据标识（DI）轮询抄表：电能、电压/电流、功率、功率因数与日期时间，默认 2400bps 8E1，帧为 `FE… 68 A0…A5 68 C L DATA CS 16`，地址与数据逐字节 +0x33，CS 为累加和；
- 从站是可编辑的多功能电表：支持 01/02 读数据、03 读通讯地址、04 写数据、05 写通讯地址、06 广播校时、0F 冻结，非法 DI / 长度错误按 D6=1 回异常状态字；
- 数据标识在界面与点表里显示为 8 位十进制 BCD（如 `02010100` = A 相电压）。

### DL/T 667-1999 继电保护接口

- 独立协议族，位于 `ThingsSimulator.Protocols.Dlt`，默认端口 `6670`，与 IEC 103 不共用配置、会话和界面；
- 支持 C_IGI_NA_3 总查询、C_SYN_TA_3 对时、M_TTM_TA_3 带时标报文、M_MEI_NA_3 / M_MEII_NA_3 测量值和 C_GRC_NA_3 通用命令；配置使用独立的 `Dlt667Config`。

### DL/T 698.45 面向对象用电采集

- 从站默认 TCP 监听 `6980`，主站目标填 `127.0.0.1:6980`；教学简化帧为 `68 L1 L2 C A(2 字节) OAD(4) DATA… CS 16`，`L` 是 `C + 地址 + OAD + DATA` 的字节数，`CS` 为累加和（模 256），`16` 为结束字符；
- `OAD = OI(2) + PI(1) + 索引(1)`，本模拟器演示属性 0（值）；控制码低 6 位为功能码，D7 表示从站发出，D6 表示异常应答；
- 点表按 OI 对象标识编址，内置 12 个常用对象：组合/正向/反向有功电能、三相电压、三相电流、瞬时总有功功率、总功率因数、日期及时间；从站可增删改，双击点表行会把 OI 与当前值带入命令区；
- 主站提供「读取全部对象 / 读对象 / 写对象 / 系统对时」，从站按控制码回读对象应答、写对象应答并对时写入 `0x00FF`；链路心跳、事件上报与异常应答可在解析器和时序图里逐阶段查看。

### DL/T 719-2000 电能累计量

- 独立协议族，位于 `ThingsSimulator.Protocols.Dlt`，默认端口 `7190`，与 IEC 102 不共用配置、会话和界面；
- 主站同样以 C_CI_NA_2 召唤、C_RD_NA_2 抄读，从站回 M_IT_TA_2（BCR + 品质 + CP40）；配置使用独立的 `Dlt719Config`。

## AOT 发布

```powershell
pwsh tools/publish-aot.ps1
```

产物在 `publish/win-x64/`，典型组成：

| 文件 | 大小 | 说明 |
| --- | --- | --- |
| `ThingsSimulator.exe` | ≈ 26 MB | 主程序（NativeAOT，含全部托管代码） |
| `libSkiaSharp.dll` | ≈ 11 MB | 渲染后端 |
| `libHarfBuzzSharp.dll` | ≈ 1.7 MB | 文本整形 |
| `av_libglesv2.dll` | ≈ 5.1 MB | OpenGL 后端 |

合计约 44 MB，**非单文件**：`PublishAot` 与 `PublishSingleFile` 在 .NET 10 下互斥，二者只能取其一。

> 脚本会自动探测 MSVC / Windows SDK；若本机 Visual Studio 未安装 Windows SDK，
> 会回退使用 NuGet 的 `Microsoft.Windows.SDK.CPP.x64` 与 MSVC `lib/onecore/x64` 组合。

## 项目结构

```
src/
├─ ThingsSimulator.App/                   入口 · DI · 插件注册 · 应用清单
├─ ThingsSimulator.Core/                  领域模型 · 默认点表
├─ ThingsSimulator.Protocols.Abstractions/ 协议契约（插件接口）
├─ ThingsSimulator.Protocols.IEC60870/    101/102/103/104 主从（全自研栈）
├─ ThingsSimulator.Protocols.Dlt/         645/667/698/719 主从（全自研栈）
├─ ThingsSimulator.Protocols.Modbus/      TCP/RTU 主从（NModbus）
├─ ThingsSimulator.Protocols.RawSerial/   裸串口主从
└─ ThingsSimulator.UI/                    主窗口 · 22 套页面 · 解析器 / 时序图 · 主题令牌
tools/publish-aot.ps1                     AOT 发布脚本
docs/                                     组件说明 · 截图
```

每个组件的职责、关键类型、依赖与扩展方式，见 **[docs/COMPONENTS.md](docs/COMPONENTS.md)**。

初学者建议先读 **[《ThingsSimulator 协议与点表入门手册》](docs/ThingsSimulator%20协议与点表入门手册.docx)**（Word 版，含通信基础、各协议参数与点表的完整对照；同目录提供 Markdown 源稿）。

## 扩展新协议

插件契约层至少三处：

1. `Program.cs` 把新插件加入 `IProtocolPlugin[] plugins`；
2. `Program.cs` 为每个 `(ProtocolKind, Role)` 调用 `ViewModelFactory.Register(...)`；
3. `App.axaml` 加一行 `DataTemplate`，并在 `ThingsSimulator.slnx` 登记新项目。

接入 UI 时还要同步：

- `MainWindowViewModel.cs`：菜单分组的 `Group(...)` 参数，以及 `MenuOrder` / `ProtocolCode` 映射；
- `HomeViewModel.cs`：协议卡的 `CardCode` / `CardColor` / `CardDescription` 映射；
- `Controls/ProtocolGlyph.cs`：新 `ProtocolKind` 的图标分支；
- `Services/ProtocolFrameParser.cs`、`ParserDiagram.cs`、`ParserSequenceDiagram.cs`：解析器选项、示例帧、分层图与时序阶段；
- 验证工装：11 种协议、22 个页面、56 张截图等计数断言。

`ProtocolCatalog` 随后会把新协议自动带进主页统计卡、协议矩阵与快速开始入口。

## 许可证

本项目以 **MIT** 发布，见 [LICENSE](LICENSE)。所有协议栈（IEC 60870-5-101/102/103/104、
DL/T 645-2007 / 667-1999 / 698.45 / 719-2000、Modbus、裸串口）均为**自研实现**，不含 GPL 组件，可闭源商用、可嵌入自有产品。

第三方组件（Avalonia、Material.Avalonia、NModbus、SkiaSharp、System.IO.Ports 等）
均为 MIT / BSD 类许可，与 MIT 兼容；版权声明见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。
