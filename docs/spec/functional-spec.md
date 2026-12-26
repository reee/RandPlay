# RandPlay v2 功能规格

> **本文档是 v2 实现的唯一输入**（净室规则见 [`README.md`](README.md)）。
> 约定：**必须**=强制要求；**应当**=默认做法，偏离需说明理由；**可以**=可选。
> 旧版的实际行为见 [`legacy-behavior.md`](legacy-behavior.md)，缺陷处置见 [`legacy-defects.md`](legacy-defects.md)；旧实现已从仓库删除，实现阶段只需要本文档。

## 1. 目标与范围

RandPlay 从用户选定的文件夹中**随机抽取一个文件，用系统默认程序打开**。

**范围内**

- 选择文件夹、选择文件类型（常见视频 / 所有视频 / 常见图像 / 所有图像 / 自定义扩展名）。
- 建立索引：递归扫描并持久化匹配文件的列表。
- 打开随机文件：从索引中等概率抽取并打开。
- 最近打开列表。
- 界面语言：简体中文、英文，运行时切换。
- 全局快捷键（Windows）；在 Linux 上提供等价的外部触发方式。
- Windows 与 Arch Linux（niri / Wayland，兼容 X11）原生运行。

**范围外（明确不做）**

- 改变抽取算法（不做加权、不去重、不避开连续重复）。
- 最近文件持久化、窗口位置记忆。
- 迁移或读取旧版数据文件（`settings.dat`、`index.dat`）。
- 系统托盘图标、开机自启、文件预览、播放控制。
- Linux 上的应用内全局热键注册（X11 的 `XGrabKey`、Wayland 的 GlobalShortcuts 门户）。
- 安装程序（Windows 以便携包分发）。

## 2. 术语

| 术语 | 含义 |
|---|---|
| **设置** | 用户偏好与工作参数：文件夹、文件类型、自定义扩展名、语言、快捷键。持久化于 `settings.json`。 |
| **有效扩展名集合** | 由"文件类型"与"自定义扩展名"推导出的、用于匹配文件的扩展名集合（小写、去重、排序）。 |
| **索引** | 一次扫描的结果：扫描时的文件夹、有效扩展名集合、时间、匹配文件的相对路径列表。持久化于 `index.json`。 |
| **过期** | 索引记录的文件夹或扩展名集合与当前设置不一致的状态。 |
| **最近文件** | 本次运行期间打开过的文件，按打开时间倒序，仅存于内存。 |
| **数据目录** | 存放 `settings.json`、`index.json` 等运行期文件的目录。 |
| **主窗口** | 应用的唯一常驻窗口。 |
| **后台触发** | 由全局快捷键、`--open-random` 等非界面点击方式发起的操作。 |

## 3. 平台支持

| 能力 | Windows 10 及以上 | Arch Linux（niri，Wayland） |
|---|---|---|
| 界面框架 | Avalonia（.NET），窗口后端启动时一次性决定：Linux 优先原生 Wayland、失败回退 X11（ADR-0008） | 同左 |
| 路径大小写 | 不区分大小写 | 区分大小写 |
| 数据目录 | `%APPDATA%\RandPlay\`、`%LOCALAPPDATA%\RandPlay\` | `~/.config/randplay/`、`~/.local/share/randplay/` |
| 全局快捷键 | 应用内注册（§5.8） | 不可注册；用户把快捷键绑定到命令 `randplay --open-random`（§5.8.4） |
| 打开文件 | 系统默认关联程序 | `xdg-open`（由 `xdg-utils` 提供） |
| 打开所在文件夹 | 资源管理器并选中该文件 | 文件管理器 D-Bus 接口（`org.freedesktop.FileManager1.ShowItems`），不可用时打开所在文件夹 |

平台相关行为必须在 `RandPlay.Platform` 中实现，核心逻辑不得出现 `OperatingSystem.Is…` 分支。

## 4. 概念模型

### 4.1 索引状态

任一时刻索引处于且仅处于下列状态之一：

| 状态 | 判定 | 界面表现 |
|---|---|---|
| **无** | 数据目录中没有 `index.json` | 状态行：`Index.None` |
| **过期** | 存在索引，但其文件夹或扩展名集合与当前设置不一致 | 状态行（警告色）：`Index.Stale` |
| **已损坏** | `index.json` 无法解析、版本不受支持或内容不合法 | 状态行（警告色）：`Index.Corrupt` |
| **就绪** | 存在索引且与当前设置一致（文件数可以为 0） | 状态行：`Index.Ready` |
| **建立中** | 正在后台扫描（瞬态，覆盖于上述任一状态之上） | 进度条 + `Index.Building` |

规则：

- 索引是否过期**只**比较"文件夹"与"有效扩展名集合"两项，与文件数量、建立时间无关。
- 比较文件夹时先把双方规范化：去掉末尾的目录分隔符，然后按序精确比较（不忽略大小写）。
- 索引不会因为磁盘上的文件被增删而自动改变状态；用户必须手动重建。
- **只有"就绪"状态的索引才能用于打开随机文件。**

### 4.2 状态转换

```
                 建立索引成功
  无 / 过期 / 已损坏 ─────────────▶ 就绪
        ▲                             │
        │ 修改文件夹或扩展名（过期）    │ index.json 被删除或损坏
        └─────────────────────────────┘
