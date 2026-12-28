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
- **完整命令集**：104/101 支持总召、单点/双点遥控、三类设点、电度召唤、时钟同步；102/719 各自支持电度总召与单表抄读；103/667 各自支持总查询、对时、带时标报文与通用命令；698 支持读取全部对象、读对象、写对象、系统对时（解析器与时序图另演示链路心跳、事件上报与异常应答）；Modbus 支持 FC01/02/03/04/05/06/15/16 与 FC43(0x2B) 读设备标识，从站可注入异常码/丢包/RTU CRC 错误、多站号独立点表与忽略站号，点表支持 CSV 导入导出；645 支持 01 读数据 / 02 读后续 / 03 读地址 / 04 写数据 / 05 写地址 / 06 广播校时 / 0F 冻结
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

以下 **38 张真实截图** 全部取自本项目实际运行界面（统一 1516×979 窗口边界），覆盖各协议主从会话、报文解析、分阶段时序图与实时曲线。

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

### IEC 60870-5-104 序号校验、k/w 流控与链路恢复

`Iec104Link` 按 IEC 60870-5-104 严格语义实现序号与窗口：

- **发送窗口 k**：未确认 I 帧达到 k 时不再取新帧，后续 ASDU 进入有界待发缓存（默认 256 条，溢出丢弃最旧并告警）；收到确认腾出窗口后自动续发。链路未收到 STARTDT CON 前同样只入缓存不发 I 帧；
- **接收窗口 w**：收到 I 帧后每累计 w 帧发送一次 S 确认，超过 t2 未确认补发 S 帧；w 被钳制为不超过 k；
- **序号异常**：Ns 等于 V(R) 才交付；Ns 落在接收窗口内的旧序号判定为重复帧，丢弃、不交付并重发当前 V(R) 的 S 确认；Ns 跳跃（缺口）或倒退超过 k 视为协议错误，直接关闭 TCP 连接；
- **确认号校验**：N(R) 必须落在 `[V(A), V(S)]` 区间内（模 32768 语义）；确认尚未发送的帧或确认序号回退均为协议错误，关闭链路；
- **t1**：已发送 I 帧在 t1 内未获确认、或 TESTFR ACT 在 t1 内未收到 TESTFR CON，关闭链路并丢弃待发缓存（符合标准的断链重连恢复，不做帧重传）；
- **t3**：链路空闲且无未确认帧时发送 TESTFR ACT，等待 CON 期间不重复发送；
- **主站重连恢复**：断链后按 `ReconnectDelayMs` 指数退避（上限 30 s）自动重连，取消/停止时立即终止；收到 STARTDT CON 再次激活后立即补发一次总召唤并恢复周期总召唤；
- **从站命令去重**：`ACTIVATION` 遥控/设点命令按 `(类型, 公共地址, 各对象 IOA+数据)` 在 3 s 窗口内去重，重复命令只回 `ACT_CON` 不二次执行；重连后若主站重发同一命令仍可被识别。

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

链路层与 APDU 均按 **DL/T 698.45-2017 正式标准**（帧格式 5.1、ASN.1 服务定义第 6 章、A-XDR 表 24/25、附录 D 编码示例与附录 E 对象定义）校准实现：`68 | L(2B) | C(1B) | 地址域 A(SA+CA) | HCS(2B) | APDU | FCS(2B) | 16`。

