# 许可证说明与冲突分析

> ✅ **已解决（2026-11-23）**：IEC 60870-5-101/104 已改为全自研栈，lib60870.NET 依赖已移除，
> 仓库现已无任何 GPL 组件，**当前版本可直接以 MIT 发布**。本文保留作为历史决策记录。
> 结论是：**会冲突，而且是硬冲突**。下面给出依据、影响范围和四种处置方案。
> （本文为工程判断，不构成法律意见；商用场景请咨询律师。）

## 1. 结论先行

| 问题 | 回答 |
| --- | --- |
| 原创代码可以声明 MIT 吗？ | 可以，`LICENSE` 就是这么写的 |
| 整个仓库/发布物可以用 MIT 发布吗？ | **不可以**。`lib60870.NET` 是 `GPL-3.0-only`，一旦把它编译进产物并对外分发，整个产物必须按 GPL-3.0 发布 |
| 有其它冲突吗？ | 没有。其余依赖均为 MIT / BSD 类宽松许可，与 MIT 完全兼容 |
| 影响多少功能？ | 只影响 IEC 60870-5-101/104 两个协议族；Modbus、裸串口部分本身没有 GPL 依赖 |

一句话：**MIT 本身没问题，问题出在唯一一个 GPL 依赖上。**

## 2. 依赖许可矩阵

### 2.1 直接依赖

| 组件 | 版本 | 许可证 | 与 MIT 兼容 | 主要义务 |
| --- | --- | --- | --- | --- |
| Avalonia / Avalonia.Desktop / Themes.Fluent / Fonts.Inter | 12.1.6 | MIT | ✅ | 保留版权与许可声明 |
| Material.Avalonia / Material.Avalonia.DataGrid | 3.21.0 | MIT | ✅ | 同上 |
| Material.Icons.Avalonia | 3.0.2 | MIT | ✅ | 同上 |
| CommunityToolkit.Mvvm | 8.4.2 | MIT | ✅ | 同上 |
| Microsoft.Extensions.DependencyInjection | 11.0.0 | MIT | ✅ | 同上 |
| System.IO.Ports | 10.0.0 | MIT | ✅ | 同上 |
| NModbus | 3.0.83 | MIT | ✅ | 同上 |
| ScottPlot / ScottPlot.Avalonia | 5.1.59 | MIT | ✅ | 同上 |
| **lib60870.NET** | **2.3.0** | **GPL-3.0-only** | ❌ **冲突** | **衍生作品整体 GPL-3.0；须提供完整对应源码；不得附加额外限制** |

### 2.2 传递依赖（随 Avalonia / 运行时带入）

| 组件 | 许可证 | 说明 |
| --- | --- | --- |
| SkiaSharp / SkiaSharp.NativeAssets.* | MIT（Skia 本体为 BSD-3-Clause） | 保留声明 |
| HarfBuzzSharp / HarfBuzzSharp.NativeAssets.* | MIT（HarfBuzz 为 "Old MIT"） | 保留声明 |
| Avalonia.Controls.DataGrid / Avalonia.Skia / Avalonia.Win32 等 | MIT | 保留声明 |
| MicroCom.Runtime | MIT | 保留声明 |
| Avalonia.Angle.Windows.Natives（`av_libglesv2.dll`） | BSD-3-Clause 为主的混合许可 | 保留 `LICENSE` 文本 |
| Avalonia.Fonts.Inter（Inter 字体） | SIL OFL 1.1 | 再分发字体需随附 OFL 文本，且不得单独售卖字体 |

即：**除 lib60870.NET 外，全部兼容 MIT。**

## 3. 为什么是硬冲突

1. **许可证性质**：`lib60870.NET` 的 NuGet 元数据写着 `GPL-3.0-only`，包内 README 也明确
   “licensed under the GPLv3”，商业授权需另向 MZ Automation 购买。GPLv3 是**强著佐权**许可，
   不允许把代码并入后改用更宽松的许可证分发。