```

"建立索引"在**无 / 过期 / 已损坏**状态下直接开始；在**就绪**状态下必须先确认（§5.3）。

## 5. 功能需求

### 5.1 选择文件夹

文件夹在主窗口中只读显示，在设置对话框中修改（§7.1、§7.3）。

- **FR-1.1** 主窗口必须只读显示当前文件夹；未选择文件夹时显示占位提示 `Main.FolderPlaceholder`。设置对话框必须提供文件夹路径输入框（标签 `Settings.Folder`，占位提示 `Settings.FolderPlaceholder`）与"更改…"按钮。
- **FR-1.2** "更改…"必须打开系统文件夹选择器（Windows：系统对话框；Linux：桌面门户文件选择器，门户不可用时回退到内置选择器），标题为 `Dialog.SelectFolder`，起始位置为当前文件夹（若存在）。取消选择不改变输入框里的草稿值。
- **FR-1.3** 用户可以直接在输入框中键入或粘贴路径。设置对话框"确定"时必须校验：
  - 空字符串：合法，表示未选择文件夹。
  - 不是完全限定的路径：无效，提示 `Error.FolderNotAbsolute`。
  - 路径存在但不是目录，或不存在、不可访问：无效，提示 `Error.FolderMissing`。
  - 无效输入**不得**写入设置；对话框保持打开，输入框保留用户输入，直到改为合法值。
- **FR-1.4** 文件夹一经变更并合法（即设置对话框确定后），必须立即保存设置并重新判定索引状态。
- **FR-1.5** 文件夹路径过长时，设置对话框的输入框应当可以横向滚动；主窗口的只读显示以中间省略，工具提示给出完整路径，不得丢失信息。

### 5.2 文件类型与有效扩展名

- **FR-2.1** 文件类型为五者之一，顺序固定：**常见视频**、**所有视频**、**常见图像**、**所有图像**、**自定义**。
- **FR-2.2** 预设扩展名固定为（均小写、带前导点、互不重复、按 Ordinal 升序）：

  | 类型 | 扩展名 |
  |---|---|
  | 常见视频 | `.3gp` `.avi` `.flv` `.m2ts` `.m4v` `.mkv` `.mov` `.mp4` `.mpeg` `.mpg` `.mts` `.ogv` `.rmvb` `.ts` `.vob` `.webm` `.wmv` |
  | 所有视频 | `.3g2` `.3gp` `.3gpp` `.3gpp2` `.amv` `.asf` `.avi` `.avm` `.avs` `.bik` `.bk2` `.divx` `.dv` `.dvb` `.f4v` `.fli` `.flv` `.fvt` `.fxm` `.gvi` `.gxf` `.h264` `.h265` `.hevc` `.ivf` `.m1v` `.m2p` `.m2t` `.m2ts` `.m2v` `.m4s` `.m4u` `.m4v` `.mj2` `.mjp2` `.mk3d` `.mkv` `.mov` `.movie` `.mp4` `.mpe` `.mpeg` `.mpg` `.mpg4` `.mpv` `.mts` `.mxf` `.mxu` `.nut` `.ogm` `.ogv` `.ogx` `.qt` `.rm` `.rmvb` `.roq` `.smk` `.smov` `.smpg` `.tod` `.ts` `.vob` `.webm` `.wmv` `.wtv` `.xvid` `.y4m` |
  | 常见图像 | `.avif` `.bmp` `.gif` `.heic` `.heif` `.ico` `.jfif` `.jpeg` `.jpg` `.png` `.svg` `.tif` `.tiff` `.webp` |
  | 所有图像 | `.3fr` `.ai` `.apng` `.arw` `.avif` `.bmp` `.cr2` `.cr3` `.cur` `.dds` `.dib` `.dng` `.dpx` `.emf` `.eps` `.erf` `.exr` `.fits` `.gif` `.hdr` `.heic` `.heif` `.ico` `.j2k` `.jfif` `.jp2` `.jpe` `.jpeg` `.jpg` `.jxl` `.jxr` `.kdc` `.ktx` `.ktx2` `.mrw` `.nef` `.nrw` `.orf` `.pbm` `.pcx` `.pef` `.pgm` `.png` `.pnm` `.ppm` `.psd` `.qoi` `.raf` `.ras` `.raw` `.rw2` `.sgi` `.srw` `.svg` `.tga` `.tif` `.tiff` `.wbmp` `.webp` `.wmf` `.x3f` `.xbm` `.xpm` |

- **FR-2.3** 选择"自定义"时，界面必须启用自定义扩展名输入框；其他类型下该位置改为只读显示该类型的预设扩展名（空格分隔，按有效扩展名集合的顺序）。用户已输入的内容必须保留，切回"自定义"时恢复。
- **FR-2.4** 自定义输入的解析规则（依次作用于每个标记）：
  1. 以分号、逗号、空白（空格、制表符、换行）切分。
  2. 去除首尾空白与前导 `*`（`*.mkv` 等价于 `.mkv`）。
  3. 没有前导点则补上。
  4. 结果必须形如 `.` 后跟 1 个以上字符，且不含路径分隔符、空白或通配符；否则**丢弃**该标记。
- **FR-2.5** 有效扩展名集合 = 解析结果去重、转为小写（不区分大小写）、按序排列后的集合。空输入得到空集合。
- **FR-2.6** 类型与自定义扩展名属于设置对话框的草稿：确定时与文件夹一并保存（FR-6.3），随后立即重新判定索引状态；取消则全部丢弃。
- **FR-2.7** 类型为"自定义"且有效集合为空时：输入框下方必须显示提示 `Settings.CustomExtensionsHint`（警告色）；建立索引与打开随机文件均以 `Error.NoExtensions` 拒绝。
- **FR-2.8** 设置中必须**分别**保存类型与用户的原始自定义输入；不得由扩展名列表反推类型。

### 5.3 建立索引

- **FR-3.1 前置校验**（按此顺序，命中即停止；"建立索引"由用户点击触发，失败时弹出错误对话框）：

  | 序 | 条件 | 提示 |
  |---|---|---|
  | 1 | 未设置文件夹 | `Error.NoFolder`，并打开设置对话框（焦点在文件夹输入框） |
  | 2 | 文件夹不存在或不可访问 | `Error.FolderMissing` |
  | 3 | 有效扩展名集合为空 | `Error.NoExtensions` |
  | 4 | 索引处于"就绪"状态 | 弹出确认框 `Index.ConfirmRebuild.*`；用户取消则结束 |

- **FR-3.2** 扫描必须在后台线程执行，界面保持可响应。"建立索引"按钮变为"取消"（`Main.CancelBuild`），"随机打开"禁用，设置图标按钮禁用（扫描期间无法修改设置）。
- **FR-3.3 扫描规则**：

  | 规则 | 要求 |
  |---|---|
  | 范围 | 递归遍历文件夹及其全部子文件夹 |
  | 收集对象 | 常规文件（跟随指向文件的符号链接） |
  | 目录符号链接 / 联接 / 重解析点 | **不**进入（防止文件系统环） |
  | 隐藏文件、系统文件 | 包含 |
  | 匹配 | 文件名扩展名（最后一个点之后的部分，含点）属于有效扩展名集合；不区分大小写 |
  | 无扩展名的文件 | 不匹配（`.gitignore`、名为 `.mp4` 的文件视为无扩展名） |
  | 不可访问的目录 | 跳过并计数，不中断扫描 |
  | 扫描中途消失的文件或目录 | 忽略，不中断扫描 |
  | 重复 | 每个文件路径只出现一次 |
  | 顺序 | 无要求 |

- **FR-3.4** 扫描期间必须持续更新"已找到文件数"；进度刷新频率应当被限制（每秒不超过约 10 次），不得拖慢扫描。
- **FR-3.5 取消**：丢弃扫描结果，不写入索引，原有索引文件保持不变，状态栏提示 `Index.Cancelled`。取消后界面恢复到取消前的索引状态。
- **FR-3.6 成功**：扫描结束后写入索引（§6.2），记录**扫描时**使用的文件夹与扩展名集合。状态栏提示 `Index.Done`；找到 0 个文件时追加 `Index.EmptyResult`；跳过目录数大于 0 时追加 `Index.Skipped`。
- **FR-3.7 写入失败**：提示 `Index.BuildFailed`（原因为 `Error.IndexWriteFailed` 的内容），原有索引文件保持不变。
- **FR-3.8** 索引写入后必须立即重新判定状态；若与当前设置不一致则为"过期"。
- **FR-3.9** 应用崩溃或被强制终止不得留下半写入的索引文件（§6.4）。

### 5.4 打开随机文件

- **FR-4.1** 触发方式有三种，行为完全一致：点击主按钮、Windows 全局快捷键、命令行 `--open-random`。
- **FR-4.2 前置校验**（按此顺序，命中即停止）：

  | 序 | 条件 | 提示 |
  |---|---|---|
  | 1 | 未设置文件夹 | `Error.NoFolder` |
  | 2 | 文件夹不存在或不可访问 | `Error.FolderMissing` |
  | 3 | 有效扩展名集合为空 | `Error.NoExtensions` |
  | 4 | 索引为"过期" | `Error.IndexStale` |
  | 5 | 索引为"无" | `Error.NoIndex` |
  | 6 | 索引为"已损坏" | `Error.IndexCorrupt` |
  | 7 | 索引中没有文件 | `Error.IndexEmpty` |
  | 8 | 正在建立索引 | 无操作（按钮已禁用；后台触发时忽略） |

- **FR-4.3 抽取算法**：每次调用独立地从索引的全部条目中**等概率**抽取一个。各次调用之间不得保留任何状态；不避开与上一次结果相同；不参考最近文件。
- **FR-4.4 存在性检查**：抽中的条目对应的文件必须存在。不存在则在剩余条目中重新抽取；尝试次数上限为 `min(条目数, 20)`。全部失败时提示 `Error.FilesMissing`，不得打开任何文件。
- **FR-4.5 打开**：用系统默认程序打开该文件。
  - 成功：把该文件加入最近文件（§5.5）。状态栏保持原内容不变——打开过的文件已经由最近列表体现，不在状态栏重复。
  - 失败：提示 `Error.LaunchFailed`；Windows 上若失败原因是"没有关联程序"，提示 `Error.NoAssociation`。Linux 上通过 `xdg-open` 的退出码判断失败：它在很短时间内以非零码退出即视为失败（它可能阻塞到被启动的程序退出，因此不能无限等待）。失败的文件**不**加入最近文件。
- **FR-4.6 提示方式按触发来源区分**：索引相关的成功提示（建立、取消）显示在状态栏；打开文件成功只更新最近列表，不改写状态栏。由界面点击触发且失败时，弹出错误对话框；由快捷键、命令行等后台触发且失败时，只显示在状态栏，不得弹出消息框——后台触发的窗口无法可靠地取得前台，模态框会滞留在看不见的地方。
- **FR-4.7 后台触发时**，应用是否请求把主窗口带到前台按桌面会话类型区分：Windows 与纯 X11 桌面上必须尝试把主窗口带到前台，若窗口管理器拒绝（防抢焦点机制），不得报错；Wayland 会话下（包括 X11 窗口后端经兼容层运行在 Wayland 上时）不得对主窗口发出任何激活或映射/重映射请求，也不得改变其显示/最小化状态——隐藏或最小化的窗口保持原状（合成器的激活语义是"聚焦 + 切到窗口所在的工作区"，发出请求会把用户从当前工作区切走，随后打开的查看器窗口会落到 RandPlay 所在的工作区；X11 回退下重新映射同样会移动焦点，原生后端下最小化恢复本不可达成。调研：`docs/research/workspace-placement.md`，决定见 ADR-0008 修订注记）。两个分支的结果提示都只显示在状态栏（FR-4.6），不弹窗。
- **FR-4.8** 索引内容应当在启动时与重建后载入内存；打开随机文件不得每次重新读取索引文件。

### 5.5 最近文件

- **FR-5.1** 仅在文件**成功打开后**加入最近文件。
- **FR-5.2 规则**：最新在前；同一路径只保留一项（移除旧项后再置顶）；"同一"指完整路径按序精确相等（与旧版一致，不忽略大小写）；上限 100 项，超出时移除最旧的。
- **FR-5.3** 最近文件仅存于内存，退出即清空。
- **FR-5.4** 每项显示：所在文件夹路径、文件名。路径过长时以中间省略显示，工具提示给出完整路径。
- **FR-5.5 操作**：

  | 操作 | 效果 |
  |---|---|
  | 在文件名列双击、回车、右键"打开文件" | 用默认程序打开该文件 |
  | 在文件夹路径列双击、右键"打开所在文件夹" | 打开所在文件夹并尽可能选中该文件（§5.10） |
  | 右键"从列表移除"、Delete 键 | 仅从列表移除，不删除文件 |
  | 右键单击 | 选中被点击的项后再显示菜单 |

- **FR-5.6** 文件已不存在的条目必须置灰显示，不得自动移除；对其执行"打开"类操作时提示 `Error.FileMissing`。
- **FR-5.7** 列表为空时显示占位文本 `Main.RecentEmpty`。
- **FR-5.8** 列表必须支持键盘导航（上下方向键）；列表不设标题，辅助技术通过无障碍名称 `Main.RecentFiles` 识别它。

### 5.6 设置对话框

- **FR-6.1** 经主窗口按钮行最左侧的齿轮图标打开（§7.2），为模态窗口，在主窗口居中。
- **FR-6.2 内容**：文件夹（§5.1）、文件类型与自定义扩展名（§5.2）、语言（§5.7）、全局快捷键（§5.8）。
- **FR-6.3** 对话框中的修改只作用于草稿副本；"确定"时一次性应用并保存，"取消"或关闭时全部丢弃。取消不得影响已注册的快捷键。若"确定"时保存失败，对话框保持打开且内存暂时采用新值；此后取消或关闭对话框必须恢复打开前的设置（含语言与已注册的快捷键）。
- **FR-6.4** 按 Esc 等同"取消"。

### 5.7 语言

- **FR-7.1** 支持简体中文（`zh-CN`）与英文（`en`）；界面文案全部来自文案表（附录 B），代码中不得出现硬编码的用户可见文本。
- **FR-7.2 语言选项**：跟随系统、English、简体中文。
- **FR-7.3 "跟随系统"的判定**（先后顺序与旧版一致）：先看区域格式（`CultureInfo.CurrentCulture`），再看界面语言（`CultureInfo.CurrentUICulture`）。任一文化满足"主语言为 `zh`，且既非繁体（`Hant`）也不属于台湾、香港、澳门地区"即使用简体中文；两者都不满足时使用英文。
- **FR-7.4** 在设置对话框中改变语言并"确定"后，**全部**界面文本必须立即更新，包括主窗口、状态栏与再次打开的对话框；无需重启。
- **FR-7.5** 数字、日期的显示格式随当前界面语言所对应的文化（`zh-CN` / en 的默认文化）。
- **FR-7.6** 所有文案表必须具有完全相同的键集合与占位符集合，代码中引用的每个键都必须存在；必须由自动化测试保证。
- **FR-7.7** 新增一门语言 = 新增一份文案文件（`RandPlay.Locale.<语言代码>.json`）+ 在设置的语言枚举中登记它。本地化服务按语言代码加载文案表，本身不需要修改。

### 5.8 全局快捷键

#### 5.8.1 定义（仅 Windows 生效）

- **FR-8.1** 快捷键 = 修饰键集合 + 一个普通键。修饰键可取 Ctrl、Shift、Alt、Win 的任意非空组合；普通键限于 §6.3 清单中的键名（字母、数字、`F1`–`F24` 与列出的特殊键），清单外的键不得作为普通键。修饰键本身不能作为普通键。
- **FR-8.2** 显示格式：修饰键按 `Ctrl`、`Shift`、`Alt`、`Win` 的固定顺序，以 `+` 连接，最后是普通键，例如 `Ctrl+Shift+R`。修饰键名称两种语言相同；特殊键名称取自文案表 `Key.*`。

#### 5.8.2 录制

- **FR-8.3** 设置对话框提供"录制快捷键…"按钮。点击后进入录制态并显示 `Settings.Hotkey.Recording`。
- **FR-8.4** 录制态下：用户按下“至少一个修饰键 + 一个普通键”的组合即完成录制并退出录制态；按**不带修饰的** Esc 取消录制并恢复录制前的值，带修饰键的 Esc 作为普通键参与组合；按**不带修饰的** Backspace 或 Delete 把快捷键清为“未设置”，带修饰键时它们同样作为普通键。
- **FR-8.5** 不满足 FR-8.1 的输入不得被接受。
- **FR-8.6** 未启用"启用全局快捷键"时，录制按钮必须禁用。

#### 5.8.3 注册与触发

- **FR-8.7** 默认值：启用，快捷键 `Ctrl+Shift+R`。
- **FR-8.8 启动时**：若已启用且快捷键已设置，必须注册。失败时不弹窗，状态栏显示 `Status.HotkeyFailed`。
- **FR-8.9 设置确定时**：若快捷键发生变化或由禁用变为启用，必须重新注册。
  - 注册成功：保存新值，状态栏显示 `Status.HotkeyActive`。
  - 注册失败（已被占用等）：**不得保存新值**，必须恢复到之前的快捷键及其注册状态，对话框保持打开并显示 `Error.HotkeyConflict`（无法确定原因时为 `Error.HotkeyFailed`）。
- **FR-8.10** 禁用时必须注销快捷键，状态栏显示 `Status.HotkeyDisabled`。
- **FR-8.11** 按住快捷键不放只能触发一次（禁止自动重复）。
- **FR-8.12** 触发后的行为与点击"打开随机文件"完全相同，包括后台触发时的提示规则（§5.4）。
- **FR-8.13** 快捷键包含 Win 键时，录制完成后必须显示 `Settings.Hotkey.WinWarning`。
- **FR-8.14** 退出时必须注销快捷键。

#### 5.8.4 Linux：外部快捷键

- **FR-8.15** Linux 上不提供应用内注册。设置对话框的"全局快捷键"区域替换为说明面板，所有环境显示同一条通用说明 `Settings.Shortcut.External.Generic`，不依据桌面环境分叉。
- **FR-8.16** 面板必须显示可一键复制（`Settings.Shortcut.External.Copy`）的片段，片段为命令 `randplay --open-random`。
  复制成功后在按钮上短暂显示"已复制"（`Common.Copied`）；只有写入剪贴板成功才显示，剪贴板不可用或写入异常时不得显示，改在对话框错误横幅提示 `Settings.Shortcut.External.CopyFailed`。
- **FR-8.17** 面板不提供打开桌面配置的按钮：各 Wayland 合成器的快捷键都要由用户在各自的配置中绑定，入口由用户自行掌握。
- **FR-8.18** Linux 上状态栏的快捷键位置显示 `Status.ExternalShortcut`。

### 5.9 单实例与命令行

- **FR-9.1** 同一数据目录在同一时刻只允许运行一个实例(常规数据目录唯一,即同一用户单实例;用 `--data-dir` 指向不同目录的实例互不干扰)。
- **FR-9.2** 已有实例在运行时再次启动：新进程必须把自身的动作参数转发给已有实例后立即退出；已有实例必须按 §FR-4.7 处理主窗口（Windows 与纯 X11 桌面上带到前台；Wayland 会话下不发激活请求）并执行收到的动作。
- **FR-9.3 动作参数**：`--open-random`，执行"打开随机文件"。
- **FR-9.4** 已有实例在 5 秒内没有应答：新进程提示 `Error.InstanceUnresponsive` 后退出，不得启动第二个界面。应答以界面线程受理该动作为准（已执行完成或已可靠排队执行）；界面线程挂死、无法受理动作时按无应答处理。
- **FR-9.5** 无实例时带 `--open-random` 启动：正常显示主窗口，然后在界面就绪后执行一次"打开随机文件"。
- **FR-9.6 其他参数**：

  | 参数 | 含义 |
  |---|---|
  | `--version` | 输出版本号后退出，不启动界面 |
  | `--help`、`-h`、`-?` | 输出用法后退出，不启动界面 |
  | `--data-dir <路径>` | 覆盖数据目录（主要用于测试与便携部署） |

  未知参数：输出用法并以非零码退出。带值的参数同时支持 `--name value` 与 `--name=value` 两种写法。

- **FR-9.7** 命令行输出固定为英文，不随界面语言变化：用法、版本号与启动错误提示的文本自拟、不属于文案表；FR-9.4 的 `Error.InstanceUnresponsive` 例外，取文案表的英文文本，不在代码里另抄一份。

> 注：单实例通道依赖两个进程使用相同的临时目录（`TMPDIR`）；临时目录不同的进程无法互相转发，按 FR-9.4 的无应答处理。

### 5.10 打开所在文件夹

- **FR-10.1** Windows：打开资源管理器并选中该文件。
- **FR-10.2** Linux：优先调用文件管理器的 D-Bus 接口 `org.freedesktop.FileManager1.ShowItems`；接口不可用或调用失败时，回退为打开所在文件夹。
- **FR-10.3** 目标不存在或打开失败时提示 `Error.FileMissing` 或 `Error.FolderOpenFailed`。

### 5.11 便携模式

- **FR-11.1** 可执行文件所在目录存在名为 `portable` 的文件（内容不限）时进入便携模式：数据目录为 `<可执行文件目录>\data\`，设置与索引都存放于此。
- **FR-11.2** `--data-dir` 的优先级高于便携模式。

### 5.12 版本号

- **FR-12.1** 版本号必须在工程中有单一来源，同时用于程序集版本、`--version` 输出与打包文件名。Windows 应用清单里的 `assemblyIdentity` 版本只是清单自身的标识（.NET SDK 自动生成的清单同样固定为 `1.0.0.0`），不在此列。

## 6. 数据规格

### 6.1 `settings.json`

```json
{
  "schemaVersion": 1,
  "directory": "D:\\Videos",
  "fileTypeId": "video",
  "customExtensions": ".mkv; .mp4",
  "language": "auto",
  "hotkey": {
    "enabled": true,
    "modifiers": ["control", "shift"],
    "key": "R"
  }
}
```

| 字段 | 类型 | 取值 | 默认 |
|---|---|---|---|
| `schemaVersion` | 整数 | 当前为 `1` | `1` |
| `directory` | 字符串 | 完全限定的文件夹路径；空串表示未选择 | `""` |
| `fileTypeId` | 字符串 | `video`、`videoAll`、`image`、`imageAll`、`custom` | `"video"` |
| `customExtensions` | 字符串 | 用户的原始输入，原样保存 | `""` |
| `language` | 字符串 | `auto`、`en`、`zh-CN` | `"auto"` |
| `hotkey.enabled` | 布尔 | | `true` |
| `hotkey.modifiers` | 字符串数组 | `control`、`shift`、`alt`、`win` 的组合 | `["control", "shift"]` |
| `hotkey.key` | 字符串 | 按键名称（§6.3），空串表示未设置 | `"R"` |

- 旧设置文件里的 `video` / `image` 取值不作迁移，直接对应"常见视频 / 常见图像"两种类型（FR-2.1）；只有它们解析到的预设扩展名集合按 FR-2.2 扩充。
- **DR-1** 编码：UTF-8（无 BOM），属性名小驼峰，缩进 2 空格。
- **DR-2 读取**：文件不存在 → 使用默认值。JSON 无法解析或文件超过 1 MB → 使用默认值，并把原文件改名为 `settings.json.bad` 保留。因权限等原因无法读取 → 使用默认值，不改名。单个字段非法（未知枚举值、类型不符等）→ **仅该字段**回退默认，其余字段照常读取；修饰键列表里重复的项合并为一项。未知属性忽略。以下为澄清，不改变"仅该字段回退默认"的语义：
  - "JSON 无法解析"包含非法的 UTF-16 字符串转义，如孤立代理项（`"\ud800"`）。
  - `directory` 非空但不是完全限定路径 → 该字段回退为 `""`，其余字段照常读取。
  - `hotkey.key` 为非空、且不在 §6.3 按键名称清单中的值 → 属于非法字段，回退为默认按键；空串仍表示未设置，不回退。
  - `hotkey.modifiers` 为空数组，或数组中不含任何有效修饰键项 → 该字段回退为默认修饰键 `["control", "shift"]`。
- **DR-3 `schemaVersion`**：写入时恒为当前版本 `1`；读取时不解释它。v2 不为任何其他版本做迁移或兼容，将来格式变化时直接另定规则。
- **DR-4 写入**：任何设置变更后立即保存；按 §6.4 原子写入。写入失败时提示 `Error.SettingsSaveFailed`（见附录 B），内存中的设置保持为新值。

### 6.2 `index.json`

```json
{
  "schemaVersion": 1,
  "directory": "D:\\Videos",
  "extensions": [".mkv", ".mp4"],
  "builtAtUtc": "2026-12-12T02:20:00Z",
  "files": ["a/b.mp4", "c.mp4"]
}
```

| 字段 | 说明 |
|---|---|
| `schemaVersion` | 当前为 `1` |
| `directory` | 扫描时的文件夹（完全限定路径） |
| `extensions` | 扫描时的有效扩展名集合（小写、去重、排序） |
| `builtAtUtc` | 扫描完成时间，UTC，ISO 8601 |
| `files` | 相对于 `directory` 的路径，统一使用 `/` 分隔，不以分隔符开头 |

- **DR-5** 下列任一情况视为"已损坏"，不得抛出未处理异常：无法解析；`schemaVersion` 不等于 `1`；`directory` 为空或不是完全限定路径；任一 `files` 元素为空、以路径分隔符（`/` 或 `\`）开头、在当前平台的路径语义下是根路径（`Path.IsPathRooted` 为真；Windows 上包括 `C:\x`、`C:x` 等驱动器路径与 UNC 形式）、包含 `..` 段（按两种分隔符划分）或包含空字符。两种分隔符都要检查，否则在 Windows 上形如 `..\x.mp4` 的条目会逃出索引记录的文件夹。
- **DR-6** 文件数上限不设硬性限制；解析必须采用流式或一次性读入皆可，但单文件超过 256 MB 视为"已损坏"。
- **DR-7 写入**原子化（§6.4）。重建失败或取消不得改变原有文件。

### 6.3 按键名称

`hotkey.key` 使用与界面按键一一对应的稳定名称：字母 `A`–`Z`、数字 `D0`–`D9`、`F1`–`F24`，以及 `Space`、`Return`、`Escape`、`Tab`、`Back`、`Delete`、`Insert`、`Home`、`End`、`PageUp`、`PageDown`、方向键 `Up` `Down` `Left` `Right`；该清单为完整清单（FR-8.1）。名称与具体平台的键码之间的映射属于 `RandPlay.Platform` / `RandPlay.App` 的职责；核心层只把名称当作不区分大小写的字符串处理，读写时一律规范为 §6.3 清单中的精确拼写（如 `pageup` → `PageUp`、`f12` → `F12`、`d3` → `D3`）。

### 6.4 原子写入

写入任何数据文件必须：在同一目录写入名称不可预测的临时文件（例如 `<文件名>.<随机后缀>.tmp`，不得使用固定的 `<文件名>.tmp`）→ 刷新到磁盘 → 以覆盖方式重命名为目标文件名。临时文件必须与目标文件位于同一卷。临时文件必须以新建语义创建，不得复用或跟随已存在的文件或符号链接。

### 6.5 数据目录

| 模式 | 设置 | 索引 |
|---|---|---|
| 默认（Windows） | `%APPDATA%\RandPlay\settings.json` | `%LOCALAPPDATA%\RandPlay\index.json` |
| 默认（Linux） | `$XDG_CONFIG_HOME/randplay/settings.json`（默认 `~/.config/randplay/`） | `$XDG_DATA_HOME/randplay/index.json`（默认 `~/.local/share/randplay/`） |
| 便携模式 | `<exe目录>\data\settings.json` | `<exe目录>\data\index.json` |
| `--data-dir` | `<路径>\settings.json` | `<路径>\index.json` |

`crash.log`（§9）与设置文件同目录。目录不存在时必须自动创建。

### 6.6 旧数据

不读取、不迁移、不删除旧版的 `settings.dat` 与 `index.dat`。

## 7. 界面规格

### 7.1 主窗口

- 标题：`App.Title`。图标：应用图标（多尺寸）。
- 初始大小 700×520（逻辑像素），最小 600×440，可调整大小。位置与大小不记忆。
- 布局自上而下：

```
┌───────────────────────────────────────────────────────────────┐
│ ⚙                      [ 建立索引 ]  [ 随机打开 ]             │
│                                                               │
│ ┌ 文件夹路径 ────────────────┬ 文件名 ───────────────────────┐ │
│ │                           │                                │ │
│ └───────────────────────────┴────────────────────────────────┘ │
├───────────────────────────────────────────────────────────────┤
│ 状态栏：D:\Videos │ 类型 · 索引状态 / 操作提示    快捷键状态     │
└───────────────────────────────────────────────────────────────┘
```

| 区域 | 要求 |
|---|---|
| 操作区 | 位于列表上方、靠右：两个按钮高度均为 34、使用主题默认字号与字重（14 / Normal）、内容居中、圆角 8。左侧是建立索引按钮（普通按钮，宽 120）：没有索引文件时显示 `Main.BuildIndex`，已有索引文件（就绪、过期或已损坏）时显示 `Main.RebuildIndex`，建立中变为"取消"（`Main.CancelBuild`）；右侧"随机打开"为**主按钮**（强调色，宽 196）。两者宽度按黄金分割（约 1 : 1.63）。建立中主按钮禁用，按钮行下方显示不定进度条与 `Index.Building` |
| 设置入口 | 按钮行最左侧的齿轮图标按钮（32×32，无底色，§7.2）；工具提示与无障碍名称均为 `Settings.Title` |
| 文件夹 | 主窗口没有文件夹行：当前目录显示在状态栏最左侧，最大宽度 260（逻辑像素），过长时中间省略、工具提示给出完整路径；未选择时该位置显示 `Main.FolderPlaceholder`。文件夹只在设置对话框中修改（§7.3） |
| 索引状态 | 不常驻显示。窗口打开、设置变化时，把摘要写进状态栏：文件类型名（`Settings.FileType.*`）· 当前状态（`Index.Ready` 的文件数与建立时间，或过期 / 已损坏） |
| 最近打开 | 列表不设标题：空列表时由占位文字 `Main.RecentEmpty` 说明用途。卡片容器内的两列列表（§5.5）；列宽：文件夹路径占 60%（左），文件名占 40%（右），不随内容变化 |
| 状态栏 | 左：当前目录（限宽）│ 应用与索引状态：打开窗口、设置变化时写入的"类型 · 索引状态"，可被索引操作提示与错误提示替换；打开文件**不**改写它（避免与最近打开列表重复）│ 右：快捷键状态（随 §5.8 实现） |

- 文件夹、文件类型与自定义扩展名只在设置对话框中修改（§7.3）。主窗口不放任何输入控件，也不放"更改…"按钮；当前目录只在状态栏左侧显示，把空间留给最近打开列表。
- **UI-1** 提示级别与配色：信息（默认前景色）、警告、错误。系统警告色在浅色背景上对比度不足，用作文字时改用同色系的加深变体 `#8C5A00`；错误文字用 `#C42B1C`（Fluent 的 critical 红）。颜色集中在 §7.7 的令牌表里。
- **UI-2** 调整窗口大小时，按钮行保持固定高度，最近打开列表吸收全部多余空间。
- **UI-3** 控件禁用时的外观必须遵循主题（不得仅靠降低透明度之外的私有样式）。