- **长度域 L**：2 字节小端，bit15..14 保留为 0，bit0..13 为除 `68` 与 `16` 之外的全部字节数（含 L 自身、C、地址域、HCS、APDU、FCS），上限 `0x3FFF`；串口链路可在 `68H` 前带 `FEH` 前导字节；
- **控制域 C**（图 8 / 表 2）：D7 DIR（0 客户机→服务器，1 服务器→客户机）、D6 PRM、D5 分帧标志、**D4 保留（=0）、D3 扰码标志 SC**（SC=1 时链路用户数据逐字节 +`33H` 传输，接收端解析前减 `33H`）、D2..D0 功能码（`1` 链路管理、`3` 用户数据/应用连接）。DIR/PRM 四种组合：客户机请求 `43H`、服务器对客户机请求的响应 `C3H`、服务器主动上报 `83H`、客户机对上报响应 `03H`（附录 D.1 预连接登录请求示例特殊，C=`81H`、响应 C=`01H`）；
- **地址域 A**（图 9~13）：SA 描述符 1 字节（D7..D6 地址类型：0 单地址/1 通配/2 组/3 广播，D5..D4 逻辑地址，D3..D0 = 地址字节数 − 1，1..16 字节）+ SA（**压缩 BCD 高位在前**，奇数位末字节低 4 位补 `F`，如 `123456789` → `12 34 56 78 9F`）+ 1 字节 CA（0..255，0 表示不关注）；`LogicAddress` 默认 `02`，即单字节 SA `02` 配 `0x00` 描述符；
- **两级校验**（5.1.5 / 5.1.7 / 附录 A）：HCS 覆盖 `L + C + A`（长度域到地址域末尾，不含 `68` 与 HCS 自身）；FCS 覆盖除 `68`、`16`、FCS 自身外的全部字节 = `L + C + A + HCS + APDU`（**含 HCS**）；算法均为 **CRC-16/X-25（PPP FCS-16，反射多项式 `0x8408`，初值 `0xFFFF`，结果异或 `0xFFFF`）**，低字节在前存储；
- **APDU 双层 CHOICE 与可选域占位**（表 54/55/64/65 与附录 D）：外层服务标签后紧跟内层 Normal 单对象子类型标签 `01`，再是 PIID（服务器响应为 PIID-ACD）与 OAD，尾部 `00` 表示可选跟随上报/时间标签缺省：
  - `GET-Request`：`05 01 <PIID> <OAD 4B> 00`（附录 D.3.1 原文字节 `05 01 01 40 01 02 00 00`）；
  - `SET-Request`：`06 01 <PIID> <OAD 4B> <Data> 00`（附录 D.4.1 对时 `06 01 02 40 00 02 00 1C 07 E0 01 14 10 1B 0B 00`）；
  - `GET-Response`：`85 01 <PIID-ACD> <OAD 4B> <Get-Result> 00 00`，其中 `Get-Result` 为 CHOICE：成功 `01 <Data>`、失败 `00 <DAR 1B>`（附录 D.3.1 原文字节 `85 01 01 40 01 02 00 01 09 06 12 34 56 78 90 12 00 00`）；
  - `SET-Response`：`86 01 <PIID-ACD> <OAD 4B> <DAR 1B> 00 00`（DAR 直接跟 OAD，无 Get-Result 标签；附录 D.4.1 原文 `86 01 02 40 00 02 00 00 00 00`）；
  - `LINK-Request`（表 57，不带 Data 类型标签）：`01 PIID-ACD 类型(0登录/1心跳/2退出) 心跳周期(u16大端, 秒) date_time(10B)`，共 15 字节；`LINK-Response`：`81 PIID Result(80H=可信且成功) 请求/收到/响应时间(各10B)`，共 33 字节；
  - 单对象 `REPORT-Notification` 上报子集：`88 01 <PIID-ACD> 01 <OAD> 01 <Data> 00`；
- **PIID / OAD / DAR**：PIID bit7 优先级、bit6 ACD（响应访问位）、bit0..5 服务序号（0..63 循环）；OAD = OI(2B 高字节在前) + 属性标识及特征 PI(1B) + 属性内元素索引(1B，00H=整个属性)，本模拟器仅处理值属性 `PI=02`（其他属性回 DAR=3 拒绝读写）；DAR 采用标准表 34 枚举：`0` 成功、`3` 拒绝读写、`4` 对象未定义、`6` 对象不存在、`7` 类型不匹配、`8` 越界、`15` 密码错/未授权、`32` 时间标签无效等；
- **A-XDR 数据编码（大端）**：多字节整数一律高字节在前，如电压 220.0 V（换算 -1 → 2200=`0x0898`）编码为 `12 08 98`（long-unsigned `12`），电量等用 `05` double-long / `06` double-long-unsigned，功率因数用 `10` long；`date_time_s` = 标签 `1C` + **7 字节值**（年 u16 大端 + 月 日 时 分 秒各 1B 十六进制数值，不带长度字节、无星期字段）；通信地址等 `octet-string` = `09` + 长度字节 + 压缩 BCD；
- **范围边界**：实现链路管理与 Normal 单对象 GET/SET、REPORT 展示子集；安全扩展（SECURITY-APDU）、多帧分片重组、代理、事件上报确认与多对象 CHOICE 子类型不在模拟器范围内（控制域分帧位仅透传标记，SC 扰码可组帧/解帧；CRC 正确但 APDU 不属于支持子集时按 L 整帧跳过）；
- **标准 OI 点表**（附录 E 表 E.1/E.3/E.5）：点表 IoA 与 OI 一致，内置 9 个标准对象——`0x0000` 组合有功电能(kWh, -2)、`0x0010` 正向有功电能(kWh, -2)、`0x0020` 反向有功电能(kWh, -2)、`0x2000` 电压(V, -1)、`0x2001` 电流(A, -3)、`0x2004` 有功功率(W, -1)、`0x200A` 功率因数(-3)、`0x4000` 日期时间(`date_time_s`)、`0x4001` 通信地址(`octet-string` 压缩 BCD)。双击点表行把 OI 与当前值带入命令区，「系统对时」写 `OI=0x4000`；
- **主站匹配与恢复**：自增 PIID（0..63 循环，bit7=0），只接受 PIID / RequestService（`0x85→0x05`、`0x86→0x06`）/ OAD 全部匹配的应答，迟到或不匹配帧记录后丢弃；提供「读取全部对象 / 读对象 / 写对象 / 系统对时」；TCP 断线后按 `ReconnectDelayMs`（默认 1000 ms）起步指数退避（上限 30 s）自动重连（`AutoReconnect` 默认开启），恢复后继续轮询；
- **从站去重**：按 `(CA, PIID, 服务, OAD, DATA)` 为键缓存 5 s（`DuplicateWindowMs = 5000`）内应答，相同请求重发直接回放缓存、不重复执行写对象/对时；从站先匹配本站地址或广播地址，链路管理请求（`01` 登录/心跳/退出）独立分支回复 `LINK-Response`，TCP 下支持对端重连；
- Golden 样本含标准附录 D.1.1 官方整帧（含实算 CRC）、D.3.1/D.4.1 官方 APDU 套链路帧、电压 GET/SET、主动上报与一条 6 字节 SA 实际抓包，共 12 条 698 标准/实测样本。

