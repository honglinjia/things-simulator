# Third-Party Notices

ThingsSimulator 本体以 MIT 许可证发布（见 [LICENSE](LICENSE)）。本文件汇总随产品分发的第三方组件、字体及其许可证信息，供构建、再分发与合规审查使用。

- **更新日期**：2026-12-28
- **适用对象**：本仓库当前代码及其 NativeAOT 发布产物
- **产物形态**：Windows x64 NativeAOT 发布目录实测为 4 个文件：`ThingsSimulator.exe`（静态链接 .NET 运行时与全部托管依赖）、`av_libglesv2.dll`（ANGLE）、`libHarfBuzzSharp.dll`、`libSkiaSharp.dll`；Linux / macOS 产物结构相同，原生库扩展名相应变化
- **许可性质**：运行时组件均为 MIT / BSD / Apache 类宽松许可，与本项目 MIT 许可兼容；仓库与发布产物中**不含 GPL / LGPL 组件**
- **信息来源**：NuGet 缓存中各包 `*.nuspec` 的 `license` / `authors` / `copyright` 字段及随包 `LICENSE`、`THIRD-PARTY-NOTICES` 文件，版本与各项目 `project.assets.json` 解析结果一致

## 一、运行时依赖（随产品分发）

| 组件 | 版本 | 许可证 | 版权 / 主页 |
| --- | --- | --- | --- |
| Avalonia 组件集（`Avalonia`、`Avalonia.Desktop`、`Avalonia.Themes.Fluent`、`Avalonia.Fonts.Inter`、`Avalonia.Skia`、`Avalonia.HarfBuzz`、`Avalonia.Win32`、`Avalonia.X11`、`Avalonia.Native`、`Avalonia.FreeDesktop`、`Avalonia.FreeDesktop.AtSpi`、`Avalonia.Remote.Protocol`） | 12.1.6 | MIT | Copyright 2013-2026 © The AvaloniaUI Project — <https://github.com/AvaloniaUI/Avalonia> |
| Avalonia.Controls.DataGrid | 12.1.1 | MIT | Copyright 2013-2026 © The AvaloniaUI Project — <https://github.com/AvaloniaUI/Avalonia.Controls.DataGrid> |
| Material.Avalonia、Material.Avalonia.DataGrid | 3.21.0 | MIT | Larymar、SKProCH、Appleneko2001 — <https://github.com/AvaloniaCommunity/Material.Avalonia> |
| Material.Icons、Material.Icons.Avalonia | 3.0.2 | MIT | SKProCH / AvaloniaUtils — <https://github.com/AvaloniaUtils/Material.Icons.Avalonia>（图标数据源自 materialdesignicons.com） |
| CommunityToolkit.Mvvm | 8.4.2 | MIT | © .NET Foundation and Contributors — <https://github.com/CommunityToolkit/dotnet> |
| Microsoft.Extensions.DependencyInjection、Microsoft.Extensions.DependencyInjection.Abstractions | 11.0.0 | MIT | © Microsoft Corporation — <https://github.com/dotnet/dotnet> |
| System.IO.Ports | 10.0.0 | MIT | © Microsoft Corporation — <https://github.com/dotnet/dotnet> |
| NModbus | 3.0.83 | MIT | © 2006 Scott Alexander，2015 Dmitry Turin — <https://github.com/NModbus/NModbus> |
| ScottPlot、ScottPlot.Avalonia | 5.1.59 | MIT | © 2018 Scott Harden / Harden Technologies, LLC — <https://scottplot.net> |
| SkiaSharp、SkiaSharp.HarfBuzz、SkiaSharp.NativeAssets.* | 3.119.4（HarfBuzz 桥接包 3.119.0） | MIT；Skia 本体 BSD-3-Clause | © 2015-2016 Xamarin, Inc.；© 2017-2018 Microsoft Corporation；Skia © 2011 Google Inc. — <https://github.com/mono/SkiaSharp> |
| HarfBuzzSharp、HarfBuzzSharp.NativeAssets.* | 8.3.1.3 | MIT；HarfBuzz 本体 "Old MIT" | © Microsoft Corporation；HarfBuzz © 2010-2012 Google, Inc. 等 — <https://github.com/harfbuzz/harfbuzz> |
| MicroCom.Runtime | 0.11.6 | MIT | © 2021 Nikita Tsukanov — <https://github.com/kekekeks/MicroCom> |
| Avalonia.Angle.Windows.Natives | 2.1.27548.20260419 | BSD-3-Clause | © 2018 The ANGLE Project Authors — <https://github.com/AvaloniaUI/angle> |
| Tmds.DBus.Protocol | 0.94.1 | MIT | © Tom Deseyn — <https://github.com/tmds/Tmds.DBus> |
| .NET 运行时（NativeAOT 静态链接部分） | 10.0 | MIT | © .NET Foundation and Contributors — <https://github.com/dotnet/runtime> |