### 7.2 设置入口

- 主窗口不设菜单栏。列表上方按钮行的最左侧是一个齿轮图标按钮（32×32，无底色；悬停 / 按下沿用主题反馈，禁用时按 UI-3 降低图标透明度），点击打开设置对话框。
- 工具提示与无障碍名称均为 `Settings.Title`；建立索引期间按钮禁用（FR-3.2）。
- "关于"与"退出"不提供应用内入口：退出使用窗口的关闭按钮。
- **UI-4** 设置入口只有这个齿轮图标按钮；图标按钮必须同时具有工具提示与无障碍名称。
- **UI-5** 应用不定义键盘快捷键；全局快捷键由操作系统 / 桌面负责（§5.8）。

### 7.3 设置对话框

```
┌ 设置 ─────────────────────────────────────────────────────────┐
│ 文件夹                                                         │
│ [ 选择或输入要索引的文件夹                    ]   [ 更改… ]     │
│                                                                │
│ 类型                        自定义扩展名                       │
│ [ 常见视频文件 ▾ ]            [ .3gp .avi .flv .m2ts .m4v …  ]  │
│                             用分号、逗号或空格分隔…（警告色）    │
│                                                                │
│ 语言                                                           │
│ [ 跟随系统 ▾ ]                                                 │
│                                                                │
│ ┌ 全局快捷键 ───────────────────────────────────────────────┐  │
│ │ [✓] 启用全局快捷键                                         │  │
│ │ 当前快捷键  [ Ctrl+Shift+R ]  [ 录制快捷键… ]              │  │
│ │ （录制态提示 / Win 键警告，按需出现）                      │  │
│ └───────────────────────────────────────────────────────────┘  │
│ （校验或保存失败时的错误横幅，仅出错时出现）                    │
│ 版本 2.0.0                                [ 确定 ]  [ 取消 ]    │
└────────────────────────────────────────────────────────────────┘
```

