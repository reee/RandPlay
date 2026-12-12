# 旧版 RandPlay（Win32）实际行为记录

> 本文是"规格侧"的提取记录，描述 **v1.0.0（分支 `main`，提交 `8d0e35f`）实际做了什么**，用于追溯与对照。
> 新版的行为以 [`functional-spec.md`](functional-spec.md) 为准；本文中的缺陷见 [`legacy-defects.md`](legacy-defects.md)。
> 全部结论来自阅读源码（旧实现已从仓库删除，本文中的路径仅作历史记录），未实际运行；依赖系统运行期行为的条目标注"（推断）"。

## 1. 产品定位

Windows 桌面小工具：从用户选定的目录中随机抽取一个文件，用系统默认程序打开。递归索引视频、图像或自定义扩展名的文件；提供图形界面、全局热键、简体中文/英文界面。

- 单实例假设：无（可多开）。
- 线程模型：单线程（仅热键捕获对话框使用 50ms 定时器轮询）。
- 安装方式：免安装，三个文件须同目录：`RandPlay.exe`、`RandPlay_en.dll`、`RandPlay_zh_cn.dll`。

## 2. 常量

| 常量 | 值 |
|---|---|
| 窗口类名 | `RandPlayWindowClass` |
| 索引文件名 | `index.dat` |
| 设置文件名 | `settings.dat` |
| 最近文件上限 | 100 |
| 视频扩展名 | `.mp4` `.avi` `.mkv` `.mov` `.wmv` |
| 图像扩展名 | `.jpg` `.jpeg` `.png` `.gif` `.bmp` |
| 语言取值 | `AUTO_DETECT = -1`、`ENGLISH = 0`、`CHINESE = 1` |
| 默认热键 | Ctrl+Shift+R，默认启用 |

## 3. 启动序列（`wWinMain`）

1. 设置 DPI 感知：`SetProcessDpiAwarenessContext(PER_MONITOR_AWARE_V2)` → 失败则 `SetProcessDpiAwareness`（shcore）→ `SetProcessDPIAware`。
2. `CoInitialize` 并查找清单资源 ID 2（EXE 中不存在，推断为空操作）。
3. `InitCommonControlsEx`。
4. 创建 `SettingsManager`：从 **当前工作目录** 读取 `settings.dat`。
5. `LanguageManager::Initialize`：按设置或系统语言加载语言 DLL。
6. `HotkeyManager::Initialize`：从设置复制热键。
7. 创建 `FileIndexer`（计数为 0）。
8. 注册窗口类并创建窗口。`WM_CREATE` 内依次：加载菜单 → 创建四个子控件 → 读取 `index.dat` 的文件计数 → 刷新状态行 → 注册全局热键（冲突时在窗口可见前弹警告框）。
9. 显示窗口，进入消息循环。
10. 循环结束后删除两个管理器；`SettingsManager` 析构时写回 `settings.dat`。

命令行参数未使用；退出码恒为 0。

## 4. 设置

### 4.1 字段

`struct Settings`（604 字节）：

| 字段 | 类型 | 含义 |
|---|---|---|
| `directory` | `wchar_t[260]` | 目录 |
| `extensionType` | `int` | 0 视频、1 图像、其他为自定义 |
| `customExtension` | `wchar_t[32]` | 自定义扩展名，分号分隔 |
| `language` | `int` | -1 自动、0 英文、1 中文 |
| `openRandomHotkeyModifiers` | `UINT` | `MOD_*` 位 |
| `openRandomHotkeyKey` | `UINT` | 虚拟键码 |
| `hotkeyEnabled` | `bool` | 是否启用 |

### 4.2 默认值（`settings.dat` 打不开时）

| 项 | 默认值 |
|---|---|
| 目录 | 当前工作目录 |
| 扩展名 | `.mp4;.avi;.mkv;.mov;.wmv` |
| 语言 | 自动 |
| 热键 | Ctrl+Shift+R，启用 |

### 4.3 文件位置与读写

- 路径：`Utils::GetAppDataPath() + "\settings.dat"`，而 `GetAppDataPath()` 返回的是 **当前工作目录**。
- 读取：整体 `read` 为结构体；按实际读到的字节数判断版本——不足 604 字节时语言重置为自动、热键重置为默认；目录与扩展名在读到任何字节后即直接采用。
- 写入：设置对话框按"确定"时（仅语言一项会立即写）以及程序退出时；整结构体覆盖写，非原子。
- 无校验：枚举、热键、目录均不校验。
- 类型推断：保存时若扩展名串包含 `.mp4`/`.avi`/`.mkv` 之一则视为视频，否则包含 `.jpg`/`.png`/`.gif` 之一视为图像，否则视为自定义并保存整串。

