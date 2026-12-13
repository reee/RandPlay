# 调研:随机打开的文件窗口落在 RandPlay 所在工作区(niri / Wayland)

调研日期:2026-12-13。一手来源(均已核对源码/原文):

| 来源 | 版本 |
|---|---|
| niri 源码与 wiki | master @ `87b8944`(2026-12-12);最新已发布 tag **v26.04** |
| xwayland-satellite 源码 | master @ `d3b6293`(2026-12-12) |
| smithay 源码 | master @ `385347e`(2026-12-09) |
| Avalonia 源码 | master @ `69dc1c1`(2026-12-11;RandPlay 实际引用的是 release 12.2.1,结论中对两者都标注) |
| wayland-protocols | main @ `18c75ca`(`xdg-activation-v1` 已进 staging) |
| xdg-utils | master @ `e6236d6`(2026-11-21) |
| GTK | main @ `bc1e3d6` |
| qtwayland | main @ `fedaa3a` |

场景:RandPlay 在 niri 工作区 A;用户在工作区 B 按 niri 绑定触发 `randplay --open-random`;已有实例经 IPC 收到动作后先 `BringMainWindowToFront`(恢复/Show/Activate,`src/RandPlay.App/App.axaml.cs:98,116,121-134`)再经 `xdg-open` 打开随机文件(`src/RandPlay.Platform/Launching/XdgOpenLauncher.cs`)。观察:查看器窗口落在 A 而非 B。

## 结论摘要

1. **落位发生在窗口 map 时,默认落在"当时激活的工作区"。** niri 在 toplevel 首次 commit(map)那一刻决定落位:无窗口规则时目标是"当前激活显示器的当前激活工作区"。任何在 map 之前把焦点/激活工作区挪到 A 的操作,都会让新窗口落到 A。[事实,niri 源码]
2. **RandPlay 目前在 niri 上是 X11 窗口,经 xwayland-satellite 接入。** `Avalonia.Desktop` 12.x 不引用 `Avalonia.Wayland` 后端,而 RandPlay 只引用 `Avalonia`/`Avalonia.Desktop`(`src/RandPlay.App/RandPlay.App.csproj`),因此 `UsePlatformDetect()` 在 Linux 走 X11;niri 自 25.08 起自动拉起 xwayland-satellite。[事实,Avalonia csproj + niri 文档]
3. **"把主窗口带到前台"在 niri 上的真实链路是:** Avalonia X11 `Activate()` → `_NET_ACTIVE_WINDOW` → xwayland-satellite 把它翻译成 **xdg-activation 令牌**(用它自己见过的最近键盘 serial)→ niri 校验 serial 新鲜度;**接受时 → `activate_window()`:聚焦该窗口并切换到它所在的工作区 A**。[事实,三方源码]
4. **根因(时序):** `BringMainWindowToFront` 先于 `xdg-open`;激活跳转是一次协议往返(毫秒级),查看器启动是进程级(数百毫秒起),所以查看器 map 时激活工作区早已是 A → 落到 A。且 niri 对无令牌新窗口的默认策略是"Smart=照常聚焦",落位与聚焦都跟随当时的激活工作区。[事实(机制)+ 推断(用户观察即此链路)]
5. **单纯调换时序(先 spawn 再 BringToFront)不可靠:** BringToFront 的跳转几乎总是先于查看器 map 完成,调换后查看器多半仍落在 A;而且 BringToFront 是否生效本身取决于 satellite 令牌 serial 是否新鲜——行为是不确定的。[推断,基于 1、3 的事实]
6. **可行方向:** Wayland 上后台触发**不再对主窗口发激活请求**(方案 b),可选再把手里新鲜的 `XDG_ACTIVATION_TOKEN`(niri spawn 时注入的)经 IPC 转发给 `xdg-open`,让查看器自我激活保住焦点(方案 d,不改变落位、只保焦点)。用户侧 niri 窗口规则只能固定到某个具名工作区或(未发布版本的)`on-xdg-activate`,**表达不了"当前工作区"**,属 workaround(方案 c)。需要改 spec 的 FR-4.7 与 FR-9.2 两条措辞,Windows 行为不变。

---

## niri 落位与激活语义

