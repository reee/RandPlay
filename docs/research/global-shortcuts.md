# 调研:为 RandPlay 添加全局快捷键(Windows / niri Wayland)

调研日期:2026-12-13。一手来源:Microsoft Learn、Avalonia 源码(master,版本号 12.3.999-dev)、niri 源码与文档(master,commit `87b8944`,2026-12-12)、wayland-protocols / wlr-protocols 仓库、xdg-desktop-portal 规范、dotnet/runtime 源码。文中区分 **[事实]**(有官方文档/源码支撑,附链接)与 **[推断]**(基于事实的工程推理)。

## 结论摘要

1. **niri 上客户端不能"自行注册"全局快捷键** —— Wayland 没有标准的"注册全局快捷键"协议,niri 也没有实现任何此类协议(源码 grep `kglobalaccel` / `shortcutez` / `xx_hotkey` 均无命中)。**当前唯一可靠路径是在 niri 配置里让用户绑定按键并 `spawn` 一条命令**(`binds { Mod+R { spawn "randplay" "--open-random"; } }`)。[事实]
2. Wayland 侧正在变化,但都不可依赖(2026-12 时点):
   - niri 在 master 上实现了 **xdg-desktop-portal GlobalShortcuts**(经 xdg-desktop-portal-gnome),文档标注 "Since: next release",**尚未进入任何已发布版本**(最新 release v26.04,2026-04-25,无此功能)。[事实]
   - wayland-protocols 于 2026-09-09 新增 **experimental `xx-hotkey-v1`**(客户端注册全局热键),实验阶段且 niri 未实现。[事实]
   - `keyboard-shortcuts-inhibit`(旧称 wlr-shortcuts-inhibit)**不是**注册快捷键的协议,而是让合成器暂停自身快捷键(VM/远程桌面用),与常驻热键无关。[事实]
3. **Windows:标准做法是 `RegisterHotKey` + 消息-only 窗口(HWND_MESSAGE)+ 独立线程消息循环**,Microsoft 文档完整支持该模式;前提是进程已在运行,因此需要开机自启动来覆盖"未运行"场景。Avalonia 12 **没有**内置全局快捷键 API(事实,见下),但提供 `TryGetPlatformHandle()` 取 HWND 供 P/Invoke。[事实]
4. **单实例/IPC:** .NET `NamedPipeServerStream` 在 Linux 上的实现就是 Unix domain socket(运行时源码,socket 路径为 `$TMPDIR/CoreFxPipe_<name>`),Windows 上是真正的 named pipe —— 同一套代码跨平台可用。Avalonia 没有官方单实例 API,NuGet 上也没有 Avalonia 专用包;社区常用第三方库(`SingleInstanceCore`、`Meziantou.Framework.SingleInstance` 等)或手写 mutex/socket + 管道转发。[事实]
5. **对 RandPlay 的建议(见末节对比):** Wayland/niri 走"合成器配置绑定 + CLI `--open-random` + IPC 转发到运行中实例"(与 `functional-spec` FR-9.3 已预留的单实例转发动作一致);Windows 走"应用内 `RegisterHotKey`(HWND_MESSAGE 线程)+ 可选开机自启"。两边共用同一套单实例/命令转发层。

---

## niri 与 Wayland

### 1. niri 如何配置按键启动程序

niri 快捷键在配置的 `binds {}` 段声明,"每个绑定 = 一个热键 + 花括号内一个 action"。修饰键:`Ctrl`/`Control`、`Shift`、`Alt`、`Super`/`Win`、`ISO_Level3_Shift`(AltGr/Mod5)、`ISO_Level5_Shift`、`Mod`(TTY 下等于 Super,嵌套窗口下等于 Alt);触发键是 XKB keysym(用 `wev` 查)。[事实]

`spawn` action:"接受程序二进制路径作为第一个参数,后随程序参数",**不经过 shell**,每个参数必须单独加引号;不能展开环境变量或 `~`(仅程序名开头的 `~` 会被展开)。`spawn-sh`(since 25.08)等价于 `spawn "sh" "-c" "..."`,可用 shell 变量/管道。另有 `allow-when-locked=true` 属性(since 0.1.5)使绑定在锁屏时也生效。[事实]

