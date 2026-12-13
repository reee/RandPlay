# ADR-0003：Linux 上的全局快捷键采用"合成器绑定 + 单实例 IPC"

- **状态**：已采纳（2026-12-12）

## 背景

v1 在 Windows 上用 `RegisterHotKey` 注册全局快捷键。目标 Linux 环境是 **niri**（Wayland 合成器）。

已核实的事实：

- Wayland 的安全模型不允许客户端自行全局拦截按键，应用无法注册全局热键。
- XDG 桌面门户的 `GlobalShortcuts` 接口是标准替代方案，但目前只有 KDE 与 Hyprland 的门户后端实现；niri 可用的门户后端（`xdg-desktop-portal-gnome`、`-gtk`）均未实现。
- niri 设置 `XDG_CURRENT_DESKTOP=niri` 与 `NIRI_SOCKET`，支持在 `config.kdl` 的 `binds` 段为任意组合键绑定一条要执行的命令。

## 决定

1. 应用保持**单实例**，并提供命令行动作 `randplay --open-random`。
2. 已有实例在运行时，新进程通过本地 IPC 把动作转交给它，然后退出。
3. Linux 上的"全局快捷键"设置区改为说明面板：~~自动识别 niri~~，~~给出可直接复制的配置片段
   `Mod+R { spawn "randplay" "--open-random"; }`~~，~~并可一键打开配置文件~~。
   （修订 2026-12-13：不再提供"打开配置"按钮——Wayland 下各合成器的绑定入口均由用户自行掌握，见规格 FR-8.17 现行版本。同日再修订：说明面板不再按桌面环境分叉，片段统一为命令 `randplay --open-random`，见 FR-8.15/FR-8.16 现行版本。）
4. Windows 仍使用 `RegisterHotKey`（带 `MOD_NOREPEAT`）。
5. 不实现 X11 的 `XGrabKey`，也不接入 GlobalShortcuts 门户。

## 理由

- "合成器绑定 + 命令"是 Wayland 下唯一对所有合成器都可靠的做法，不依赖门户后端的实现进度。
- 单实例是这条路线的前提，同时也修复了 v1 多开时共用数据文件、第二个实例热键注册失败的问题。
- 配置片段的方式把"选哪个键"交还给合成器，避免应用与合成器各有一套快捷键配置而互相冲突。
- niri 的按键绑定在保存配置后自动生效，不需要应用做任何额外处理。

## 后果

- Linux 上的首次配置比 Windows 多一步（把片段粘进配置文件），设置界面需要承担引导职责。
- 由后台命令触发的操作无法保证把窗口带到前台（Wayland 防抢焦点），因此所有提示都必须是非模态的。
- 若日后 niri 可用的门户后端实现了 GlobalShortcuts，可以在 `RandPlay.Platform` 中新增一个实现而不影响核心逻辑。
