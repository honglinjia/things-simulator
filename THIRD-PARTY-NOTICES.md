# Third-Party Notices

ThingsSimulator 使用了以下第三方组件。本文件汇总各组件版权与许可证信息，供再分发时随附。

> ⚠️ 重要：其中 **lib60870.NET 采用 GPL-3.0-only**。凡包含 IEC 60870-5 支持的发布产物
> （含 NativeAOT 单文件）都必须整体按 GPL-3.0 分发，不能声明为 MIT。
> 详见 [`docs/LICENSING.md`](docs/LICENSING.md)。

## 运行时依赖

| 组件 | 版本 | 许可证 | 版权 / 主页 |
| --- | --- | --- | --- |
| Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent, Avalonia.Fonts.Inter, Avalonia.Controls.DataGrid | 12.1.x | MIT | AvaloniaUI OÜ — https://avaloniaui.net |
| Material.Avalonia, Material.Avalonia.DataGrid | 3.21.0 | MIT | AvaloniaCommunity — https://github.com/AvaloniaCommunity/Material.Avalonia |
| Material.Icons.Avalonia | 3.0.2 | MIT | AvaloniaUtils — https://github.com/AvaloniaUtils/Material.Icons.Avalonia |
| CommunityToolkit.Mvvm | 8.4.2 | MIT | .NET Foundation — https://github.com/CommunityToolkit/dotnet |
| Microsoft.Extensions.DependencyInjection | 11.0.0 | MIT | .NET Foundation |
| System.IO.Ports | 10.0.0 | MIT | .NET Foundation |
| NModbus | 3.0.83 | MIT | © 2006 Scott Alexander, 2015 Dmitry Turin — https://github.com/NModbus/NModbus |
| ScottPlot, ScottPlot.Avalonia | 5.1.59 | MIT | © Scott Harden / Harden Technologies, LLC — https://scottplot.net |
| **lib60870.NET** | **2.3.0** | **GPL-3.0-only** | © Michael Zillgith / MZ Automation GmbH — 商业授权联系 info@mz-automation.de |
| SkiaSharp, SkiaSharp.NativeAssets.* | 3.119.4 | MIT（Skia 本体 BSD-3-Clause） | .NET Foundation / Google |
| HarfBuzzSharp, HarfBuzzSharp.NativeAssets.* | 8.3.1.3 | MIT（HarfBuzz 为 "Old MIT"） | .NET Foundation |
| MicroCom.Runtime | 0.11.6 | MIT | AvaloniaUI OÜ |
| Avalonia.Angle.Windows.Natives | 2.1.27548 | BSD-3-Clause 为主的混合许可 | Google / AvaloniaUI OÜ |

## 字体

| 资源 | 许可证 | 义务 |
| --- | --- | --- |
| Inter（随 `Avalonia.Fonts.Inter` 内嵌） | SIL Open Font License 1.1 | 随附件权声明与 OFL 全文；不得单独售卖字体；修改后需更换保留字体名 |

## 许可证全文

- MIT：见 <https://opensource.org/license/mit>
- BSD-3-Clause：见 <https://opensource.org/license/bsd-3-clause>
- SIL OFL 1.1：见 <https://openfontlicense.org>
- GPL-3.0：见 <https://www.gnu.org/licenses/gpl-3.0.txt>

## MIT 许可声明（适用于上表中标注 MIT 的组件）

```
Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