- 宽度 640（逻辑像素），固定大小、不可最大化、在主窗口居中。
- 标签位于控件上方（12，次要色）：标签与控件之间 6 像素，字段之间 20 像素；对话框不再嵌套圆角卡片。
- "自定义扩展名"位置的显示随类型切换（FR-2.3）：类型为"自定义"时是可编辑输入框；选择四种内置类型（常见视频 / 所有视频 / 常见图像 / 所有图像）之一时是同一位置的只读框，显示该类型的预设扩展名（空格分隔、按序排列），让用户直接看到会被索引哪些后缀。
- 全局快捷键组按 §5.8 渲染：Windows 上显示该组（含录制控件）；非 Windows 上该组替换为 §5.8.4 的说明面板（含只读的代码片段与操作按钮）。
- 文件夹、类型与自定义扩展名只作用于草稿，确定时一并应用（FR-6.3）。
- 对话框底部左侧用 12 号次要色显示版本号 `Settings.Version`（参数取 FR-12.1 的唯一版本来源），与右侧的"确定 / 取消"同一行；应用不另设"关于"对话框。
- 校验或保存失败的原因显示在按钮上方的横幅里（错误色），对话框保持打开，已输入的内容保留。
- **UI-6** "确定"为默认按钮（回车触发）；Esc 触发"取消"。

