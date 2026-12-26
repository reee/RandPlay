# ADR-0008:Linux 上启用 Avalonia 原生 Wayland 后端(实验性,回退 X11)

- **状态**:已采纳(实验性,2026-12-13)
- **修订**:更新 ADR-0005 的结论——后端仍由启动时统一决定、界面代码不分叉,但 Linux 上显式选择原生 Wayland 而非永远 X11。
- **修订(2026-12-13,采纳调研方案 b)**:Wayland 会话下(含回退到 X11 运行在 Wayland 上时)后台触发不再对主窗口发激活请求,从根上消除 X11 回退路径的劫持链路(`_NET_ACTIVE_WINDOW` → satellite 换 xdg 令牌 → niri 切到 RandPlay 工作区 → 查看器随之落到该工作区)。判定按桌面会话类型(`WAYLAND_DISPLAY`/`XDG_SESSION_TYPE`)而非窗口后端,见规格 FR-4.7 现行版本与 `docs/research/workspace-placement.md`。跳过的范围是整段 bring-to-front,连 Show/最小化恢复一并不做:隐藏或最小化窗口保持原状(X11 回退下 remap 同样会移动焦点,原生后端下最小化恢复本不可达成)。上游跟踪信号:若 Avalonia Wayland 后端将来实现 xdg-activation,重新评估 FR-4.7 是否恢复"尝试激活"。
- **修订(2026-12-26,审计)**:补全 Arch 包运行时依赖——Skia 需要 `fontconfig`/`freetype2`,X11 回退加载 `libXext`/`libXrandr`/`libXi`/`libXcursor`/`libXfixes`,libGL/libEGL 由 `libglvnd`/`mesa` 提供;此前只声明了 `libx11`。

## 背景

- ADR-0005 时 Avalonia 的原生 Wayland 后端(12.1 起存在)尚属实验性,`UsePlatformDetect()` 不会自动选用它,在 Linux 走 X11;niri 上 RandPlay 经 xwayland-satellite 以 X11 窗口运行。
- X11 路径的 `Activate()` 会被 satellite 翻译成 xdg-activation 令牌,niri 接受后把用户切到 RandPlay 所在工作区,导致后台快捷键打开的查看器窗口落在错误的工作区(调研:`docs/research/workspace-placement.md`)。
- 官方 `Avalonia.Wayland` 包(12.1.0 起,与 RandPlay 同版本线 12.2.1)提供原生后端;官方 12.1 博文标注实验性,`UsePlatformDetect()` 不会自动选用。后端无 xdg-activation 实现(`Activate()` 为空),上述劫持链路消失。调研:`docs/research/avalonia-wayland-backend.md`。

## 决定

1. `Program.cs` 使用 `UsePlatformDetect().UseWaylandWithFallback()`:Linux 优先原生 Wayland,不可用时回退 X11;非 Linux 平台该扩展原样返回,Windows 行为不变。
2. `RandPlay.App.csproj` 增加 `Avalonia.Wayland` 包引用(集中版本管理)。
3. Arch 包补运行时依赖:`wayland`(libwayland-client.so)、`libxkbcommon`、EGL 提供者(`mesa`)、Skia 字体依赖 `fontconfig`/`freetype2`、`xdg-utils`(`xdg-open` 的提供者,用于打开文件),以及 X11 回退路径所需 `libx11`、`libxext`、`libxrandr`、`libxi`、`libxcursor`、`libxfixes`(libGL/libEGL 由 `libglvnd`/`mesa` 提供;此前仅 `libx11` 被声明,其余一并补上)。
4. 界面代码不为后端分叉;`Window.Activate()`/最小化恢复在 Wayland 下退化为无害空操作,FR-4.7 已按此补注。
5. Wayland `app_id` 由应用显式注册为 `randplay`(经 `WaylandPlatformOptions.AppId` 设置),与桌面入口名称及二进制名一致(规格 §11);不依赖框架按可执行文件名推导。

## 后果

- 实验性后端:已知 open issues(右键菜单位置 #22780、标题栏拖拽后右键卡 #22386)需在 niri 实测确认;IME 走 text-input-v3(niri 支持,fcitx5 待实测)。
- 最小化窗口的客户端恢复在 xdg-shell 层不可能;Wayland 下"带到前台"仅剩隐藏→重新显示(落当前工作区)。
- niri `prefer-no-csd` 下窗口无标题栏(自绘 CSD 被抑制),观感变化可接受。
- `TryGetPlatformHandle()`、`SetIcon`、`ShowTaskbarIcon` 在 Wayland 后端为空实现;本项目未依赖(Windows 热键走独立 message-only 窗口,不受影响)。