补充说明：

- `Avalonia.X11`、`Avalonia.Native`、`Avalonia.FreeDesktop`、`Avalonia.FreeDesktop.AtSpi`、`Tmds.DBus.Protocol` 为跨平台依赖，仅在 Linux / macOS 平台运行时使用。
- SkiaSharp / HarfBuzzSharp 的原生库还内嵌 libpng、FreeType、ICU、libjpeg-turbo、libexpat、DNG SDK、GIF、imgui 等第三方代码，其版权与许可声明见各 NuGet 包随附的 `THIRD-PARTY-NOTICES.txt`，均为 MIT / BSD 类许可。
- ScottPlot 随包 `Notices/NOTICES.txt` 列出了源码中内嵌的第三方片段（CircularBuffer、Color 及若干 Colormap / Palette 等）及其版权声明，可随包查阅。

## 二、字体

| 资源 | 随附方式 | 许可证 | 版权 / 来源 | 主要义务 |
| --- | --- | --- | --- | --- |
| Inter | 以嵌入资源内置于 `Avalonia.Fonts.Inter` 程序集 | SIL Open Font License 1.1 | © The Inter Project Authors — <https://github.com/rsms/inter> | 随附版权声明与 OFL 全文（见第五节）；字体不得单独出售；不得以原作者名义为衍生版本背书 |

## 三、仅构建与测试使用（不随产品分发）

| 组件 | 版本 | 许可证 | 用途 |
| --- | --- | --- | --- |
| Microsoft.NET.Test.Sdk（含 Microsoft.TestPlatform.ObjectModel、Microsoft.TestPlatform.TestHost） | 17.14.1 | MIT | 测试宿主 |
| xunit、xunit.core、xunit.assert、xunit.extensibility.*、xunit.analyzers | 2.9.3 / 1.18.0 | Apache-2.0 | 单元测试框架与断言库 |
| xunit.abstractions | 2.0.3 | Apache-2.0 | xunit 依赖 |
| xunit.runner.visualstudio | 3.1.4 | Apache-2.0 | `dotnet test` 适配器 |
| coverlet.collector | 6.0.4 | MIT | 代码覆盖率采集 |
| Microsoft.CodeCoverage | 17.14.1 | MIT | 测试平台覆盖率组件（测试主机） |
| Avalonia.BuildServices | 11.3.2 | MIT | 构建期 MSBuild 任务（不进入产物） |
| Newtonsoft.Json | 13.0.3 | MIT | 由测试宿主间接引入 |

上述组件只参与构建与测试，不进入发布目录，其许可义务不随产品再分发转移。Apache-2.0 全文见 <https://www.apache.org/licenses/LICENSE-2.0>。

## 四、自研部分与许可边界