### 1. 新窗口落位:map 时刻、激活工作区

- [事实] toplevel 在"首次带 buffer 的 commit"时被 map;此刻才计算规则、令牌、落位目标。`unmapped_windows` → `Mapped` 的入口:`src/handlers/compositor.rs`(commit 回调,约 60-230 行)。
  https://github.com/niri-wm/niri/blob/87b8944/src/handlers/compositor.rs
- [事实] 落位目标优先级:对话框跟父窗口 → 窗口规则 `open-on-workspace` → `open-on-output` → `Auto`(`src/handlers/compositor.rs:203-214`)。`Auto` = 当前激活显示器(`src/layout/mod.rs:991`)→ 该显示器的 `active_workspace_idx`(`src/layout/monitor.rs:512-515`)。
- [事实] 官方文档同述:`open-on-workspace` 规则写明"如果该工作区不存在,窗口将照常打开在**当前聚焦的工作区**"("the window will open on the currently focused workspace as usual")。
  https://niri-wm.github.io/niri/Configuration:-Window-Rules.html#open-on-workspace
- [事实] 落位**不受激活令牌影响**——令牌只影响"是否聚焦",不影响"落在哪个工作区";能改变落位的只有窗口规则、父窗口、output。

### 2. 新窗口默认会抢焦点(Smart 策略)

- [事实] map 时的激活决策:`open-focused` 窗口规则可覆盖;否则带有效令牌 → 必聚焦;`debug.strict-new-window-focus-policy` → 不聚焦;其余 → `ActivateWindow::Smart`(`src/handlers/compositor.rs:152-177`)。Smart 对 `WorkspaceAddWindowTarget::Auto` 的启发式是"照常聚焦,除非当前有全屏窗口"(`src/layout/workspace.rs:649-652`)。
- [事实] `debug { strict-new-window-focus-policy }`(自 25.01):禁用新窗口自动聚焦,"只有带有效 xdg-activation 令牌自我激活的窗口才会被聚焦"。
  https://niri-wm.github.io/niri/Configuration:-Debug-Options.html

### 3. xdg-activation:令牌、serial 门槛、Activate 的语义

- [事实] 协议(`xdg-activation-v1`,已进 wayland-protocols staging):发起方创建令牌转交给被启动方;"既定做法是经由新启动子进程的 **`XDG_ACTIVATION_TOKEN` 环境变量**,读完后应立即 unset";被激活方把令牌字符串传给 **`xdg_activation_v1.activate(token, surface)`**。
  https://gitlab.freedesktop.org/wayland/wayland-protocols/-/blob/main/staging/xdg-activation/xdg-activation-v1.xml
- [事实] smithay 服务端:`activate` 请求只有当令牌在 `known_tokens` 里才触发 `request_activation` 回调;客户端 `commit` 令牌时调用合成器的 `token_created` 钩子,返回 false 则令牌作废(`src/wayland/xdg_activation/dispatch.rs:47-53,152-160`)。
- [事实] niri 的门槛(`src/handlers/mod.rs:748-794`):令牌必须带 serial,且 serial 不得比该 seat 最近一次键盘/指针 enter 或 touch down **旧**,否则拒绝("默认忽略 serial 无效的令牌以防抢焦点"见 Debug-Options 文档);无 serial 的令牌仅标记 urgent。令牌有效期 **10 秒**(`src/handlers/mod.rs:86`)。
- [事实] niri 对已映射窗口接受激活请求的默认动作:**`layout.activate_window()` → 找到窗口所在工作区并 `switch_workspace(...)`**,即**聚焦 + 把用户切到该窗口的工作区**(`src/handlers/mod.rs:797-826`;`src/layout/mod.rs:1566-1596`)。窗口规则 `on-xdg-activate = "ignore" | "set-urgent" | "focus"` 可按窗口覆盖此默认——但文档标注 "Since: next release",**尚未进入任何已发布版本(最新 v26.04)**。
- [事实] 对尚未映射的窗口:接受的令牌会附到 `Unmapped` 上(`src/handlers/mod.rs:825-827`),map 时令牌仍在 10 秒内则按"必聚焦"处理(`src/handlers/compositor.rs:163-170`)。

### 4. niri 按键 spawn 会自带新鲜令牌