```kdl
binds {
    Mod+T { spawn "alacritty"; }
    Super+Alt+L { spawn "swaylock"; }
    // 每条参数各自成引号:
    XF86AudioRaiseVolume { spawn "wpctl" "set-volume" "@DEFAULT_AUDIO_SINK@" "0.1+"; }
    // RandPlay 式用法(推断的写法,语法本身来自上面的文档示例):
    Mod+R { spawn "randplay" "--open-random"; }
}
```

来源:
- niri 文档 Key Bindings:https://niri-wm.github.io/niri/Configuration%3A-Key-Bindings.html (仓库内文件 `docs/wiki/Configuration:-Key-Bindings.md`)
- `spawn-sh` 进入 v25.08 的 release notes:https://github.com/niri-wm/niri/releases (tag v25.08)

### 2. niri 的协议支持:有没有"注册全局快捷键"的协议?

- **org.kde.kglobalaccel:不存在于 niri。** 对 niri master(2026-12-12,commit `87b8944`)全仓 grep:`kglobalaccel` 与 `shortcutez` 均 0 命中。[事实 — 源码 https://github.com/niri-wm/niri,`src/`]
  - kglobalaccel 是 KDE 专属:它由框架 `kglobalaccel`(`org.kde.kglobalaccel` D-Bus 接口,"global desktop keyboard shortcuts … independent of the focused window")提供,KWin 通过 `kglobalacceld` 集成(`src/globalshortcuts.cpp`,构建开关 `KWIN_BUILD_GLOBALSHORTCUTS`)。[事实]
  - 来源:https://invent.kde.org/frameworks/kglobalaccel (README);https://invent.kde.org/plasma/kwin/-/blob/master/src/globalshortcuts.cpp
- **niri 实现的相关协议只有 "keyboard-shortcuts-inhibit"(v25.02 加入)** —— 注意这是"抑制合成器快捷键",见下节。[事实 — release notes:https://github.com/niri-wm/niri/releases (tag v25.02);源码 `src/niri.rs` 引用 smithay `keyboard_shortcuts_inhibit`]
- **master 新增(未发布):GlobalShortcuts portal 支持。** niri 在 `src/dbus/gnome_shell.rs` 里实现了 GNOME Shell 的 GlobalShortcuts D-Bus 接口(`GlobalShortcutsPortalBinds`),由 xdg-desktop-portal-gnome 转发;官方文档页 Global Shortcuts 标注 "Since: next release",要求安装可用的 `xdg-desktop-portal-gnome` 以及 `gnome-control-center` 或 Dux Modular Shell ≥2.2(它们提供确认对话框、存储与配置 UI)。[事实]
  - 文档:https://niri-wm.github.io/niri/Global-Shortcuts.html
  - 源码:https://github.com/niri-wm/niri/blob/main/src/dbus/gnome_shell.rs
  - "最新已发布版本 v26.04(2026-04-25)的 release notes 中没有 GlobalShortcuts 条目" 经对 GitHub releases API 全文 grep 确认。[事实]
  - niri 的 portal 运行前提("portals require running niri as a session",推荐 `xdg-desktop-portal-gnome`):https://niri-wm.github.io/niri/Important-Software.html

### 3. Wayland 全局快捷键整体现状

**(a) 没有稳定标准协议。** wayland-protocols 仓库的 unstable / staging / stable 目录清单里与 "shortcut" 相关的只有 `unstable/keyboard-shortcuts-inhibit`;不存在客户端注册全局热键的稳定协议。[事实 — 目录清单:https://gitlab.freedesktop.org/wayland/wayland-protocols]

**(b) keyboard-shortcuts-inhibit(旧称 wlr-shortcuts-inhibit)是什么:** 协议描述原文:"This protocol specifies a way for a client to request the compositor to ignore its own keyboard shortcuts for a given seat, so that all key events from that seat get forwarded to a surface." 抑制对象绑定到 **surface + seat**,仅当该 surface 有键盘焦点时生效(用于虚拟机/远程桌面"吃掉"合成器按键)。**[结论/事实]它不能用于常驻(后台)全局快捷键**:它只是暂停合成器自己的绑定,不能注册新绑定,且随窗口失焦失效。
- XML:https://gitlab.freedesktop.org/wayland/wayland-protocols/-/blob/main/unstable/keyboard-shortcuts-inhibit/keyboard-shortcuts-inhibit-unstable-v1.xml (接口 `zwp_keyboard_shortcuts_inhibit_manager_v1`)
- 注:早期 wlroots 系文档称 "wlr-shortcuts-inhibit",上游化后归入 wayland-protocols 并去掉 `wlr` 前缀;独立的 wlr-protocols 仓库(https://gitlab.freedesktop.org/wlroots/wlr-protocols)文件清单中并无该 XML。[事实]

**(c) xdg-desktop-portal GlobalShortcuts(应用侧注册的正道,但依赖桌面环境):** 接口 `org.freedesktop.portal.GlobalShortcuts`(当前文档描述 version 2):应用先 `CreateSession`,再 `BindShortcuts`,触发时收到 `Activated`/`Deactivated` 信号;"These shortcuts are activated regardless of the focused state of the application window"。会话与应用绑定 —— **即信号只送达正在运行的应用进程,portal 不负责拉起应用**。[事实]
- 规范:https://flatpak.github.io/xdg-desktop-portal/docs/doc-org.freedesktop.portal.GlobalShortcuts.html
- **niri 支持情况:** 如上,master 已实现但 "Since: next release",v26.04 及以前不可用。[事实]

**(d) experimental `xx-hotkey-v1`:** wayland-protocols 于 2026-09-09 新增("xx-hotkey-v1: global hotkey protocol"),描述:"client-managed global hotkeys … A hotkey fires regardless of which surface holds keyboard focus",合成器保留仲裁/撤销权,不持久化绑定,明确标注实验阶段、"Exposing this protocol without an opt-in mechanism is discouraged"。niri master 未实现(grep `xx_hotkey` 0 命中)。[事实]
- XML:https://gitlab.freedesktop.org/wayland/wayland-protocols/-/blob/main/experimental/xx-hotkey/xx-hotkey-v1.xml
- 提交记录:同仓库 `experimental/xx-hotkey/`,commit 2026-09-09。[事实]

**(e) 全局键盘监听挂钩(hook)路线:** libuiohook 系库(如 SharpHook,319★,被一些 Avalonia 应用使用)在 Wayland 上"lacks several features and requires elevated privileges"(需要访问 evdev/uinput 一类特权),Wayland 下连鼠标绝对坐标都常拿不到。对普通桌面应用不可接受。[事实 — https://github.com/TolikPylypchuk/SharpHook README;示例 Avalonia 应用:https://github.com/BohushIT/HotkeyManager]

**[niri 上的最终结论]** 截至 2026-12:客户端**不能**在 niri 上自行注册全局快捷键;唯一可靠机制是合成器配置绑定(`binds { … spawn …; }`)。portal GlobalShortcuts 已在 master 落地,值得跟踪,但尚未发布、依赖 portal-gnome + gnome-control-center/DMS 的确认 UI,且只对**运行中**的应用生效。[事实+推断]

---

## Windows

### 1. RegisterHotKey / UnregisterHotKey / WM_HOTKEY 要点

来源:
- RegisterHotKey:https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey
- WM_HOTKEY:https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-hotkey
- UnregisterHotKey:https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-unregisterhotkey

[事实,均出自上述文档原文]
- 匹配是**系统级**的:"When a key is pressed, the system looks for a match against all hot keys. Upon finding a match, the system posts the `WM_HOTKEY` message to the message queue of the window with which the hot key is associated. **If the hot key is not associated with a window, then the WM_HOTKEY message is posted to the thread associated with the hot key.**"(即 `hWnd=NULL` 时消息进注册线程队列)
- **线程亲和:**"This function fails if you try to associate a hot key with a window created by another thread." —— 调 `RegisterHotKey` 的线程必须就是创建该窗口的线程。
- **冲突行为:**"Typically, RegisterHotKey also fails if the keystrokes specified for the hot key have already been registered for another hot key. However, some pre-existing, default hotkeys registered by the OS (such as PrintScreen …) may be overridden … when one of the app's windows is in the foreground." 同 `hWnd`+`id` 的旧热键会保留,须显式 `UnregisterHotKey`。
- **MOD_WIN:** "Keyboard shortcuts that involve the WINDOWS key are reserved for use by the operating system." —— Win 组合键系统保留,注册可能被已被占用的系统绑定抢先;选键要避开。[推断]实践中 Win+字母多数可用(系统未占用者),但必须处理注册失败并让用户换键。
- **MOD_NOREPEAT**(Vista+):自动重复不再连发 WM_HOTKEY。
- F12 永久保留给调试器;应用可用 id 范围 `0x0000–0xBFFF`。
- `WM_HOTKEY` 载荷:`wParam` = 热键 id;`lParam` 低位字 = MOD_* 修饰位,高位字 = 虚拟键码。
- `UnregisterHotKey`:`hWnd` 与 `id` 需与注册时一致;`hWnd=NULL` 对应无窗口关联的注册。

### 2. 消息-only 窗口(HWND_MESSAGE)+ 独立消息循环线程:可行

- 定义与创建:"A message-only window enables you to send and receive messages. It is not visible, has no z-order, cannot be enumerated, and does not receive broadcast messages. The window simply dispatches messages." 创建方式:`CreateWindowEx` 的 `hWndParent` 传 `HWND_MESSAGE`(也可用 `SetParent(HWND_MESSAGE)` 改造既有窗口)。[事实]
  - Window Types → Message-Only Windows:https://learn.microsoft.com/en-us/windows/win32/winmsg/window-features#message-only-windows
  - CreateWindowEx 参数文档(`HWND_MESSAGE`):https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-createwindowexa
- 组合可行性:把"创建 message-only 窗口 → 同线程 `RegisterHotKey(hwnd, …)` → 该线程 `GetMessage` 循环处理 `WM_HOTKEY`"放在一个专用工作线程上,完全满足文档的线程约束(注册线程=创建窗口线程);`WM_HOTKEY` 是被 post 到特定窗口/线程队列的消息,不属于 message-only 窗口收不到的"broadcast messages"。[事实(各前提均有文档)+推断(组合结论)]
- 该线程不需要任何 UI;退出时 `UnregisterHotKey` + `DestroyWindow`。[事实(文档 API 语义)]

### 3. Avalonia 12:无内置全局快捷键;原生句柄如何获取

- **Avalonia 的 HotKey/HotKeyManager 只是控件级、窗口内的输入**:文档 "Keyboard and hotkeys" 只描述 `HotKey` 属性与 `HotKeyManager.SetHotKey`,作用于焦点窗口内的控件;整站文档无"global/system-wide hotkey"能力。[事实 — https://docs.avaloniaui.net/docs/input-interaction/keyboard-and-hotkeys]
- **源码佐证:** 对 Avalonia master(12.3.999-dev)全仓 grep:`RegisterHotKey` 0 命中;`WM_HOTKEY = 0x0312` 仅在 Win32 interop 的常量表中定义(`src/Windows/Avalonia.Win32/Interop/UnmanagedMethods.cs` 第 812 行)且没有任何使用。GitHub issue 搜索 "system wide hotkey" 0 命中。[事实 — https://github.com/AvaloniaUI/Avalonia]
- **原生句柄:** `TopLevel.TryGetPlatformHandle()` 返回 `IPlatformHandle`(`Handle: IntPtr`、`HandleDescriptor: string?`);Windows 上 descriptor 为 `"HWND"`,Handle 即 `Hwnd`(Win32 `WindowImpl`:`public IntPtr Handle => _owner.Hwnd;`)。文档 "Native interop" 明确给出该用法与平台对照表。[事实]
  - https://github.com/AvaloniaUI/Avalonia/blob/master/src/Avalonia.Controls/TopLevel.cs (第 444 行)
  - https://github.com/AvaloniaUI/Avalonia/blob/master/src/Windows/Avalonia.Win32/WindowImpl.cs
  - https://github.com/AvaloniaUI/Avalonia/blob/master/src/Avalonia.Base/Platform/IPlatformHandle.cs
  - https://docs.avaloniaui.net/docs/app-development/native-interop
- **`HandleChanged` 事件在 Avalonia 12 中不存在**(全仓 grep `HandleChanged` 只有 `NativeControlHost.NativeControlHandleChanged`,是嵌入式原生控件的内部事件)。窗口句柄在 `Opened`(`TopLevel.Opened` 事件)之后才可用 —— 用 `Opened` 后调 `TryGetPlatformHandle()` 是文档语义下的自然做法。[事实(grep)+推断(时序)]
- **[推断]两条 P/Invoke 路线:**
  1. 不依赖 Avalonia 窗口:独立线程自建 message-only 窗口 + `RegisterHotKey`(上节模式),与 UI 线程解耦,最稳妥;
  2. 挂到 Avalonia 现有 HWND:`RegisterHotKey(hwnd, …)` 后 `WM_HOTKEY` 会进 Avalonia 主窗口 —— 但 Avalonia 未公开 WndProc 扩展点(公开文档只有 `TryGetPlatformHandle`,反射子类化非公开 API),不推荐。

---

## 单实例与 IPC(CLI 被快捷键拉起 → 命令转发给运行中的 GUI)

### .NET NamedPipe 在 Linux 上的实现

- 文档:`NamedPipeServerStream` 支持本机/跨网络命名管道,一个名字可被多客户端共享。https://learn.microsoft.com/en-us/dotnet/api/system.io.pipes.namedpipeserverstream
- **Linux 实现 = Unix domain socket(源码事实):** `src/libraries/System.IO.Pipes/.../PipeStream.Unix.cs`:`private static readonly string s_pipePrefix = Path.Combine(Path.GetTempPath(), "CoreFxPipe_");`("The pipe is created directly under Path.GetTempPath() with 'CoreFXPipe_' prefix");客户端 `NamedPipeClientStream.Unix.cs` 用 `new UnixDomainSocketEndPoint(_normalizedPipePath)` 连接。即 `\\.\pipe\<name>` 在 Linux 上落到 `$TMPDIR/CoreFxPipe_<name>` 的 UDS。[事实 — https://github.com/dotnet/runtime/blob/main/src/libraries/System.IO.Pipes/src/System/IO/Pipes/PipeStream.Unix.cs 及同目录 NamedPipeClientStream.Unix.cs]
- **[推断]注意点:** `TMPDIR` 可被环境变量改写,不同用户/会话下路径不稳定;对"固定名字找实例"的场景,要么接受默认映射(同用户环境通常稳定),要么绕过 NamedPipe 直接用 `System.Net.Sockets.UnixDomainSocketEndPoint`(可指定 XDG_RUNTIME_DIR 下的固定路径)+ 自管锁文件。Windows 端 NamedPipe 天然系统级、按名字寻址,无此问题。

### Avalonia 社区的单实例方案

- Avalonia 本身没有单实例 API,文档无相关条目。[事实 — docs.avaloniaui.net 全站无 single-instance 章节]
- NuGet 搜索 "avalonia single instance" **0 个包**;通用 .NET 库存在:`SingleInstanceCore`(≈14 万下载,"single instance applications on .NET Core/.NET 5")、`Meziantou.Framework.SingleInstance`、`HMBSbige.SingleInstance` 等(这类库的通行做法即 mutex/socket + 命令转发,见其 README)。[事实 — https://www.nuget.org/packages/SingleInstanceCore 等;检索 2026-12-13]
- **[推断]** RandPlay 无需引第三方库:`Program.cs`/`Startup/CommandLineOptions.cs` 已有 CLI 解析,规格 FR-9.3 已预留"`--open-random` 等待单实例与命令转发"的行为;实现层放 `RandPlay.Platform`(与 launcher 同层的 OS glue),Windows 用 NamedPipe,Linux 用 NamedPipe(UDS)或显式 `UnixDomainSocketEndPoint`。

### CLI 拉起 GUI 进程的环境注意点

**Wayland / niri:**
- Wayland 客户端靠 `WAYLAND_DISPLAY` 等环境变量连合成器。niri 在自身进程内 `env::set_var("WAYLAND_DISPLAY", socket_name)`、`XDG_CURRENT_DESKTOP=niri`、`XDG_SESSION_TYPE=wayland`、`NIRI_SOCKET`(以及启用 Xwayland 时的 `DISPLAY`),然后 `spawn` 把**合成器的完整环境快照**序列化传给子进程(`env::vars_os()` → spawnserver),并可附 `XDG_ACTIVATION_TOKEN`。因此 **niri 绑定 spawn 出来的 CLI 再 fork GUI 进程时,GUI 自动继承 WAYLAND_DISPLAY,可以正常连上 niri**。[事实 — 源码 https://github.com/niri-wm/niri/blob/main/src/main.rs (106–108, 213–233 行)与 src/utils/spawning.rs (192, 340–344 行);spawn 文档见上]
- **[推断]** 反之,若 RandPlay CLI 来自 systemd user service / SSH / 无会话环境的启动器,环境里没有 `WAYLAND_DISPLAY`,拉起的 GUI 将无法连接 Wayland;此类拉起应失败并提示,而非静默。
- **portal GlobalShortcuts 不会拉起未运行的应用**(信号只发给创建会话的运行中进程),所以在 niri 上若要"未运行时也能触发",仍只有 `spawn` 绑定一条路。[事实(portal 语义)+推断(对 RandPlay 的推论)]

**Windows:**
- `RegisterHotKey` 只在进程存活期间有效;进程退出即失效,未运行时无从注册。[事实(RegisterHotKey 文档语义)]
- **[推断]** 覆盖"未运行"场景只能靠开机常驻(注册表 Run 键 / 启动文件夹 / 计划任务登录触发),Windows 没有"系统帮你 spawn 绑定热键"的配置机制;niri 的 `binds`+`spawn` 模式在 Windows 无对等物。CLI→GUI 进程启动在 Windows 无环境依赖(不需要特殊变量),`Process.Start` 即可。

---

## 对 RandPlay 的可选方案对比

### 方案 A:合成器/系统绑定 + CLI + IPC 转发(niri 侧唯一可靠,Windows 不适用)

用户在 niri 配置加一行:

```kdl
Mod+R { spawn "randplay" "--open-random"; }
```

`--open-random`(规格已预留,`Startup/CommandLineOptions.cs` 已解析该 flag):若已有实例运行 → 连接管道/UDS,把"打开随机文件"命令转发过去并退出;否则作为 GUI 启动自己(继承 niri 环境,可直接连 Wayland)。

- 优点:Wayland 上零特权、零协议依赖、niri 官方支持的用法;实现小(CLI + IPC 层);顺带完成 FR-9.3 的单实例。
- 缺点:需要用户手动改 niri 配置(RandPlay 不能代劳,[事实]没有任何协议允许第三方注册);CLI 进程每次按键都要启动(~10ms 级,可接受);只覆盖 niri 用户,其他 Wayland 桌面各配各的(但都是"文档里写一行绑定"的同样思路)。

### 方案 B:应用内平台原生注册(Windows 的标准答案;Wayland 不可行)

Windows:常驻实例在专用线程上 `HWND_MESSAGE` + `RegisterHotKey`(MOD_NOREPEAT;Win 组合键可能撞系统保留;注册失败要报给用户)。Wayland:无可注册的接口 —— portal 版(niri master,未发布)需要 Tmds.DBus 类客户端 + 用户确认对话框 + portal-gnome/gnome-control-center/DMS 全套,且只对运行中实例生效;`xx-hotkey` 实验且无人实现;libuiohook/SharpHook 需要提权。[事实]

- 优点:Windows 体验最好(应用运行时任意焦点都触发,无需改系统配置)。
- 缺点:要求进程已在运行 → 必须捆绑"开机自启"选项;Wayland 侧没有对称实现,跨平台行为不一致。

### 方案 C(推荐):A+B 组合

- Windows → B:应用内 `RegisterHotKey` + 设置页"开机自启"开关;热键冲突时给可换键的错误提示(文案进 spec 附录 B)。
- niri/其他 Wayland → A:文档(或 parity-checklist)给一行 `binds` 示例;`--open-random` 的转发层两边共用(Windows 上它同时也是 B 之外的兜底:从资源管理器/命令行手动跑 `randplay --open-random` 能驱动已运行实例)。
- 跟踪 niri GlobalShortcuts portal 进入 release 后再评估是否加原生 portal 支持(收益:免改 niri 配置 + 覆盖 GNOME/KDE;成本:D-Bus 客户端与新依赖)。

### 实现落点(与现有代码对齐,供后续 spec/实现参考)

- 命令转发/单实例:`RandPlay.Platform`(新增 IPC 服务;Windows NamedPipe,Linux NamedPipe→UDS 或显式 `UnixDomainSocketEndPoint`),`Program.cs` 启动早期判断"已有实例→转发→退出"。
- Windows 热键线程:`RandPlay.Platform`(RegisterHotKey P/Invoke,`NativeMessageBox.cs` 同层的 winuser interop);句柄可不依赖 Avalonia 窗口;若将来要挂 Avalonia HWND,用 `TopLevel.TryGetPlatformHandle()`(Opened 后)。
- 设置项(UI 文案需走 spec 附录 B + LocKeys):Windows 热键启用/键选择、开机自启;niri 文档示例可进 `docs/spec/parity-checklist.md`。

## 附:全部来源

| # | 来源 | 用途 |
|---|---|---|
| 1 | https://niri-wm.github.io/niri/Configuration%3A-Key-Bindings.html | niri binds 语法、spawn/spawn-sh、allow-when-locked |
| 2 | https://niri-wm.github.io/niri/Global-Shortcuts.html | niri 对 portal GlobalShortcuts 的支持与依赖("Since: next release") |
| 3 | https://niri-wm.github.io/niri/Important-Software.html | niri 的 portal 配置要求 |
| 4 | https://github.com/niri-wm/niri/releases | v25.02 keyboard-shortcuts-inhibit;v25.08 spawn-sh;v26.04 无 GlobalShortcuts |
| 5 | https://github.com/niri-wm/niri (master, commit 87b8944, 2026-12-12) `src/dbus/gnome_shell.rs`、`src/main.rs`、`src/utils/spawning.rs` | 无 kglobalaccel/xx_hotkey;GlobalShortcuts portal 实现;spawn 环境与 WAYLAND_DISPLAY |
| 6 | https://gitlab.freedesktop.org/wayland/wayland-protocols | 协议目录清单(unstable/staging/stable/experimental) |
| 7 | https://gitlab.freedesktop.org/wayland/wayland-protocols/-/blob/main/unstable/keyboard-shortcuts-inhibit/keyboard-shortcuts-inhibit-unstable-v1.xml | inhibit 协议原文 |
| 8 | https://gitlab.freedesktop.org/wayland/wayland-protocols/-/blob/main/experimental/xx-hotkey/xx-hotkey-v1.xml | 实验性全局热键协议(2026-09-09) |
| 9 | https://gitlab.freedesktop.org/wlroots/wlr-protocols | wlr-protocols 文件清单(无 shortcuts-inhibit) |
| 10 | https://flatpak.github.io/xdg-desktop-portal/docs/doc-org.freedesktop.portal.GlobalShortcuts.html | portal GlobalShortcuts v2 规范 |
| 11 | https://invent.kde.org/frameworks/kglobalaccel 、https://invent.kde.org/plasma/kwin/-/blob/master/src/globalshortcuts.cpp | kglobalaccel 为 KDE 专属 |
| 12 | https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey | RegisterHotKey 全部要点 |
| 13 | https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-hotkey | WM_HOTKEY 载荷 |
| 14 | https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-unregisterhotkey | UnregisterHotKey |
| 15 | https://learn.microsoft.com/en-us/windows/win32/winmsg/window-features#message-only-windows | message-only 窗口定义 |
| 16 | https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-createwindowexa | HWND_MESSAGE 用法 |
| 17 | https://docs.avaloniaui.net/docs/input-interaction/keyboard-and-hotkeys | Avalonia 仅控件级热键 |
| 18 | https://docs.avaloniaui.net/docs/app-development/native-interop | TryGetPlatformHandle 与 HWND |
| 19 | https://github.com/AvaloniaUI/Avalonia/blob/master/src/Avalonia.Controls/TopLevel.cs 、src/Windows/Avalonia.Win32/WindowImpl.cs 、src/Windows/Avalonia.Win32/Interop/UnmanagedMethods.cs | 句柄 API;无 RegisterHotKey/HandleChanged;WM_HOTKEY 仅为未用常量 |
| 20 | https://learn.microsoft.com/en-us/dotnet/api/system.io.pipes.namedpipeserverstream | NamedPipe 语义 |
| 21 | https://github.com/dotnet/runtime/tree/main/src/libraries/System.IO.Pipes/src/System/IO/Pipes (PipeStream.Unix.cs、NamedPipeClientStream.Unix.cs) | Linux 下 named pipe = UDS,`CoreFxPipe_` 前缀 |
| 22 | https://www.nuget.org/packages/SingleInstanceCore 等(NuGet 检索) | 单实例第三方库;无 Avalonia 专用包 |
| 23 | https://github.com/TolikPylypchuk/SharpHook | 全局挂钩在 Wayland 需提权 |