- 协议栈与业务代码均为本项目自研：IEC 60870-5-101 / 102 / 103 / 104、DL/T 645-2007、DL/T 667-1999、DL/T 698.45、DL/T 719-2000、裸串口等。历史上引入的 `lib60870.NET`（GPL）已彻底移除，仓库与发布产物中不含 GPL / LGPL 组件。
- Modbus 主从站协议实现基于 NModbus（MIT）；帧封装（MBAP / RTU CRC16）、编解码层 `ModbusCodec`、地址映射、FC43 设备标识与点表 CSV 工具为本项目自研。
- 界面基于 Avalonia（MIT）与 Material.Avalonia（MIT），图表基于 ScottPlot（MIT），串口访问基于 System.IO.Ports（MIT）。

## 五、许可证全文

### MIT License

适用于第一、三节中标注 MIT 的组件；各组件的版权行为对应表格中的版权信息，通用文本如下：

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

### BSD-3-Clause — ANGLE（`Avalonia.Angle.Windows.Natives`）

```
Copyright 2018 The ANGLE Project Authors.
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions
are met:

    Redistributions of source code must retain the above copyright
    notice, this list of conditions and the following disclaimer.

    Redistributions in binary form must reproduce the above
    copyright notice, this list of conditions and the following
    disclaimer in the documentation and/or other materials provided
    with the distribution.

    Neither the name of TransGaming Inc., Google Inc., 3DLabs Inc.
    Ltd., nor the names of their contributors may be used to endorse
    or promote products derived from this software without specific
    prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS
FOR A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE
COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT,
INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING,
BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT
LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN
ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE
POSSIBILITY OF SUCH DAMAGE.
```

### BSD-3-Clause — Skia（内嵌于 SkiaSharp 原生库）

```
Copyright (c) 2011 Google Inc. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

   * Redistributions of source code must retain the above copyright
notice, this list of conditions and the following disclaimer.
   * Redistributions in binary form must reproduce the above
copyright notice, this list of conditions and the following disclaimer
in the documentation and/or other materials provided with the
distribution.
   * Neither the name of Google Inc. nor the names of its
contributors may be used to endorse or promote products derived from
this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

```

### HarfBuzz "Old MIT"（内嵌于 HarfBuzzSharp 原生库）

```
HarfBuzz is licensed under the so-called "Old MIT" license.  Details follow.
For parts of HarfBuzz that are licensed under different licenses see individual
files names COPYING in subdirectories where applicable.

Copyright © 2010,2011,2012  Google, Inc.
Copyright © 2012  Mozilla Foundation
Copyright © 2011  Codethink Limited
Copyright © 2008,2010  Nokia Corporation and/or its subsidiary(-ies)
Copyright © 2009  Keith Stribley
Copyright © 2009  Martin Hosken and SIL International
Copyright © 2007  Chris Wilson
Copyright © 2006  Behdad Esfahbod
Copyright © 2005  David Turner
Copyright © 2004,2007,2008,2009,2010  Red Hat, Inc.
Copyright © 1998-2004  David Turner and Werner Lemberg

For full copyright notices consult the individual files in the package.

Permission is hereby granted, without written agreement and without
license or royalty fees, to use, copy, modify, and distribute this
software and its documentation for any purpose, provided that the
above copyright notice and the following two paragraphs appear in
all copies of this software.

IN NO EVENT SHALL THE COPYRIGHT HOLDER BE LIABLE TO ANY PARTY FOR
DIRECT, INDIRECT, SPECIAL, INCIDENTAL, OR CONSEQUENTIAL DAMAGES
ARISING OUT OF THE USE OF THIS SOFTWARE AND ITS DOCUMENTATION, EVEN
IF THE COPYRIGHT HOLDER HAS BEEN ADVISED OF THE POSSIBILITY OF SUCH
DAMAGE.

THE COPYRIGHT HOLDER SPECIFICALLY DISCLAIMS ANY WARRANTIES, INCLUDING,
BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND
FITNESS FOR A PARTICULAR PURPOSE.  THE SOFTWARE PROVIDED HEREUNDER IS
ON AN "AS IS" BASIS, AND THE COPYRIGHT HOLDER HAS NO OBLIGATION TO
PROVIDE MAINTENANCE, SUPPORT, UPDATES, ENHANCEMENTS, OR MODIFICATIONS.
```