- [事实] 处理 spawn 类绑定时创建外部令牌(`src/input/mod.rs:1028`),启动子进程时注入 `XDG_ACTIVATION_TOKEN` 与 `DESKTOP_STARTUP_ID`(`src/utils/spawning.rs:190-193`)。即:按快捷键时 spawn 出的那个 `randplay` 进程手里有一个新鲜的、10 秒内有效的令牌——它 IPC 转发后就退出了,令牌没有传给运行中的实例(`InstanceProtocol` 只传命令字符串,`src/RandPlay.Platform/SingleInstance/InstanceProtocol.cs`)。

### 5. RandPlay 的 `Activate()` 实际发什么

- [事实] RandPlay 只引用 `Avalonia`/`Avalonia.Desktop`(12.2.1);Avalonia 的 `Avalonia.Desktop` 工程依赖 Win32/X11/Native,**不含 `Avalonia.Wayland`**(master 的 `src/Avalonia.Desktop/Avalonia.Desktop.csproj`)。因此当前 Linux 运行时必是 X11 后端,跑在 niri 自动拉起的 xwayland-satellite 上(≥25.08)。
  https://niri-wm.github.io/niri/Xwayland.html
- [事实] Avalonia X11 `Activate()`:`DefaultWindowMode.Activate()` 发 `_NET_ACTIVE_WINDOW`(mode=1,附最近活动时间戳)`src/Avalonia.X11/X11WindowModes/DefaultWindowMode.cs:11-17`;窗口 Show/remap 时同样补发(`X11Window.cs:915-917`)。
- [事实] xwayland-satellite 收到 `_NET_ACTIVE_WINDOW` → `activate_window()`(`src/xstate/mod.rs:571-572,920`)→ 用 **satellite 自己见过的最近键盘 serial**(`wl_keyboard.enter`/`key` 事件时更新,`src/server/event.rs:863,905`)创建 xdg 令牌(`src/server/mod.rs:1250-1280`),再对目标 surface 发 `xdg_activation_v1.activate`(`src/server/mod.rs:1371-1380`)。satellite 还把 X11 的 WM_CLASS 写成 Wayland `app_id`(`src/server/mod.rs:991`),因此 RandPlay 在 niri 里可按 app-id 匹配。
- [结论] niri 是否接受这次激活取决于 serial 新鲜度:若用户最近一次键盘/指针焦点交互发生在经 satellite 的窗口上,令牌通常有效 → **用户被切到 A**;若最近的焦点在原生 Wayland 窗口上,satellite 的 serial 已过时 → niri 拒绝,焦点不动。[事实(判定规则)+ 推断(对具体场景两种走向)]
- [事实] 顺带核对未来路线:Avalonia 的 Wayland 后端实验性,且 `WindowImplBase.Activate()` 是**空实现**(`src/Avalonia.Wayland/WindowImplBase.cs:89`,`Activate` 列在"不支持的操作"注释里),`Show(bool activate, …)` 忽略 activate 参数(`WindowImpl.cs:179-190`);整个后端无 xdg-activation 实现(全目录 grep 无命中)。即切到原生 Wayland 后端后 `BringMainWindowToFront` 只剩 Show/map 语义,`Activate()` 无效。

---

## 根因分析

时间线(现状代码:`App.axaml.cs:91-105` 先 `BringMainWindowToFront` 后 `OpenRandomFromBackgroundAsync`):

```
t0  B:用户按 niri 绑定 → niri spawn randplay(注入新鲜 XDG_ACTIVATION_TOKEN)
t1  新进程 IPC 转发 "open-random" 后退出(令牌随之作废)
t2  运行实例(UI 线程): BringMainWindowToFront
      窗口可见 → 仅 Activate():X11 _NET_ACTIVE_WINDOW → satellite → xdg 令牌 → niri
      [若 serial 新鲜] activate_window → 切到 A,A 成为激活工作区        ← 毫秒级
t3  同一 UI 派发里接着 OpenRandomFromBackgroundAsync → spawn xdg-open → 查看器进程
t4  查看器 map(进程启动耗时数百 ms,必然晚于 t2 的一次协议往返)
      落位规则:无规则 → Auto → 当时的激活工作区 = A                     ← 落在 A
      无令牌 → Smart → 还被聚焦
```