### 4.4 扩展名类型与有效扩展名

- 类型 0 → 视频列表；类型 1 → 图像列表；其他 → 原样使用自定义串。
- 自定义串不修剪空白、不补点、不转换大小写。

## 5. 索引

### 5.1 扫描规则（`FileIndexer::BuildIndex`）

- 目录或过滤串为空 → 失败。
- 过滤串按 `;` 切分，丢弃空段；若切完为空则把整串当作一个标记。
- `std::filesystem::recursive_directory_iterator`，默认选项：
  - 递归子目录。
  - 仅收集 `is_regular_file()` 为真的条目（跟随文件符号链接）。
  - 不跟随目录符号链接。
  - **包含隐藏与系统文件**。
  - 未设置 `skip_permission_denied`：任一不可访问目录抛异常，**整个构建失败并丢弃全部结果**。
- 匹配：条目的 `path().extension()` 与过滤标记都经 `towlower` 小写后比较相等（仅 ASCII 不区分大小写）；命中一次即加入并停止比较。
  - 标记必须带前导点；`.gitignore` 这类"仅首字符为点"的名称无扩展名，永不匹配。
- 存储路径 = 配置的目录串 + `\` + 条目相对路径，无规范化；目录为相对路径时存相对路径。
- 顺序：操作系统枚举顺序（深度优先），无排序。
- 重复：同一文件只加入一次（命中多个标记时取首个）；无路径去重，文件系统环会重复加入。
- 找到 0 个文件也算成功，写入空索引。

### 5.2 `index.dat` 格式

位置：**可执行文件所在目录**。二进制小端：

```
uint32  numFiles
重复 numFiles 次：
    uint32  length        // wchar_t 个数
    byte[2*length]        // UTF-16LE 路径，无终止符
