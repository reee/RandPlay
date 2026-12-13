# ADR-0005：统一使用 Avalonia 自动选择的窗口后端

- **状态**：已采纳（2026-12-12）；取代 [ADR-0004](0004-linux-windowing-backend.md)。其中"窗口后端由框架自动检测（Linux 走 X11）"的结论已被 [ADR-0008](0008-native-wayland-backend.md)（2026-12-13）更新：Linux 优先原生 Wayland、回退 X11；"不提供后端开关、界面不为后端分叉"仍然有效。

## 背景

ADR-0004 为 Linux 保留了 `--backend x11|wayland` 开关，并引用了实验性的 `Avalonia.Wayland` 包。骨架阶段之后确定：应用是纯粹的 .NET / Avalonia 应用，把平台窗口后端的差异暴露成启动参数，只会增加参数、文档与测试的负担；而 `Avalonia.Wayland` 仍是实验性的，官方也没有点名支持 niri。

## 决定

- 删除 `--backend` 参数与 `RANDPLAY_BACKEND` 环境变量，删除 `Avalonia.Wayland` 包引用与相关切换代码。
- 启动时只调用 `UsePlatformDetect()`，窗口后端完全交给 Avalonia（Windows 上为 Win32；Linux 上由框架在会话中选择）。
- 不提供后端选择开关，也不在任何界面元素中暴露后端名称（后端由 Avalonia 自动选择，见功能规格 §8.1）。
- 命令行只保留 `--data-dir`、`--version`、`--help` 与动作参数；`--backend` 按未知参数处理。

## 后果

- niri（Wayland）上运行时依赖 Avalonia 自身的后端选择；如果将来必须强制原生 Wayland，需要重新引入开关并另立 ADR。
- 启动参数、文档与测试都更简单，不再有后端解析相关的用例。
- 一旦 Avalonia 提供稳定的 Wayland 自动检测，无需任何改动即可受益。