### 7.4 对话框

**确认框（重建索引）**：模态，标题 `Index.ConfirmRebuild.Title`，正文 `Index.ConfirmRebuild.Message`，两个按钮："是"（继续）、"否"（取消，默认焦点）。

**错误对话框**（FR-3.1、FR-4.6 中由界面点击触发的失败）：模态，标题 `Error.Title`，正文为对应的提示文案（可选中复制），按钮 `Common.OK`（默认按钮，强调色）。

### 7.5 主题与缩放

- **UI-7** 界面固定使用浅色主题，既不由用户切换，也不跟随系统（ADR-0006）。所有颜色集中在 §7.7 的令牌表里，将来加深色只需补一份主题字典。
- **UI-8** 使用系统界面字体；高 DPI 与混合 DPI 由界面框架处理，界面中不得出现手工 DPI 换算。
- **UI-9** 所有尺寸以逻辑像素定义。

### 7.6 无障碍与输入

- **UI-10** 每个输入控件必须有可被辅助技术读取的名称（关联标签或自动化名称）。
- **UI-11** Tab 顺序与视觉顺序一致。主窗口：设置图标 → 建立 / 重建索引 → 随机打开 → 最近打开列表；设置对话框（Windows）：文件夹输入框 → 更改… → 类型 → 自定义扩展名 → 语言 → 启用全局快捷键 → 录制快捷键… → 确定 → 取消；设置对话框（非 Windows）：文件夹输入框 → 更改… → 类型 → 自定义扩展名 → 语言 → 复制配置片段 → 确定 → 取消。
- **UI-12** 在最近打开列表中按回车打开所选文件、按 Delete 移除所选条目。

