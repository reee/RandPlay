# ADR-0004：Linux 界面后端的默认值与切换方式

- **状态**：已被 [ADR-0005](0005-unified-ui-backend.md) 取代（2026-12-12）：应用不再提供后端开关，窗口后端统一交给 Avalonia 自动选择。
- **原待定项**（已作废）：`auto` 在 Linux 上默认走 X11 还是原生 Wayland。

## 背景

Avalonia 12 在 Linux 上有两个窗口后端：

| 后端 | 包 | 状态 |
|---|---|---|
| X11 | `Avalonia.X11`（经 `Avalonia.Desktop` 自动引用） | 稳定，Linux 上的默认后端；Wayland 会话中通过 xwayland-satellite 运行 |
| Wayland | `Avalonia.Wayland`（12.1 起） | **实验性**，需显式启用；EGL 渲染，支持鼠标、触摸、键盘、剪贴板、拖放 |

12.2.1 提供 `UseWaylandWithFallback()`：Wayland 可用时使用 Wayland，否则回退到此前配置的后端。官方资料未点名支持 niri。

## 决定

- 应用始终引用 `Avalonia.Wayland`，由启动参数决定是否启用：
  - `--backend x11`（或 `auto` 的当前行为）：仅 `UsePlatformDetect()`。
  - `--backend wayland`：`UsePlatformDetect().UseWaylandWithFallback()`。
- 环境变量 `RANDPLAY_BACKEND` 便于写进合成器的启动配置：命令行未给出 `--backend` 时它与 `--backend` 等价；命令行显式给出时（含 `auto`）以命令行为准（功能规格 FR-9.6）。
- "关于"对话框显示实际使用的后端，便于反馈问题。
- **默认值在骨架阶段的 niri 实测后确定**，验证项：启动与渲染、分数缩放下的清晰度、中文字体、门户文件选择器、窗口装饰（niri 不提供服务端装饰时是否有可用的关闭按钮）、剪贴板、稳定性。

## 理由

- Wayland 后端是实验性的，把它设为默认之前需要真实环境的数据。
- niri 可自动拉起 xwayland-satellite，X11 路线在当下是确定可用的兜底。
- 把选择权留给启动参数，用户无需重新构建即可在两种后端之间切换。

## 后果

- 在默认值确定之前，Linux 用户可能需要通过 xwayland-satellite 运行，此时 X11 应用的缩放表现取决于 xwayland-satellite 与合成器的版本。
- 一旦实测通过，`auto` 在 Wayland 会话中的默认值改为 `wayland` 只需改动一处。

## 实测记录

（待骨架阶段填写：日期、Avalonia 版本、niri 与 xwayland-satellite 版本、各项结论、最终默认值。）

注（2026-12-13）：该填写计划已随本 ADR 被取代，实际实测记录见 `docs/research/avalonia-wayland-backend.md`。