- 判定时刻:**t4(map 时)**,不是"应用启动时";判定瞬间"谁是激活工作区"由 t2 是否成功劫持决定。[事实(判定机制)+ 推断(本观察中 t2 成功)]
- [推断] 用户观察到"落在 A"说明该环境里 t2 的激活被 niri 接受了(最近键盘交互与 satellite 管理的窗口有关)。换一个"最近焦点一直在原生 Wayland 窗口"的会话,同一操作可能"碰巧"落在 B——这正是该实现行为不确定的原因。
- 另一条会移动焦点的旁路:若 RandPlay 被最小化/隐藏,`WindowState` 恢复 + `Show()` 会 remap X11 窗口,satellite 侧重建新 toplevel → niri 按 Smart 聚焦(落位则是"当时的激活工作区",甚至可能把 RandPlay 拉到 B 而不是回 A)。[事实(remap→Smart)+ 推断(本场景走向)]

## 候选方案与代价

### a. 调换时序:先 spawn 查看器,再 BringToFront

**不能保证落在 B。** 落位在查看器 map 时决定;查看器进程启动(数百 ms+)远慢于 BringToFront 的一次激活往返(t2 先完成),查看器 map 时激活工作区多半已是 A → 仍落 A。BringToFront 之后:serial 新鲜时用户被拉到 A(focus 跟随 `activate_window`),不新鲜时焦点不动、查看器可能已在 B 落地——结果依旧取决于 satellite 的 serial 新鲜度,不可预测。[推断,基于上文事实] 代价小(两行)但不解决问题,不建议单独采用。

### b. Wayland 上后台触发不再 BringToFront(仅状态栏提示)

查看器 map 时激活工作区保持 B → 落在 B;niri 默认 Smart 还会把它聚焦,用户注意力自然跟上。[事实(落位/Smart)+ 推断(用户体验可接受)]

与现有契约的冲突点(需改的地方):

- `docs/spec/functional-spec.md:182` FR-4.7:"后台触发时…**必须尝试**把主窗口带到前台"——Wayland 分支需改为"不主动请求激活(见 ADR-0003),提示仅走状态栏"。
- `docs/spec/functional-spec.md:266` FR-9.2:"已有实例必须把主窗口带到前台(§FR-4.7 的约束同样适用)"——同步改为按平台分支。
- `docs/adr/0003-linux-global-shortcut.md:34` 后果已经写明"由后台命令触发的操作无法保证把窗口带到前台,因此所有提示都必须是非模态的"——与新措辞自洽,只需补一句"Wayland 上因此不主动请求激活,以免把用户切到别的工作区"(niri 的激活语义本身就是"聚焦+切工作区",这正是 FR-4.7 在 Wayland 上不该尝试的原因)。
- FR-4.6(:181)不变:打开成功本来就"只更新最近列表,不改写状态栏",无新字符串需要进附录 B;`docs/spec/parity-checklist.md` 增加 niri 下"查看器出现在当前工作区"一条。
- Windows 分支(`RegisterHotKey` 路径,FR-8.12)行为不变;实现即 `App.axaml.cs` 的 `OnHotkeyTriggered`/`OnInstanceAction` 里按平台跳过 `BringMainWindowToFront`(niri 快捷键路径本就经 CLI 转发,`Hotkey` 在 Linux 是空操作,实际只剩 IPC 一处)。

代价:一个小的代码分支 + spec/ADR 措辞修订;语义上把"带来前台"降级为"Windows 才有"。这也是与未来原生 Wayland 后端(`Activate()` 本就是空实现)最一致的方向。

### c. 用户侧 niri 窗口规则

- `open-on-workspace` 只能指定**具名**工作区(文档:未命名工作区不匹配;目标不存在时回退到当前聚焦工作区)。它无法表达"当前工作区"这种动态语义;对"任意文件默认应用"还要逐个匹配不确定的 app-id。[事实]
- 已发布版本(v26.04)可用的只有全局开关:`debug { strict-new-window-focus-policy }`(新窗口一律不自动聚焦,副作用波及所有应用);`honor-xdg-activation-with-invalid-serial` 则方向相反(更容易被切走)。[事实]
- 未发布的 `on-xdg-activate "set-urgent"`/`"ignore"` 窗口规则(since next release)+ `match app-id=`(satellite 把 WM_CLASS 写成 app_id)恰好能禁止 RandPlay 的激活劫持焦点,是最对口的用户侧方案——但要等 niri 下个发布。[事实(未发布)+ 推断(app-id 字符串取决于打包产物名,需实测)]