### 7.7 视觉规范

界面使用 Avalonia 的 Fluent 2 主题（`Fluent2Theme`），强调色随系统 accent 着色，不定义品牌色。颜色集中在 `src/RandPlay.App/Styles/Tokens.axaml`，排版与控件样式集中在 `src/RandPlay.App/Styles/AppStyles.axaml`；视图里不得写死颜色值。界面固定浅色（UI-7）。

**颜色令牌**

| 令牌 | 值 | 用途 |
|---|---|---|
| `AppWindowBackgroundBrush` | `#F3F3F3` | 窗口底色 |
| `AppCardBackgroundBrush` | `#FFFFFF` | 卡片（最近打开列表） |
| `AppCardStrokeBrush` | `#E5E5E5` | 卡片 1 像素描边、列表表头下边线 |
| `AppDividerBrush` | `#E5E5E5` | 状态栏上边线 |
| `AppTextPrimaryBrush` | `#1B1B1B` | 正文 |
| `AppTextSecondaryBrush` | `#5D5D5D` | 次要信息、标签、表头 |
| `AppTextTertiaryBrush` | `#8A8A8A` | 已不存在的最近文件 |
| `WarningTextBrush` | `#8C5A00` | 警告（UI-1） |
| `ErrorTextBrush` | `#C42B1C` | 错误（UI-1） |

**字号**

| 角色 | 字号 | 字重 |
|---|---|---|
| 正文、列表行、对话框正文 | 14 | Normal |
| 元信息（索引状态、路径列、进度文字） | 13 | Normal |
| 状态栏、上标标签（"文件夹"）、列表表头 | 12 | Normal |

**度量**：间距使用 4 / 6 / 8 / 12 / 16 / 20 / 24；圆角：主窗口操作按钮与卡片 8，其他按钮与错误横幅 4；主窗口内容的内边距为左右 24、上 12、下 12。

## 8. 启动、运行与退出

### 8.1 界面后端

窗口后端由 Avalonia（.NET）在启动时一次性决定：Windows 使用 Win32；Linux 优先原生 Wayland 后端（`Avalonia.Wayland`），初始化失败自动回退 X11——`UsePlatformDetect().UseWaylandWithFallback()`（ADR-0008，更新 ADR-0005 的"自动检测"结论）。应用不提供后端选择参数或环境变量，界面代码不得按后端分叉。

- **OP-1** 启动失败时不得静默退出，必须给出可读的错误信息（以下手段依次尽可能满足）：有控制台时写到标准错误输出；界面框架已初始化时显示错误对话框；Windows 上没有控制台时显示系统消息框；始终写入 `crash.log`。

### 8.2 启动序列

1. 解析命令行（§5.9）。
2. 确定数据目录（§6.5）。
3. 单实例检查：已有实例 → 转发动作后退出（§5.9）。
4. 读取设置。
5. 初始化界面，创建主窗口（窗口后端由 Avalonia 自动选择，§8.1）。
6. 载入索引并判定状态；注册全局快捷键（Windows）。实现为避免启动卡顿，在主窗口显示后异步载入索引；窗口可能短暂显示"尚未建立索引"再更新为实际状态。
7. 显示主窗口。
8. 若有待执行的动作（`--open-random`），在界面就绪后执行。

### 8.3 退出

- 关闭主窗口即退出，无确认。退出时：注销快捷键、关闭单实例通道。
- 退出码：正常退出为 `0`；参数错误为 `2`；启动失败（界面初始化失败、已有实例无响应）为 `1`；未处理异常为 `1`。

## 9. 日志与诊断

- **DI-1** 未处理的异常：把时间、版本、平台与完整堆栈追加写入数据目录下的 `crash.log`（单文件上限 1 MB，超出时轮转为 `crash.log.1`），随后显示 `Error.UnexpectedBody`（标题 `Error.UnexpectedTitle`）并退出。
- **DI-2** 界面初始化完成之前发生的错误写到标准错误输出。
- **DI-3** `--version` 的输出格式：`RandPlay <版本>`。

## 10. 非功能需求