### SIL Open Font License 1.1 — Inter

```
Copyright 2020 The Inter Project Authors (https://github.com/rsms/inter)

This Font Software is licensed under the SIL Open Font License, Version 1.1.
This license is copied below, and is also available with a FAQ at:
https://scripts.sil.org/OFL


-----------------------------------------------------------
SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007
-----------------------------------------------------------

PREAMBLE
The goals of the Open Font License (OFL) are to stimulate worldwide
development of collaborative font projects, to support the font creation
efforts of academic and linguistic communities, and to provide a free and
open framework in which fonts may be shared and improved in partnership
with others.

The OFL allows the licensed fonts to be used, studied, modified and
redistributed freely as long as they are not sold by themselves. The
fonts, including any derivative works, can be bundled, embedded, 
redistributed and/or sold with any software provided that any reserved
names are not used by derivative works. The fonts and derivatives,
however, cannot be released under any other type of license. The
requirement for fonts to remain under this license does not apply
to any document created using the fonts or their derivatives.

DEFINITIONS
"Font Software" refers to the set of files released by the Copyright
Holder(s) under this license and clearly marked as such. This may
include source files, build scripts and documentation.

"Reserved Font Name" refers to any names specified as such after the
copyright statement(s).

"Original Version" refers to the collection of Font Software components as
distributed by the Copyright Holder(s).

"Modified Version" refers to any derivative made by adding to, deleting,
or substituting -- in part or in whole -- any of the components of the
Original Version, by changing formats or by porting the Font Software to a
new environment.

"Author" refers to any designer, engineer, programmer, technical
writer or other person who contributed to the Font Software.

PERMISSION & CONDITIONS
Permission is hereby granted, free of charge, to any person obtaining
a copy of the Font Software, to use, study, copy, merge, embed, modify,
redistribute, and sell modified and unmodified copies of the Font
Software, subject to the following conditions:

1) Neither the Font Software nor any of its individual components,
in Original or Modified Versions, may be sold by itself.

2) Original or Modified Versions of the Font Software may be bundled,
redistributed and/or sold with any software, provided that each copy
contains the above copyright notice and this license. These can be
included either as stand-alone text files, human-readable headers or
in the appropriate machine-readable metadata fields within text or
binary files as long as those fields can be easily viewed by the user.

3) No Modified Version of the Font Software may use the Reserved Font
Name(s) unless explicit written permission is granted by the corresponding
Copyright Holder. This restriction only applies to the primary font name as
presented to the users.

4) The name(s) of the Copyright Holder(s) or the Author(s) of the Font
Software shall not be used to promote, endorse or advertise any
Modified Version, except to acknowledge the contribution(s) of the
Copyright Holder(s) and the Author(s) or with their explicit written
permission.

5) The Font Software, modified or unmodified, in part or in whole,
must be distributed entirely under this license, and must not be
distributed under any other license. The requirement for fonts to
remain under this license does not apply to any document created
using the Font Software.

TERMINATION
This license becomes null and void if any of the above conditions are
not met.

DISCLAIMER
THE FONT SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO ANY WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT
OF COPYRIGHT, PATENT, TRADEMARK, OR OTHER RIGHT. IN NO EVENT SHALL THE
COPYRIGHT HOLDER BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
INCLUDING ANY GENERAL, SPECIAL, INDIRECT, INCIDENTAL, OR CONSEQUENTIAL
DAMAGES, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
FROM, OUT OF THE USE OR INABILITY TO USE THE FONT SOFTWARE OR FROM
OTHER DEALINGS IN THE FONT SOFTWARE.
```

## 六、参考链接

- MIT：<https://opensource.org/license/mit>
- BSD-3-Clause：<https://opensource.org/license/bsd-3-clause>
- SIL OFL 1.1：<https://openfontlicense.org>
- Apache-2.0：<https://www.apache.org/licenses/LICENSE-2.0>
