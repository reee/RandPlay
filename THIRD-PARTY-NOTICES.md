# 第三方声明

RandPlay 自身以 MIT 许可证发布，全文见 [`LICENSE`](LICENSE)。本文件列出随 Windows 与 Arch Linux
分发包一起提供的第三方组件及其许可证。.NET 运行时（需 .NET 10 或更高版本）不随包分发（框架依赖分发，见
`docs/adr/0007-windows-framework-dependent.md`），由用户自行安装。

## 随包分发的组件

| 组件 | 版本 | 许可证 |
|---|---|---|
| Avalonia（`Avalonia.Base`、`Avalonia.Controls`、`Avalonia.Desktop`、`Avalonia.Win32`、`Avalonia.X11`、`Avalonia.FreeDesktop`、`Avalonia.Wayland`、`Avalonia.Skia`、`Avalonia.HarfBuzz`、`Avalonia.Themes.Fluent2` 等） | 12.2.1 | MIT |
| Avalonia.Angle.Windows.Natives（Windows 上的 ANGLE 渲染后端） | 2.1.27548.20260419 | BSD-3-Clause |
| CommunityToolkit.Mvvm | 8.4.2 | MIT |
| SkiaSharp 及其平台原生资产 | 3.119.4 | MIT |
| HarfBuzzSharp 及其平台原生资产 | 8.3.1.3 | MIT |
| MicroCom.Runtime | 0.11.7 | MIT |
| NWayland（`Avalonia.Wayland` 的传递依赖，随包发布） | 0.11.0 | MIT |
| Tmds.DBus.Protocol（`Avalonia.FreeDesktop` 的桌面门户依赖；文件管理器调用实际走 `busctl`） | 0.94.1 | MIT |
| Microsoft.Extensions.DependencyInjection.Abstractions | 8.0.0 | MIT |
| Microsoft.Extensions.Logging.Abstractions | 8.0.0 | MIT |
| Microsoft.IO.RecyclableMemoryStream | 3.0.1 | MIT |

各 MIT 组件的版权归其各自作者所有，完整许可证文本见对应 NuGet 包内的 `LICENSE` 文件
（<https://www.nuget.org/>）。MIT 许可证要点：允许复制、修改、合并、发布、再许可与销售，
但须在副本中保留版权与许可声明，且软件按“现状”提供、不附带任何担保。

## ANGLE（BSD-3-Clause）

```
Copyright 2018 The ANGLE Project Authors. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

    Redistributions of source code must retain the above copyright notice,
    this list of conditions and the following disclaimer.

    Redistributions in binary form must reproduce the above copyright notice,
    this list of conditions and the following disclaimer in the documentation
    and/or other materials provided with the distribution.

    Neither the name of TransGaming Inc., Google Inc., 3DLabs Inc. Ltd., nor
    the names of their contributors may be used to endorse or promote products
    derived from this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE
ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE
LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR
CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF
SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS
INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN
CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE)
ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE
POSSIBILITY OF SUCH DAMAGE.
```