| 编号 | 要求 |
|---|---|
| NFR-1 | 常规机器上冷启动到主窗口可见不超过 1 秒 |
| NFR-2 | "打开随机文件"自身耗时不超过 100 毫秒（不含外部程序启动） |
| NFR-3 | 索引含 10 万个文件时扫描可在 1 分钟内完成，期间界面保持可响应 |
| NFR-4 | 扫描与界面不在同一线程；界面线程不得执行目录遍历或大文件读写 |
| NFR-5 | 分层：`RandPlay.Core` 不引用任何界面库；界面层通过 ViewModel 访问核心；ViewModel 不直接操作文件系统 |
| NFR-6 | 核心逻辑必须有单元测试；文案一致性、索引读写、扩展名解析、最近文件规则必须被测试覆盖 |
| NFR-7 | Windows 包为框架依赖分发：依赖系统已安装的 .NET 10 或更高版本运行时（启用主版本滚转），不随包分发运行时（ADR-0007） |

## 11. 打包与分发（概要）

| 平台 | 形式 | 内容 |
|---|---|---|
| Windows | 便携压缩包 | 框架依赖的单文件可执行程序（需系统 .NET 10 或更高版本运行时，启用主版本滚转）、`LICENSE`、说明、第三方声明 |
| Arch Linux | `PKGBUILD` → pacman 包 | 依赖系统 `dotnet-runtime`、`xdg-utils`（`xdg-open` 的提供者）与界面运行时库（`wayland`、`libxkbcommon`、`mesa`、Skia 字体依赖 `fontconfig` 与 `freetype2`，以及 X11 回退所需 `libx11`、`libxext`、`libxrandr`、`libxi`、`libxcursor`、`libxfixes`，libGL/libEGL 由 `libglvnd`/`mesa` 提供，ADR-0008）；安装可执行文件、桌面入口（`.desktop`）、图标、许可文件、第三方声明 |

- Windows 分发说明必须写明需要系统已安装 .NET 10 或更高版本运行时（启用主版本滚转，ADR-0007）。
- 命令名：Windows 为 `RandPlay.exe`，Linux 为 `randplay`。
- 桌面入口名称（`StartupWMClass` / Wayland `app_id`）与二进制名一致，均为 `randplay`。

## 附录 A：与旧版的行为差异

"总体逻辑"保持不变的部分见 [`legacy-behavior.md`](legacy-behavior.md) §5.1（扫描规则）、§6（抽取算法）、§7（最近文件规则）、§4（设置项）。下表是 v2 **有意**偏离旧版之处，均已获批准。

| # | 旧行为 | v2 行为 | 性质 | 规格 |
|---|---|---|---|---|
| 1 | 所有结果都用模态框，包括"成功" | 成功与进度走状态栏 / 进度条；仅错误和需要决策时弹窗（后台触发的错误走状态栏） | 体验 | FR-3.1、FR-4.6 |
| 2 | 建索引阻塞界面，任一错误即整体失败 | 后台执行，可取消；无权限目录跳过并计数 | 缺陷修复 | FR-3.2、FR-3.3 |
| 3 | 索引不绑定文件夹与扩展名 | 索引记录扫描参数，不一致即"过期"，不可用于抽取 | 缺陷修复 | §4.1 |
| 4 | 抽中的文件可能已不存在；打开失败无提示 | 抽取时校验存在（有限次重抽）；打开失败明确提示 | 缺陷修复 | FR-4.4、FR-4.5 |
| 5 | 每次建索引都弹"确认重建" | 仅在覆盖"就绪"索引时确认 | 体验 | FR-3.1 |
| 6 | 自定义扩展名须带点、不修剪空白、截断 31 字符 | 自动补点、去空白，多种分隔符，不限长 | 缺陷修复 | FR-2.4 |
| 7 | 类型靠子串推断后保存 | 类型与自定义输入分别显式保存 | 缺陷修复 | FR-2.8 |
| 8 | 热键可不带修饰键、长按连发、注册失败也被保存 | 强制"修饰键 + 普通键"，禁止连发，失败则不应用 | 缺陷修复 | §5.8 |
| 9 | 语言切换需重启 | 确定后立即生效 | 缺陷修复 | FR-7.4 |
| 10 | 最近文件只有右键菜单可用 | 双击 / 回车打开，可移除，失效条目置灰 | 体验 | §5.5 |
| 11 | 可多开，共用数据文件 | 单实例，再次启动把动作转交给已有实例（主窗口按 FR-4.7 处理） | 缺陷修复 | §5.9 |
| 12 | 数据写在当前工作目录与 exe 旁，非原子写 | 用户数据目录 + 原子写 + 版本号；便携模式需显式标记 | 缺陷修复 | §6 |

规格细化过程中还产生了下面这些方案没有逐条提到的调整。它们不改变"总体逻辑"，但同样是行为变化，一并列出供确认：

| # | 旧行为 | v2 行为 | 规格 |
|---|---|---|---|
| 13 | 默认文件夹是当前工作目录（提权启动时为 `System32`） | 默认为空，由用户显式选择 | FR-1.3 |
| 14 | 文件夹只能通过对话框选择，路径不可键入；"确定"不校验；选择器不定位到当前目录 | 路径可键入或粘贴，确定时校验；选择器从当前文件夹开始 | FR-1.2、FR-1.3 |
| 15 | 快捷键的修饰键与键名硬编码为英文 | 进入文案表，随界面语言切换 | FR-8.2 |

> 文件夹、类型与自定义扩展名集中在设置对话框、主窗口只读显示文件夹，与旧版一致；后续版本新增的界面框架也可换掉而不影响这一划分。

其余逐条记录于 [`legacy-defects.md`](legacy-defects.md)。

## 附录 B：文案表

`{0}`、`{1}` 为占位符。两列的占位符集合必须一致。

### 通用与应用

| 键 | 简体中文 | English |
|---|---|---|
| `Common.OK` | 确定 | OK |
| `Common.Cancel` | 取消 | Cancel |
| `Common.Yes` | 是 | Yes |
| `Common.No` | 否 | No |
| `Common.Copied` | 已复制 | Copied |
| `App.Title` | RandPlay - 随机文件播放器 | RandPlay - Random File Player |

### 主窗口

| 键 | 简体中文 | English |
|---|---|---|
| `Main.FolderPlaceholder` | 尚未选择文件夹。 | No folder selected yet. |
| `Main.BuildIndex` | 建立索引 | Build index |
| `Main.RebuildIndex` | 重建索引 | Rebuild index |
| `Main.CancelBuild` | 取消 | Cancel |
| `Main.OpenRandom` | 随机打开 | Open random file |
| `Main.RecentFiles` | 最近打开 | Recently opened |
| `Main.Column.FileName` | 文件名 | File name |
| `Main.Column.FolderPath` | 文件夹路径 | Folder path |
| `Main.RecentEmpty` | 打开过的文件会显示在这里。 | Files you open will appear here. |
| `Main.OpenFile` | 打开文件 | Open file |
| `Main.OpenContainingFolder` | 打开所在文件夹 | Open containing folder |
| `Main.RemoveFromList` | 从列表移除 | Remove from list |
| `Main.StatusSeparator` | · | · |

### 索引状态