结论:**只是 workaround**,不该作为产品行为的依据。

### d. 激活令牌路线

机制上可行,链路全部有源码支撑:

1. niri spawn 已把新鲜令牌放进转发进程的 `XDG_ACTIVATION_TOKEN`(§niri-4);
2. RandPlay 把命令字符串的 IPC 协议扩一个字段把它转给运行实例(10 秒有效期足够);
3. 运行实例 spawn `xdg-open` 时写 `startInfo.Environment["XDG_ACTIVATION_TOKEN"]`;xdg-open(master)自身对令牌**无任何特殊处理、也不清理环境**,子进程按普通 fork/exec 继承(`scripts/xdg-open.in` 全文无 activation/token 字样;`gio open`/`gtk-launch` 分支只是本地启动)。[事实(无处理)+ 推断(继承链对直启有效;若默认应用经 portal 启动则环境不传递——需实测)]
4. 查看器若读该环境变量就会自我激活:GTK 读 `XDG_ACTIVATION_TOKEN`(`gdk/gdk.c:185-202,389-401`)并在新窗口上发 `xdg_activation_v1_activate`(`gdk/wayland/gdktoplevel-wayland.c:1206-1225`);**qtwayland 不读**(grep 无命中);其余应用逐一看。[事实]

注意边界:令牌只保证**查看器获得聚焦**(niri 对外部令牌接受的映射按"必聚焦"),**不改变落位**——落位仍由 map 时刻的激活工作区决定。所以 d 必须与 b 组合才有"在 B 打开且保证聚焦";单独 d 时若 BringToFront 先成功,查看器仍落在 A。[事实(代码路径)+ 推断(组合效果)]

另一变体:由**持有令牌的新进程**直接 spawn 查看器——需要把索引/随机抽取的所有权跨进程复制或读同一 index.json,引入并发与数据竞态,不建议。[推断]

## 推荐

1. **主路线:b(+d)。** Wayland/niri 上后台触发(快捷键、CLI 转发)不再对主窗口发激活请求,提示全部走状态栏;b 保证查看器落在用户当前工作区。可选 d 把 spawn 令牌经 IPC 转给运行实例再经环境转给查看器,把"查看器在 B 且获得聚焦"从 Smart 启发式变成协议保证(受益者主要是 GTK 系查看器;Qt 系无效)。Windows 保持 FR-4.7 的 bring-to-front 不变。
   - spec 措辞建议:FR-4.7 改为"界面点击触发时须把主窗口带到前台;**Wayland 上后台触发不请求激活**(合成器接受激活会把用户切到 RandPlay 所在工作区),结果提示仅显示在状态栏";FR-9.2 的"必须把主窗口带到前台"同样限定到非 Wayland;ADR-0003 后果补充一句理由(激活语义=聚焦+切工作区)。
   - 代码落点:`src/RandPlay.App/App.axaml.cs:98,116`(按平台跳过)、`src/RandPlay.Platform/Launching/XdgOpenLauncher.cs`(d 的环境变量,若采纳)、`src/RandPlay.Platform/SingleInstance/InstanceProtocol.cs`(d 的令牌字段)。
2. **a(调换时序)单独采用无效**,理由见上;t2 与 t4 的延迟差使落位几乎必然仍是 A。
3. **c 只作为用户文档/FAQ**(等 niri 发布 `on-xdg-activate` 后给一条 `match app-id / on-xdg-activate "set-urgent"` 片段);不要把产品行为建立在 `strict-new-window-focus-policy` 这类全局 debug 开关上。
4. 未来若切到 Avalonia 原生 Wayland 后端(ADR-0005 路线),`Activate()` 本就无效(空实现),b 的选择与此一致;届时若 Avalonia 实现 xdg-activation,再评估 FR-4.7 是否恢复"尝试激活"。
