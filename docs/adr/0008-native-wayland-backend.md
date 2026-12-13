# ADR-0008:Linux 上启用 Avalonia 原生 Wayland 后端(实验性,回退 X11)

- **状态**:已采纳(实验性,2026-12-13)
- **修订**:更新 ADR-0005 的结论——后端仍由启动时统一决定、界面代码不分叉,但 Linux 上显式选择原生 Wayland 而非永远 X11。

## 背景

- ADR-0005 时 Avalonia 没有原生 Wayland 后端,`UsePlatformDetect()` 在 Linux 走 X11;niri 上 RandPlay 经 xwayland-satellite 以 X11 窗口运行。
- X11 路径的 `Activate()` 会被 satellite 翻译成 xdg-activation 令牌,niri 接受后把用户切到 RandPlay 所在工作区,导致后台快捷键打开的查看器窗口落在错误的工作区(调研:`docs/research/workspace-placement.md`)。
- 官方 `Avalonia.Wayland` 包(12.1.0 起,与 RandPlay 同版本线 12.2.1)提供原生后端;官方 12.1 博文标注实验性,`UsePlatformDetect()` 不会自动选用。后端无 xdg-activation 实现(`Activate()` 为空),上述劫持链路消失。调研:`docs/research/avalonia-wayland-backend.md`。

## 决定

1. `Program.cs` 使用 `UsePlatformDetect().UseWaylandWithFallback()`:Linux 优先原生 Wayland,不可用时回退 X11;非 Linux 平台该扩展原样返回,Windows 行为不变。
2. `RandPlay.App.csproj` 增加 `Avalonia.Wayland` 包引用(集中版本管理)。
3. Arch 包补运行时依赖:`wayland`(libwayland-client.so)、`libxkbcommon`、EGL 提供者(`mesa`),以及 X11 回退路径所需 `libx11`(此前亦未声明,一并补上)。
4. 界面代码不为后端分叉;`Window.Activate()`/最小化恢复在 Wayland 下退化为无害空操作,FR-4.7 已按此补注。

## 后果

- 实验性后端:已知 open issues(右键菜单位置 #22780、标题栏拖拽后右键卡 #22386)需在 niri 实测确认;IME 走 text-input-v3(niri 支持,fcitx5 待实测)。
- 最小化窗口的客户端恢复在 xdg-shell 层不可能;Wayland 下"带到前台"仅剩隐藏→重新显示(落当前工作区)。
- niri `prefer-no-csd` 下窗口无标题栏(自绘 CSD 被抑制),观感变化可接受。
- `TryGetPlatformHandle()`、`SetIcon`、`ShowTaskbarIcon` 在 Wayland 后端为空实现;本项目未依赖(Windows 热键走独立 message-only 窗口,不受影响)。
