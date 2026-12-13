# 调研:Avalonia 原生 Wayland 后端的可行性(切换评估)

调研日期:2026-12-13。承接 `docs/research/workspace-placement.md`(落位问题根因)与 ADR-0004/0005。一手来源(均已核对原文/源码):

| 来源 | 版本 |
|---|---|
| Avalonia 源码 | release/12.2.1 tag(nuspec 记录的 commit `f82550b9`);master(2026-12-13 拉取) |
| nuget.org | `Avalonia.Wayland` 包页与 NuGet 搜索 API;本地 `~/.nuget/packages` 缓存 |
| Avalonia 官方博客 | release-12-1 发布博文 |
| GitHub issues | `AvaloniaUI/Avalonia` label `area-wayland`(开放 9 / 关闭 3) |
| niri 源码与 wiki | master(2026-12-13);已发布 v26.04 |
| xdg-shell 协议 | wayland.app 镜像的 xdg-shell XML |
| RandPlay 自身 | `Directory.Packages.props`、`packaging/arch/PKGBUILD.in`、`src/RandPlay.App/Views/*` |

## 结论摘要

1. **可以切换,成本一行:** Avalonia 有官方原生 Wayland 后端,NuGet 包 `Avalonia.Wayland`(owner `avaloniaui`,12.1.0 起随主线发布,最新 12.2.1,与 RandPlay 现用版本同线)。启用方式是加包引用后在 AppBuilder 链上追加 `.UseWayland()` 或 `.UsePlatformDetect().UseWaylandWithFallback()`(后者 Linux 上 Wayland 初始化失败自动回退 X11,非 Linux 原样返回)。[事实]
2. **"自动选择"的说法仍然成立,但不是"无法切换":** 12.2.1 与 master 的 `Avalonia.Desktop` 都不引用 `Avalonia.Wayland`,`UsePlatformDetect()` 在 Linux 永远 `UseX11()`;官方博文原话 "This new backend is considered experimental, so it isn't picked up by `UsePlatformDetect()` yet"。所以 ADR-0005 "没有后端开关、由 Avalonia 自动选择" 对**当前行为**是准确的;但切换 API 早已存在(ADR-0004 当年引用的 `UseWaylandWithFallback()` 与今天源码一致,并非臆造),要切原生 Wayland 必须重新引入包引用与显式调用 → 需修订/取代 ADR-0005(其"后果"一节已预告"如果将来必须强制原生 Wayland,需要重新引入开关并另立 ADR")。[事实]
3. **换后端能消除 RandPlay 自己发起的工作区劫持,从而让查看器落在当前工作区:** 12.2.1 tag 源码里 Wayland 后端 `Activate()` 是空实现,`Show()` 忽略 activate 参数,整个后端没有绑定/使用 xdg-activation(全目录检索无命中;master 检索 `XdgActivation`/`xdg_activation` 亦 0 命中)。RandPlay 的 `BringMainWindowToFront` 在原生 Wayland 下只剩"隐藏→重新 map"一种效果,不再发任何激活请求 → niri 的"激活=切到 RandPlay 工作区 A"链路不复存在,查看器 map 时激活工作区仍是 B → 落 B。[事实(后端源码)+ 事实(前文 niri 落位机制)+ 推断(组合效果)]
4. **但它不是对 FR-4.7 的完整替代:** 原生 Wayland 下最小化恢复在客户端**永远做不到**(xdg-shell 没有 unset-minimize 请求,后端 `WindowState.Normal` 分支也不发任何请求),"带到前台"只剩"未显示时重新 map(且会落到当前工作区 B)"。spec 仍需按平台改写 FR-4.7/FR-9.2 措辞(与前文推荐的方案 b 一致);切换后端不改变这个结论,只是让"方案 b"成为事实上的默认行为。[事实 + 推断]
5. **代价与风险集中在实验性本身:** 官方定性 experimental;`area-wayland` 开放 issue 9 个(无崩溃级,有与 RandPlay 直接相关的:drawn decorations 下右键菜单错位 #22780——RandPlay 最近文件列表带 ContextMenu;窗口图标/任务栏 entry 不支持;无 AT-SPI 无障碍;无法探测 fallback 后实际后端 #21898)。打包需在 Arch 上补运行时依赖(libwayland、libxkbcommon、EGL/GL)。Windows 零影响有源码保证(非 Linux 直接原样返回)。[事实]

## 后端存在性与启用方式

### 包与版本

- [事实] `Avalonia.Wayland` 在 nuget.org 由官方 owner `avaloniaui` 发布,版本序列 12.1.0 → 12.1.6 → 12.2.0 → 12.2.1(2026-12-01 更新,下载 11,706)。12.2.1 的依赖:`Avalonia >= 12.2.1`、`Avalonia.FreeDesktop >= 12.2.1`、`NWayland >= 0.11.0`(NWayland 是 Avalonia 维护的 .NET Wayland 绑定库,自身 NuGet 依赖为空)。https://www.nuget.org/packages/Avalonia.Wayland
- [事实] 本地缓存核实:`~/.nuget/packages` 里的 avalonia* 包只有 `avalonia / avalonia.desktop / avalonia.x11 / avalonia.freedesktop(.atspi) / avalonia.win32 / avalonia.native / avalonia.skia / avalonia.harfbuzz` 等,**没有任何 Wayland 后端包**。`avalonia.desktop/12.2.1/avalonia.desktop.nuspec` 的依赖清单 = `Avalonia.Native, Avalonia, Avalonia.X11, Avalonia.HarfBuzz, Avalonia.Skia, Avalonia.Win32`(net8.0/net10.0 两组相同)。RandPlay 仅引用 `Avalonia`/`Avalonia.Desktop`/`Avalonia.Themes.Fluent2`(`Directory.Packages.props`),因此当前 Linux 运行时必然是 X11——与 workspace-placement.md §5 一致。
- [事实] master 的 `src/Avalonia.Desktop/Avalonia.Desktop.csproj` 与 12.2.1 tag 完全一致,仍不含 `Avalonia.Wayland` 的 ProjectReference;`UsePlatformDetect()`(`src/Avalonia.Desktop/AppBuilderDesktopExtensions.cs`,12.2.1)在 Linux 分支只调 `LoadX11(builder)`。**即 12.2.1 与 master 都不会自动选 Wayland。**
- [事实] 12.2.1 tag 的 `src/Avalonia.Wayland/Avalonia.Wayland.csproj` 存在,`PackageReference Include="NWayland"`,即官方仓库内维护、独立发布。

### 启用 API(12.2.1 tag 即有,与 master 相同)

`src/Avalonia.Wayland/AvaloniaWaylandPlatformExtensions.cs`:

- `UseWayland()`:无条件使用 Wayland 后端(选项经 `WaylandPlatformOptions` 注册)。
- `UseWaylandWithFallback()`:须接在 `UseX11()`/`UsePlatformDetect()` 之后;Linux 上 `WaylandPlatform.TryInitialize` 失败则打 warning 日志并执行先前配置的后端(fallback);**非 Linux 直接原样返回 builder,不做任何事**。官方示例 `samples/ControlCatalog.Desktop/Program.cs` 的写法即 `.UsePlatformDetect().UseWaylandWithFallback()`。
- `WaylandPlatformOptions`:`AppId`(默认取入口程序集名,RandPlay 即 `RandPlay`,经 `xdg_toplevel.set_app_id` 设置)、`WlDisplayName`/`DisplayFd`、`EnableReconnects`(默认开,合成器重启后自动重连)、`ForceDrawnDecorations`(experimental,强制走 CSD 路径)、`GlProfiles`、`UseDmabufSwapchain`、`UsePartialPresentation`、`UseGLibMainLoop`。

### 官方成熟度表述

- [事实] 12.1.0 发布博文(https://avaloniaui.net/blog/release-12-1):后端"has graduated from private preview",但 "This new backend is **considered experimental**, so it isn't picked up by `UsePlatformDetect()` yet";启用指引=引用 `Avalonia.Wayland` 并调 `UseWayland()`;渲染走 EGL(可选 dmabuf);roadmap 提到 KDE 向的 global app menu、**window icons**、blur-behind 是"planned as follow-ups"(即窗口图标当时不支持,现在源码仍是 no-op,见核对表)。
- [事实] 12.1.0 release notes 含 4 条 Wayland 新特性 + 多条 "X11/Wayland" 共享修复;此后 12.1.2/12.1.3/12.1.4/12.1.5/12.2.1 各有 1–3 条 Wayland 条目——维护活跃但未宣布稳定。
- [事实] ADR-0004 里"12.2.1 提供 `UseWaylandWithFallback()`"的说法与源码相符;ADR-0005 删除的是包引用与 `--backend` 开关,不是 Avalonia 能力本身。AGENTS.md/ADR-0005 的"没有后端开关"是 RandPlay 的产品决定;作为对 Avalonia 的描述则不准确(Avalonia 一直有显式 API)。

## 功能完备性核对表(12.2.1 tag 源码,面向 niri)

RandPlay 用到的能力逐项(源码路径相对 `src/Avalonia.Wayland/`):

| 能力 | 状态 | 依据 |
|---|---|---|
| 窗口创建/Show/map | ✅ | `WindowImpl.cs:179-191` `Show()` 创建 sink 并唤醒渲染循环;必需 global:`wl_shm`/`wl_compositor`/`xdg_wm_base`(`Server/Transient/WaylandGlobals.cs:142-144`) |
| `Activate()` | ❌ 空实现 | `WindowImplBase.cs:89` `public void Activate() { }`;类注释把 Activate 列入 "no-op platform methods that Wayland doesn't support" |
| 最小化请求 | ✅(仅请求) | `WindowImpl.cs:224-225` `WindowState.Minimized → proxy.SetMinimized()`(xdg_toplevel.set_minimize) |
| 最小化恢复 | ❌ 协议与后端都不支持 | xdg-shell 无 unset-minimize 请求,协议原文 "There is no way to know if the surface is currently minimized, nor is there any way to unset minimization on this surface"(https://wayland.app/protocols/xdg-shell);`WindowImpl.cs:208-213` `WindowState.Normal` 只处理 maximized/fullscreen。只能由 niri 侧动作(unminimize)恢复 |
| 标题栏/装饰 | ✅ 双路 | 绑定 `zxdg_decoration_manager_v1`(可选,`WaylandGlobals.cs:164`);无该 global 或协商 CSD → `NeedsManagedDecorations=true`,Fluent2 自带 drawn decorations(存在 `Fluent2WindowDrawnDecorationsTests`)。niri 默认(未设 `prefer-no-csd`)不发布 decoration global(源码注释:因 SDL2 bug 对 CSD 隐藏 global,`src/niri.rs:2040-2043`)→ Avalonia 自绘标题栏(关闭/最小化按钮可用);设了 `prefer-no-csd` → SSD,`WindowImpl.cs:254-263` 接受 → **无标题栏**(niri 只画边框/焦点环,wiki Configuration:-Miscellaneous.md §prefer-no-csd) |
| Fluent 2 渲染 | ✅ | EGL WSI 默认交换链(dmabuf 需开),`WaylandGlobals.cs` 尾部 + `WaylandEglWsiPlatformGraphics`;软渲染路径存在但有性能 issue #22807 |
| 剪贴板 `TextSetAsync` | ✅ | `Clipboard/WaylandClipboardImpl.cs` 实现 `IOwnedClipboardImpl`,global `wl_data_device_manager`(`WaylandGlobals.cs:146`);无 primary-selection |
| 中文 IME | ⚠️ 仅 text-input-v3 | 绑定 `zwp_text_input_manager_v3`(`WaylandGlobals.cs:150`,`Server/Transient/WaylandTextInputV3.cs`);无 input-method-v2(仅 portal 场景无关)。niri 同时支持 text-input-v3 与 input-method-v2(`src/niri.rs:335-336`);fcitx5 走 text-input-v3 应可用、纯 IBus 路线未验证——**需实测** [推断] |
| HiDPI/分数缩放 | ✅ | `fractional_scale`+`viewporter` 绑定(`WaylandGlobals.cs:148-149`);niri 支持分数缩放(源码 `src/utils/scale.rs`)。注意 open issue #22834(niri + DPI>1 下 `RenderTargetBitmap` 裁切阴影内容,RandPlay 不用 RTB) |
| 窗口图标 | ❌ | `WindowImpl.cs:284` `SetIcon() {}` 空实现;`ShowTaskbarIcon() {}` 空。`MainWindow.axaml:8` 的 `Icon="/Assets/RandPlay.ico"` 在 Wayland 下无效;应用图标只剩 desktop entry(`packaging/arch/randplay.desktop`)+ app_id `RandPlay`,launcher/任务栏按 entry 显示 |
| `TryGetPlatformHandle` | ❌ 返回 null | `WindowImplBase.cs:53` `public IPlatformHandle? Handle => null;`;#22223 是开放请求。RandPlay 源码不引用 `TryGetPlatformHandle`(grep 无命中),Windows 热键走 RegisterHotKey,不受影响 [事实+推断] |
| XAML 加载 / AVLN3001 | 无关 | 窗口后端在 `IWindowingPlatform` 层之下,编译期 XAML 加载与后端选择无交互;AVLN3001 语境(无参构造器、不用运行时 loader)不受后端切换影响 [推断] |
| 窗口位置/`PointToScreen` | ❌(Wayland 本质) | `Position => default`、`Move() {}`(`WindowImpl.cs:320` "Not supported by Wayland");RandPlay 不读窗口位置 [事实] |
| 文件对话框(portal) | ✅(带降级) | `WindowImpl.cs:114-134`:先试 DBus portal(经 `zxdg_exporter_v2` 给父窗口句柄),失败回退 `ManagedStorageProvider`;Settings 窗口文件选择器可用,观感取决于 portal 实现 |
| 拖放/右键菜单/ContextFlyout | ⚠️ 可用但有 open bug | 拖放有 `WindowImplBase.DragDrop.cs`;#22780(drawn decorations 下 context menu 开在指针左上)、#22386(`BeginMoveDrag` 后左键卡住)两条 open issue 与 RandPlay 的 `ListBox.ContextMenu`(`MainWindow.axaml:160-172`)和标题栏拖拽直接相关 |
| 无障碍(AT-SPI) | ❌ | #22696 open:Wayland 后端无 AT-SPI。X11 路径有 `Avalonia.FreeDesktop.AtSpi` 包在缓存里;切换后失去(屏幕阅读器场景)[事实] |

## 对落位问题的影响

对照 workspace-placement.md 的时间线(t2 激活劫持 → t4 查看器 map 落位):

1. **劫持链路消失。** 原生 Wayland 下 RandPlay 窗口是 Wayland 客户端,不再经 xwayland-satellite;`Activate()` 空实现、`Show(activate:…)` 忽略参数、后端从未绑定 xdg-activation global → RandPlay **发不出任何激活请求**,niri 不会因 RandPlay 切工作区。t4 时激活工作区保持 B → 查看器落 B,且 niri 默认 Smart 策略还会聚焦查看器。[事实(源码)+ 推断(组合行为,与 workspace-placement.md §niri-2 一致)]
2. **`BringMainWindowToFront` 在该后端剩余语义:**
   - 窗口可见且未最小化:三行代码全部无效(Show 已映射、Activate 空)→ 什么都不发生;
   - 窗口最小化:`WindowState=Normal` 不发任何协议请求(见核对表)→ **无法恢复**,只能用户在 niri 里恢复;
   - 窗口被隐藏:`Show()` 重新创建 sink → 窗口 re-map → 按 niri 落位规则落在**当时(=当前)工作区 B**,还被 Smart 聚焦。RandPlay 自己反而被"带到"了 B(可接受,甚至更符合直觉)[推断(基于后端 Show 实现+niri map 落位规则)]。
   所以 FR-4.7 的"尝试带到前台"在该后端只剩"未显示时重新 map";最小化恢复、跨工作区聚焦都做不到。spec 仍需按 workspace-placement.md 推荐的 b 方案改写 FR-4.7/FR-9.2——**换后端不豁免措辞修订**,只是让实现里"Wayland 分支跳过 BringToFront"变得近乎多余(跳过与否效果几乎相同,显式跳过仍更清晰)。[事实 + 推断]
3. **与令牌方案(d)的关系不变:** 后端不支持 xdg-activation,RandPlay 无法消费/转发 `XDG_ACTIVATION_TOKEN` 来保证查看器聚焦;"保聚焦"只能继续依赖 niri 的 Smart 默认。将来若 Avalonia 实现 xdg-activation,才需重新评估(roadmap 博文未提 activation)。[事实(现状)+ 推断(未来)]
4. **"仅换后端"是否解决落位?** 对已观察到的问题(查看器落 A):是——A 劫持不复存在。但它是以"激活能力被砍光"为代价的,且若未来 Avalonia 补上 xdg-activation 且 RandPlay 沿用现状代码,劫持会回来。结论与 workspace-placement.md 推荐一致:**行为层仍需按 b 方案显式化**,换后端只是顺带收益。[推断]

## 风险与代价

- **官方定性:** experimental(见上);建议形态 `.UsePlatformDetect().UseWaylandWithFallback()` 保证非 Wayland 会话/初始化失败自动回 X11。[事实]
- **open issues(label `area-wayland` 共 9 开 / 3 关,检索于 2026-12-13):**
  - #22780 drawn decorations 下 context menu 位置错(命中 RandPlay 最近文件列表右键);
  - #22386 `BeginMoveDrag` 后鼠标键状态 bug(命中 CSD 标题栏拖拽);
  - #22807 软渲染每帧全损区(无 GPU/EGL 才触发);
  - #22696 无 AT-SPI;#22193 MainWindow 创建时 `Screens` 未就绪(RandPlay 不用 `Screens`,grep 无命中);#21898 无法探测 fallback 后实际后端(ADR-0004 想要的"关于里显示后端"目前做不到);#22944 layer-shell 请求;#23076 IsPrimary 指针文档;#22223 暴露 wl_surface。无崩溃类;另 #22834(niri+DPI>1,`RenderTargetBitmap`)。[事实]
- **装饰策略风险:** 用户设 niri `prefer-no-csd` 时 RandPlay 走 SSD → 无标题栏(无关闭按钮,只剩 niri 键绑定);默认配置则 Avalonia 自绘标题栏,观感与现在 X11 的 SSD 标题栏不同。需要在 parity checklist 里加两条实测。[事实(协议协商代码+niri wiki)+ 推断(用户观感)]
- **图标/任务栏:** 窗口图标不支持;`app_id=RandPlay` 由 options 默认注入,配合现有 `randplay.desktop` 可在 launcher/规则里匹配;X11 时代 satellite 写的 WM_CLASS 换成原生 app_id,语义更干净。[事实]
- **IME:** text-input-v3 路线在 fcitx5 下预期可用,IBus 未验证;必须实测中文输入(ADR-0004 实测清单里本来就有这条)。[推断]
- **打包(Arch PKGBUILD.in 现仅 `depends=('dotnet-runtime' 'hicolor-icon-theme')`):** 原生 Wayland 运行时 P/Invoke `libwayland-client`(NWayland `src/NWayland/Interop/LibWayland.cs`)、`libxkbcommon`(`Server/Interop/XkbCommonNativeMethods.cs`)、`libEGL.so.1`(`Server/Transient/Rendering/WaylandEgl*.cs`);需补 `libwayland`、`libxkbcommon`、`libglvnd/mesa`(或注明 GPU 驱动)依赖。顺带:现 PKGBUILD 也未声明 X11 路线的 libX11 等依赖,切换时应一并核对。[事实(DllImport)+ 推断(依赖写法)]
- **Windows 端零影响:** `UseWaylandWithFallback` 非 Linux 原样返回(`AvaloniaWaylandPlatformExtensions.cs` 首行 `if (!OperatingSystem.IsLinux()) return builder;`);新增的 `Avalonia.Wayland` 程序集在 Windows 上只是躺在 deps.json 里不执行 [事实(代码)+ 推断(不执行)]。
- **代码/文档改动量(若采纳):** csproj 一个 `PackageReference` + `Directory.Packages.props` 一行、AppBuilder 一行(`Program.cs`/`App` 组合处)、ADR-0005 修订(其"后果"已预告路径)、spec FR-4.7/FR-9.2 措辞(与 workspace-placement.md 方案 b 共用同一次修订)、PKGBUILD 依赖、parity-checklist 增加 Wayland 后端各条。约 5 个文件,无业务逻辑改动。[推断]

## 建议下一步

1. **不单独为落位问题换后端**:落位问题的最小正确修复仍是行为层的 b 方案(Wayland 上不发激活请求)。换后端后 `Activate()` 本就无效,两条改动不冲突,做 b 是前提,换后端是可选增益。[推断]
2. **若要试,按可回退形态试**:`Avalonia.Wayland` 12.2.1 + `.UsePlatformDetect().UseWaylandWithFallback()`,保持 X11 兜底;实测清单直接复用 ADR-0004 第 38 行列的项(启动/渲染、分数缩放、中文字体+中文输入、portal 文件选择器、niri 默认与 `prefer-no-csd` 两种装饰形态、剪贴板、稳定性/合成器重启重连),再加本表标 ⚠️/❌ 的行(右键菜单位置、标题栏拖拽后右键、最小化恢复不可用、窗口图标)。[推断(汇总上文事实)]
3. **决策记录**:若实测通过并切换,修订 ADR-0005(或新开 ADR 取代),写明"Linux 上 Wayland 优先、X11 兜底"的选择与理由;同时把 workspace-placement.md 推荐的 FR-4.7/FR-9.2 措辞修订合并进同一批 spec 变更,避免两份文档漂移。[推断]
4. **跟踪上游信号**:Avalonia `area-wayland` 标签、blog 是否把后端标为 stable、xdg-activation 是否进入后端(roadmap 现未排期)。若将来实现 xdg-activation,再评估 FR-4.7 是否恢复"尝试激活"+ 是否采纳令牌转发(d)。[推断]