```

无魔数、版本、时间戳、校验，不记录目录与扩展名。零文件索引恰为 4 个零字节。写入时先截断再写，`fwrite` 结果不检查。

### 5.3 读取

- `LoadIndexCount()`：只读首个 `uint32`；文件不存在或不足 4 字节时计数为 0。不核对文件实际大小。
- `LoadIndex()`：读出全部路径；任何短读即失败。`numFiles` 与 `length` 不校验，直接用于 `reserve`/`resize`。
- 调用时机：启动时读计数；设置对话框按"确定"后读计数；**每次**"打开随机文件"都完整读一遍索引。内存中不缓存路径列表。

## 6. 打开随机文件（`UIHelpers::OpenRandomFile`）

按钮与全局热键走同一函数，依次：

1. `index.dat` 不存在 → 弹"未找到索引文件。请先建立索引。"
2. 读取失败 → 弹"打开索引文件失败。"
3. 列表为空 → 弹"索引中未找到文件。"
4. 抽取：每次新建 `std::random_device` → `std::mt19937` → `uniform_int_distribution`，在 `[0, n-1]` **等概率**取一个下标。无状态、不持久、**不避开连续重复**。
5. `AddToRecentFiles(路径)`。
6. `ShellExecute(NULL, "open", 路径, NULL, NULL, SW_SHOWNORMAL)`，返回值被忽略。

不检查文件是否存在，不检查索引是否对应当前目录或扩展名。

## 7. 最近文件（仅内存）

`AddToRecentFiles(路径)`：

1. 文件不存在则直接返回。
2. 删除与该路径**完全相等**（区分大小写）的已有条目。
3. 插入到最前（索引 0 为最新）。
4. 超过 100 条则截断为 100。
5. 重建列表视图：逐行检查文件是否仍存在，不存在的**不显示但仍占用上限名额**。

显示两列：文件名、所在文件夹路径。条目的完整路径存放在 `lParam`。

操作：仅右键菜单——"打开文件"（文件不存在则弹"所选文件不再存在。"）、"打开文件夹"（文件夹不存在则弹"所选文件夹不再存在。"；否则 `explorer.exe /select,"<路径>"`）。无持久化，程序退出即清空。

## 8. 建立索引（`UIHelpers::BuildIndex`）

1. 目录为空 → 弹"请先选择一个目录。转到 文件 > 设置 以选择目录。"
2. `index.dat` 已存在 → 弹"索引文件已存在。您要重新生成吗？"（是/否）；选否则结束，旧索引保留。
3. 过滤串为空 → 弹"请在设置中选择有效的文件类型或输入自定义扩展名。"
4. **在界面线程同步扫描并写文件**：无进度、不可取消、按钮不置灰、无等待光标。
5. 成功 → 刷新状态行并弹"索引建立成功。找到 %d 个文件。"（含 0 个）。
6. 失败 → 弹"扫描目录时出错。"（扫描异常与写入失败是同一条消息），旧索引保留。

## 9. 全局热键

- 注册：`RegisterHotKey(hwnd, 1, 修饰键, 虚拟键)`；启用但键码为 0 时静默不注册。
- 失败：仅当 `GetLastError() == ERROR_HOTKEY_ALREADY_REGISTERED` 时弹"快捷键注册失败。可能与其他应用程序冲突。"；其他错误静默。
- 未使用 `MOD_NOREPEAT`：长按会连续触发（推断）。
- 触发：`WM_HOTKEY`（id = 1）→ 调用 `OpenRandomFile()`，效果与按钮完全相同。窗口最小化或失焦时同样有效；模态对话框打开期间也会触发（推断）。
- 注销：`WM_DESTROY`。设置对话框按"确定"后先注销再注册；失败的新热键仍会被保存。
- 显示串：固定顺序 `Ctrl+` `Shift+` `Alt+` `Win+` + 键名（`A`–`Z`、`0`–`9`、`F1`–`F24`、`Space` `Enter` `Esc` `Tab` `Back` `Del` `Ins` `Home` `End` `PgUp` `PgDn`，其余显示为 `VK_<十进制>`）；禁用时显示"已禁用"。

### 9.1 热键捕获对话框

模板 `IDD_HOTKEY_CAPTURE_DIALOG` 只存在于语言 DLL；而代码用 `DialogBoxParam(GetModuleHandle(NULL), …)` **从 EXE 加载**，EXE 中没有该模板，因此调用失败，"设置快捷键"按钮无任何反应。若它能够打开，其设计行为是：50ms 定时器轮询 `GetAsyncKeyState`，首个被按下的非修饰键（F1–F24、A–Z、0–9、Space、Enter、Escape、Tab、Back、Delete、Insert）结束捕获，不校验修饰键，Esc 本身也会被当作捕获结果。

## 10. 设置对话框

字段：目录（只读编辑框 + "浏览..."）、文件类型（下拉：视频/图像/自定义）、自定义扩展名（仅类型为自定义时可用）、语言（下拉：自动/英语/中文）、启用全局热键（复选框）、当前热键（只读）、"设置快捷键"按钮。

- 选择目录使用 `SHBrowseForFolder`（`BIF_RETURNONLYFSDIRS | BIF_NEWDIALOGSTYLE`），不定位到当前目录，路径不可键入或粘贴。
- "确定"：读取各控件（目录截断 260 字符，自定义扩展名截断 31 字符）→ 写入管理器 → 保存语言 → 保存热键 → 重读索引计数 → 刷新状态行 → （语言切换分支，恒不执行）→ 重新注册热键 → 关闭。
- "取消"：直接关闭，不回滚；但对话框打开期间对 `HotkeyManager` 静态量的修改不会恢复。
- 换目录或类型不会使索引失效，也不会提示重建。

## 11. 语言

- 自动检测：`GetUserDefaultLCID()` 为主语言 0x04 且子语言为简体（或恰为 0x0804 / 0x1004）→ 中文；否则对 `GetUserDefaultUILanguage()` 做同样判断；否则英文。繁体中文与其他语言均映射为英文。区域格式优先于显示语言。
- 加载：中文 → `RandPlay_zh_cn.dll`；其他 → `RandPlay_en.dll`（`LOAD_LIBRARY_AS_IMAGE_RESOURCE`）。中文 DLL 加载失败时改试 `RandPlay_en.dll`，再失败则使用 EXE 内嵌的**英文字符串表**（EXE 中没有菜单与对话框模板）。
- 字符串：51 条（ID 1000–1050），中英两套键完全一致，经 `LoadStringW` 读入 512 字符缓冲。
- 切换：选择结果写入设置，但**界面文本要到下次启动才更新**（切换分支的判断条件恒为假）。

## 12. 界面

### 12.1 主窗口

- 标题"RandPlay - Random File Player / RandPlay - 随机文件播放器"，600×400（96 DPI 下经 `ScaleDPI` 缩放），无最小尺寸，位置不记忆。
- 菜单栏：**文件**(&F) → **设置...**(&S)、分隔线、**退出**(&X)。无快捷键表；唯一的按键绑定是全局热键。
- 控件（96 DPI，边距 10）：

| 控件 | 位置 | 尺寸 | 文本 |
|---|---|---|---|
| 建立索引按钮 | 10, 10 | 120×30 | Build Index / 建立索引 |
| 打开随机文件按钮 | 135, 10 | 120×30 | Open Random File / 打开随机文件 |
| 最近文件列表（报表视图，单选，整行选中） | 10, 45 | 宽随窗口，高随窗口 | 列：File Name(140px) / 文件名、Folder Path / 文件夹路径 |
| 状态行（绿色 RGB(0,128,0)） | 底部 | 高 24 | 见下 |

- 状态行格式：`Current Folder: <目录>  |  Indexed Files: <index.dat 头部计数>`；目录为空时为"No folder selected"。
- 调整大小时只移动列表与状态行；按钮与列宽不重算。

### 12.2 全部消息框

| 触发 | 文案（英 / 中） | 标题 | 形式 |
|---|---|---|---|
| 建索引时目录为空 | Please select a directory first. Go to File > Settings to select a directory. / 请先选择一个目录。转到 文件 > 设置 以选择目录。 | Error / 错误 | 确定 + 错误图标 |
| 建索引时索引已存在 | An index file already exists. Do you want to rebuild it? / 索引文件已存在。您要重新生成吗？ | Confirm Rebuild / 确认重建 | 是/否 + 询问图标 |
| 建索引时过滤串为空 | Please select a valid file type or enter a custom extension in the settings. / 请在设置中选择有效的文件类型或输入自定义扩展名。 | Error | 确定 + 错误图标 |
| 建索引成功 | Index built successfully. Found %d files. / 索引建立成功。找到 %d 个文件。 | Success / 成功 | 确定 + 信息图标 |
| 建索引失败 | Error scanning directory. / 扫描目录时出错。 | Error | 确定 + 错误图标 |
| 打开随机时无索引文件 | Index file not found. Please build the index first. / 未找到索引文件。请先建立索引。 | Error | 确定 + 错误图标 |
| 打开随机时索引读取失败 | Failed to open index file. / 打开索引文件失败。 | Error | 确定 + 错误图标 |
| 打开随机时索引为空 | No files found in the index. / 索引中未找到文件。 | Error | 确定 + 错误图标 |
| 右键"打开文件"但文件已不存在 | The selected file no longer exists. / 所选文件不再存在。 | Error | 确定 + 错误图标 |
| 右键"打开文件夹"但文件夹已不存在 | The selected folder no longer exists. / 所选文件夹不再存在。 | Error | 确定 + 错误图标 |
| 热键注册冲突 | Failed to register hotkey. It may conflict with another application. / 快捷键注册失败。可能与其他应用程序冲突。 | Error | 确定 + 警告图标 |

### 12.3 其余界面文案

| 场景 | 英 | 中 |
|---|---|---|
| 选目录对话框标题 | Select a directory | 选择目录 |
| 浏览按钮 | Browse... | 浏览... |
| 设置标题 | Settings | 设置 |
| 确定按钮 | OK | 确定 |
| 取消按钮 | Cancel | 取消 |
| 文件类型下拉项 | Video Files / Image Files / Custom Extension | 视频文件 / 图像文件 / 自定义扩展名 |
| 语言下拉项 | Auto Detect / English / Chinese | 自动检测 / 英语 / 中文 |
| 启用热键复选框 | Enable global hotkey | 启用全局快捷键 |
| 设置快捷键按钮 | Set Hotkey | 设置快捷键 |
| 热键已禁用 | Disabled | 已禁用 |

### 12.4 字体与 DPI

- 全部控件使用 9pt "Microsoft YaHei UI"（`GB2312_CHARSET`、ClearType），注释承诺的 Segoe UI 回退并未实现。
- 缩放一律使用主显示器 DPI；换到不同 DPI 的显示器时只重建字体，不重算按钮与列宽。

## 13. 退出

- 关闭窗口或"文件 > 退出"：注销热键、释放列表 `lParam`、退出循环、保存设置、退出。无确认提示。
- 不保存：最近文件、窗口位置与大小。

## 14. 构建与分发（旧版）

- CMake + MSVC，C++17；产物 `RandPlay.exe`、`RandPlay_en.dll`、`RandPlay_zh_cn.dll` 输出到 `build\bin\<Config>\`。
- `scripts\build_release.bat` 生成 `dist\RandPlay_1.0.0\`（exe + 两个 dll + ico + README + LICENSE + 自动生成的 `VERSION.txt`、`HOW_TO_USE.txt`）。