### DL/T 719-2000 电能累计量

- 独立协议族，位于 `ThingsSimulator.Protocols.Dlt`，默认端口 `7190`，与 IEC 102 不共用配置、会话和界面；
- 主站同样以 C_CI_NA_2 召唤、C_RD_NA_2 抄读，从站回 M_IT_TA_2（BCR + 品质 + CP40）；配置使用独立的 `Dlt719Config`。

## AOT 发布

使用 Windows 自带的 Windows PowerShell 5.1 即可（若已装 PowerShell 7，也可将 `powershell` 换成 `pwsh`）：

```powershell
powershell -ExecutionPolicy Bypass -File tools\publish-aot.ps1
```

脚本优先使用完整安装的 Visual Studio MSVC 工具链与 Windows SDK；若本机缺 `link.exe` 或 Windows SDK，会自动下载微软官方 26 MB MSVC 14.44 工具链到 `%LOCALAPPDATA%\ThingsSimulator\msvc-toolchain` 并用 NuGet 的 `Microsoft.Windows.SDK.CPP.x64` 导入库完成链接（无需管理员权限或改动 VS 安装）。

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

## 测试

测试项目为 `tests/ThingsSimulator.Tests`（xUnit），已加入 `ThingsSimulator.slnx` 的 `/tests/` 目录：

```powershell
dotnet test tests/ThingsSimulator.Tests/ThingsSimulator.Tests.csproj
# 或整个解决方案一起编译（测试项目不参与 AOT 发布）
dotnet build ThingsSimulator.slnx
```

测试分层与目录：

| 目录 | 覆盖内容 |
| --- | --- |
| `FrameCodec/` | 10 个协议族、11 种协议（101/102/103/104、645/667/698/719、Modbus、裸串口）的帧编解码、CRC/校验和、APCI/ASDU、时标与点位转换 |
| `Golden/` + `GoldenFrameTests` | 53 条标准报文样本（`名称=HEX` 文本，运行期加载；含 698 附录 D 官方帧与字节、主动上报、预连接登录与实际抓包共 12 条），逐协议解码回归 |
| `Robustness/` | 异常帧、截断帧、粘包、垃圾字节与半帧、乱序告警、超时、断线重连 |
| `Iec104/` | k 窗口阻塞与确认后续发、w 窗口自动确认、t1 超时断链（不重传）、t2/t3 定时器、重复帧/乱序断链/非法 N(R)、模 32768 边界、多连接并发广播与带确认的并发发送 |
| `Protocols/` | 会话级策略：698 主从端到端读写/对时、重复请求去重回放、断线重连恢复轮询；104 从站重复命令去重、主站断线重连再激活；Modbus 超时/重试与运行中断线重连、四区独立轮询、15/16 批量写、未定义地址 02 开关、UInt16/Int16/UInt32/Int32/Float32 数据类型、ABCD/CDAB/BADC/DCBA 字节序、倍率偏移工程值换算与 0/1-based 参考地址、从站异常码/丢包/RTU CRC 错误注入、忽略站号与多站号独立点表、FC43 设备标识读取、点表 CSV 导入导出、串口枚举/流控与按波特率计算的 3.5 字符静默 |
| `Infrastructure/` | 十六进制辅助、Golden 加载器、条件等待、真实 TCP 回环的 104 测试夹具 |

补充测试的约定：

- Golden 样本新增一条只需在 `Golden/*.txt` 追加一行 `名称=64 01 ...`，`GoldenFrameTests` 会按名称前缀自动分派解析器：`104-`、`101-var` / `101-fixed` / `101-e5-ack`、`102-ft12` / `102-asdu-`、`103-ft12` / `103-asdu-`、`645-`、`667-asdu-`、`698-`、`719-asdu-`、`modbus-tcp-`、`modbus-rtu-`；新前缀需先在 `GoldenFrameTests` 里补一个分支，否则会以「未分类的 Golden 样本」失败；
- 时序类断言统一用 `WaitHelper.AssertUntilAsync` 条件等待，不写固定 `Thread.Sleep`；
- `xunit.runner.json` 关闭了测试集并行，避免 104 定时器测试互相抢占时间片。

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
tests/ThingsSimulator.Tests/              xUnit 测试（协议编解码 · Golden · 鲁棒性 · 104 专项）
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