| 键 | 简体中文 | English |
|---|---|---|
| `Index.None` | 尚未建立索引。 | No index yet. |
| `Index.Ready` | 已索引 {0} 个文件 · {1} | Indexed files: {0} · {1} |
| `Index.Stale` | 文件夹或类型已更改，索引已过期，请重新建立。 | The folder or type changed. Rebuild the index. |
| `Index.Corrupt` | 索引文件已损坏，请重新建立。 | The index file is corrupt. Rebuild it. |
| `Index.Building` | 正在扫描… 已找到 {0} 个文件 | Scanning… {0} files found |
| `Index.Cancelled` | 已取消，保留原有索引。 | Cancelled. The previous index was kept. |
| `Index.Done` | 索引已建立，共 {0} 个文件。 | Index built. Files found: {0}. |
| `Index.EmptyResult` | 未找到匹配的文件，请检查类型与扩展名设置。 | No matching files. Check the type and extension settings. |
| `Index.Skipped` | 跳过了 {0} 个无法访问的文件夹。 | Skipped {0} folders that could not be accessed. |
| `Index.BuildFailed` | 建立索引失败：{0} | Could not build the index: {0} |
| `Index.ConfirmRebuild.Title` | 重建索引 | Rebuild index |
| `Index.ConfirmRebuild.Message` | 已有有效索引（{0} 个文件）。要重新建立吗？ | A valid index already exists ({0} files). Rebuild it? |

### 错误

| 键 | 简体中文 | English |
|---|---|---|
| `Error.Title` | 错误 | Error |
| `Error.NoFolder` | 请先选择文件夹。 | Choose a folder first. |
| `Error.FolderMissing` | 文件夹不存在或无法访问：{0} | The folder does not exist or cannot be accessed: {0} |
| `Error.FolderNotAbsolute` | 请输入完整的绝对路径。 | Enter a full absolute path. |
| `Error.FolderPickerFailed` | 无法打开文件夹选择器：{0} | Cannot open the folder picker: {0} |
| `Error.NoExtensions` | 没有有效的扩展名，请检查类型与扩展名设置。 | There are no valid extensions. Check the type and extension settings. |
| `Error.NoIndex` | 尚未建立索引。 | There is no index yet. |
| `Error.IndexStale` | 索引已过期，请重新建立。 | The index is out of date. Rebuild it. |
| `Error.IndexCorrupt` | 索引文件已损坏，请重新建立。 | The index file is corrupt. Rebuild it. |
| `Error.IndexEmpty` | 索引中没有文件。 | The index contains no files. |
| `Error.IndexWriteFailed` | 无法写入索引文件：{0} | Cannot write the index file: {0} |
| `Error.SettingsSaveFailed` | 无法保存设置：{0} | Cannot save settings: {0} |
| `Error.FilesMissing` | 抽到的文件都已不存在，建议重新建立索引。 | The picked files no longer exist. Rebuild the index. |
| `Error.LaunchFailed` | 无法打开文件：{0} | Cannot open the file: {0} |
| `Error.NoAssociation` | 没有与 .{0} 关联的默认程序。 | No default app is associated with .{0}. |
| `Error.FileMissing` | 文件已不存在。 | The file no longer exists. |
| `Error.FolderOpenFailed` | 无法打开文件夹：{0} | Cannot open the folder: {0} |
| `Error.HotkeyInvalid` | 快捷键需要至少一个修饰键（Ctrl、Alt、Shift 或 Win）加一个普通键。 | A shortcut needs at least one modifier (Ctrl, Alt, Shift or Win) plus another key. |
| `Error.HotkeyConflict` | 无法注册快捷键 {0}，它可能已被其他程序占用。 | Cannot register {0}. Another app may be using it. |
| `Error.HotkeyFailed` | 无法注册快捷键 {0}。 | Cannot register the shortcut {0}. |
| `Error.InstanceUnresponsive` | RandPlay 已在运行，但没有响应。 | RandPlay is already running but is not responding. |
| `Error.UnexpectedTitle` | RandPlay 遇到问题 | RandPlay ran into a problem |
| `Error.UnexpectedBody` | 发生了未处理的错误，详细信息已写入：{0} | An unexpected error occurred. Details were saved to: {0} |

### 设置与快捷键

| 键 | 简体中文 | English |
|---|---|---|
| `Settings.Folder` | 文件夹 | Folder |
| `Settings.FolderPlaceholder` | 选择或输入要索引的文件夹 | Choose or type a folder to index |
| `Settings.Browse` | 更改… | Change… |
| `Settings.FileType` | 类型 | Type |
| `Settings.FileType.Video` | 常见视频文件 | Common video files |
| `Settings.FileType.VideoAll` | 所有视频文件 | All video files |
| `Settings.FileType.Image` | 常见图像文件 | Common image files |
| `Settings.FileType.ImageAll` | 所有图像文件 | All image files |
| `Settings.FileType.Custom` | 自定义 | Custom |
| `Settings.CustomExtensions` | 自定义扩展名 | Custom extensions |
| `Settings.CustomExtensionsHint` | 用分号、逗号或空格分隔，例如 .mkv .mp4 | Separate with semicolons, commas or spaces, e.g. .mkv .mp4 |
| `Settings.Title` | 设置 | Settings |
| `Settings.Language` | 语言 | Language |
| `Settings.Language.Auto` | 跟随系统 | Follow system |
| `Settings.Language.English` | English | English |
| `Settings.Language.Chinese` | 简体中文 | Chinese (Simplified) |
| `Settings.Version` | 版本 {0} | Version {0} |
| `Settings.Hotkey.Group` | 全局快捷键 | Global shortcut |
| `Settings.Hotkey.Enable` | 启用全局快捷键 | Enable global shortcut |
| `Settings.Hotkey.Current` | 当前快捷键 | Current shortcut |
| `Settings.Hotkey.Record` | 录制快捷键… | Record shortcut… |
| `Settings.Hotkey.Recording` | 请按下组合键…（Esc 取消，Backspace 清除） | Press a key combination… (Esc to cancel, Backspace to clear) |
| `Settings.Hotkey.NotSet` | 未设置 | Not set |
| `Settings.Hotkey.WinWarning` | 含 Win 键的组合可能与系统快捷键冲突。 | Shortcuts with Win may conflict with system shortcuts. |
| `Settings.Shortcut.External.Copy` | 复制配置片段 | Copy snippet |
| `Settings.Shortcut.External.Generic` | 当前桌面不支持应用内注册全局快捷键。为你的窗口管理器或合成器绑定下面的命令即可： | This desktop does not support app-registered global shortcuts. Just bind the command below in your window manager or compositor: |
| `Settings.Shortcut.External.CopyFailed` | 复制配置片段失败：{0} | Failed to copy the snippet: {0} |

### 状态栏、对话框与其他

| 键 | 简体中文 | English |
|---|---|---|
| `Status.HotkeyActive` | 快捷键：{0} | Shortcut: {0} |
| `Status.HotkeyDisabled` | 全局快捷键已禁用 | Global shortcut is off |
| `Status.HotkeyFailed` | 全局快捷键注册失败 | Global shortcut registration failed |
| `Status.ExternalShortcut` | 快捷键：由桌面配置触发 | Shortcut: set in your desktop config |
| `Dialog.SelectFolder` | 选择文件夹 | Select a folder |
| `Key.Ctrl` | Ctrl | Ctrl |
| `Key.Shift` | Shift | Shift |
| `Key.Alt` | Alt | Alt |
| `Key.Win` | Win | Win |
| `Key.Space` | 空格 | Space |
| `Key.Return` | 回车 | Enter |
| `Key.Escape` | Esc | Esc |
| `Key.Tab` | Tab | Tab |
| `Key.Back` | 退格 | Backspace |
| `Key.Delete` | 删除 | Delete |
| `Key.Insert` | 插入 | Insert |
| `Key.Home` | Home | Home |
| `Key.End` | End | End |
| `Key.PageUp` | 上翻页 | Page Up |
| `Key.PageDown` | 下翻页 | Page Down |
| `Key.Up` | 上 | Up |
| `Key.Down` | 下 | Down |
| `Key.Left` | 左 | Left |
| `Key.Right` | 右 | Right |