2. **链接方式**：本项目不是「调用独立进程」，而是通过 NuGet 引用、编译期静态链接进
   `ThingsSimulator.exe`，并且用 NativeAOT 把 IL 编译成单一原生映像。这在 GPL 语境下属于
   典型的**组合作品（combined work）**，不是「独立程序聚合」。
3. **MIT 无法覆盖**：MIT 只在作者自有代码上有效。作者无权把 GPL 代码重新授权为 MIT，
   因此 `LICENSE` 里的 MIT 无法延伸到包含该库的二进制。
4. **公开托管即分发**：把仓库推到 Gitee 公开仓库、或在 Release 挂 AOT 产物，
   都构成 GPL 意义上的「向公众分发」，义务立即生效。

GPL-3.0 的实际义务很轻：**只要把完整对应源码以 GPL-3.0 一并提供即可**——本项目恰好源码公开，
所以执行成本几乎为零；代价只是「不能闭源分发、不能改成 MIT/专有许可」。

## 4. 四种处置方案

| 方案 | 做法 | 合规 | 成本 | 适用场景 |
| --- | --- | --- | --- | --- |
| **A. 整体改用 GPL-3.0**（推荐） | 用 GPL-3.0 全文替换根目录 `LICENSE`，README 徽章改 GPL-3.0 | ✅ 完全合规 | 极低（改 2 个文件） | 开源分享、个人/团队自用、接受「衍生必须开源」 |
| **B. 购买 lib60870 商业授权** | 向 MZ Automation（info@mz-automation.de）购买商业许可后，整体可保持 MIT | ✅ 合规 | 需付费询价 | 要闭源商用、要把代码嵌进自家产品 |
| **C. 替换 IEC 60870 实现** | 自研 104/101 栈（ASDU/APDU/CS104 状态机），或换成宽松许可的替代实现 | ✅ 合规 | 中～高（真正的工作量在链路状态机与超时重传） | 必须 MIT 且不愿付费 |
| **D. 拆分发布** | 仓库源码 MIT，另发一个「含 GPL 组件」的二进制并注明 GPL | ⚠️ 实操常见但不严谨 | 低 | 不推荐；同一作品双许可在法律上站不住 |

补充：如果**只是自己本机编译使用、不对外分发**，GPL 的分发义务不触发，此时许可证怎么写都不影响你
自己用——但仓库已公开，等于已经分发了。

## 5. 若选方案 A，需要改的地方

1. 用 GPL-3.0 全文替换 `LICENSE`（可从 <https://www.gnu.org/licenses/gpl-3.0.txt> 获取）；
2. `README.md` 的「许可证」一节改为 GPL-3.0；
3. 在源文件头部按需补充版权与许可声明（非强制，GPL 只要求随分发提供许可文本）；
4. 保留 `THIRD-PARTY-NOTICES.md`，把 MIT / BSD / OFL 组件的声明继续随附——
   GPL-3.0 允许与 MIT 类代码组合，但这些组件的声明义务仍然存在。

## 6. 若坚持 MIT，必须同时满足

- 发布物中**不含** `lib60870.NET`（即只发布 Modbus + 裸串口功能），或
- 已取得 lib60870 商业授权。

否则 `LICENSE` 里的 MIT 声明对发布二进制无效，属于**虚假许可声明**，
比「直接用 GPL」风险高得多。

## 7. 其他组件的声明义务（无论选哪种方案）

| 义务 | 做法 |
| --- | --- |
| MIT 组件 | 随附版权声明与本许可文本（`THIRD-PARTY-NOTICES.md` 已汇总） |
| BSD-3-Clause（ANGLE / Skia） | 保留版权声明、许可文本，不得用作者名义背书 |
| SIL OFL 1.1（Inter 字体） | 随附 OFL 文本；不得单独售卖字体；改动字体需改名 |
| GPL-3.0（lib60870.NET） | 提供完整对应源码 + 许可文本 + 修改说明（本项目未修改该库） |
