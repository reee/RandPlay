# RandPlay - Random File Player

RandPlay randomly opens a file from a folder you choose, using the system's default application.
It indexes the files that match a video, image, or custom extension set, and keeps the GUI
deliberately small: pick a folder, build an index, open a random file, review what you opened
recently.

Cross-platform: **Windows** and **Arch Linux** (niri, Wayland). Built with **C# / .NET 10** and
**Avalonia 12**.

## Status

This repository is the v2 rewrite. The complete target behaviour is specified in
[`docs/spec/functional-spec.md`](docs/spec/functional-spec.md). The in-app global shortcut on
Windows, the Linux route via a `randplay --open-random` desktop binding, single instance with
command forwarding, the Arch desktop entry and the native Wayland backend (with X11 fallback) are
all implemented.

## Features

- Recursively index a folder by file type (video, image) or by custom extensions
- Build, rebuild and cancel indexing; the scan runs in the background
- Open a random indexed file with the system default application
- Global shortcut: an in-app hotkey on Windows; on Linux bind `randplay --open-random` to a key in
  your desktop environment
- Single instance: a second launch forwards its action to the running instance instead of opening
  another window; Windows and plain X11 sessions try to bring the window to the foreground, while
  Wayland sessions request no activation or mapping and only the action runs (FR-4.7)
- Recently opened list (newest first, capped at 100) with *Open file*, *Open containing folder*
  and *Remove from list*
- *Open containing folder* selects the file in Explorer on Windows and asks the Linux file
  manager through `org.freedesktop.FileManager1.ShowItems`, falling back to opening the folder
- Settings for folder, file type, custom extensions and language (Simplified Chinese / English,
  following the system by default)
- Fixed light theme with the system UI font, HiDPI-ready
- Portable mode (`portable` marker next to the executable) and `--data-dir`
- Command line: `--version`, `--help`, `--data-dir <path>`, `--open-random` (forwards the action
  to a running instance, otherwise starts up and opens a random file)

## Build and run

Requires the .NET 10 or later SDK. From the repository root:

```
dotnet build RandPlay.sln -c Release
dotnet test --solution RandPlay.sln
dotnet run --project src/RandPlay.App
```

## Packaging

Version numbers and package file names come from [`Directory.Build.props`](Directory.Build.props).

Windows (PowerShell; framework-dependent single-file executable plus `LICENSE`, `README.md` and
`THIRD-PARTY-NOTICES.md`; the target machine needs the
[.NET 10 or later runtime](https://dotnet.microsoft.com/download/dotnet)):

```
powershell -ExecutionPolicy Bypass -File packaging/windows/pack.ps1
```

Output: `dist/RandPlay-<version>-win-x64.zip` (pass `-Runtime win-arm64` for ARM64).
The package does not bundle the .NET runtime; see `docs/adr/0007-windows-framework-dependent.md`.

Arch Linux (requires `base-devel`, `git` and `dotnet-sdk`; the package itself depends on `dotnet-runtime`):

```
bash packaging/arch/build.sh
```

Output: `dist/arch/randplay-<version>-1-<arch>.pkg.tar.zst`, ready for `sudo pacman -U`.
Pass `--dirty` to package the current working tree instead of `HEAD`.

## Data locations

| File | Windows | Linux | Portable mode |
|---|---|---|---|
| `settings.json` | `%APPDATA%\RandPlay\` | `$XDG_CONFIG_HOME/randplay/` | `<exe>/data/` |
| `index.json` | `%LOCALAPPDATA%\RandPlay\` | `$XDG_DATA_HOME/randplay/` | `<exe>/data/` |

Portable mode is enabled by a file named `portable` next to the executable; `--data-dir` overrides
both locations. See [`docs/adr/0002-data-locations-and-formats.md`](docs/adr/0002-data-locations-and-formats.md).

## Project structure

```
RandPlay/
├── src/
│   ├── RandPlay.App/       Avalonia UI, view models, localization, startup
│   ├── RandPlay.Core/      Settings, index, scanning, recent files, atomic writes
│   └── RandPlay.Platform/  Launcher, console attach, native message box
├── tests/                  App and Core tests plus shared helpers
├── docs/
│   ├── spec/               Functional spec and verification checklist
│   ├── adr/                Architecture decision records
│   └── research/           Research archives
├── packaging/              Windows and Arch Linux packaging scripts
├── RandPlay.sln
└── AGENTS.md               Guidance for coding agents
```

## License

MIT. See [`LICENSE`](LICENSE).

---

# RandPlay - 随机文件播放器

RandPlay 从你选定的文件夹里**随机抽取一个文件，用系统默认程序打开**。它按视频、图像或自定义
扩展名建立索引，界面刻意保持简单：选文件夹、建立索引、随机打开、查看最近打开。

跨平台：**Windows** 与 **Arch Linux**（niri，Wayland）。使用 **C# / .NET 10** 与
**Avalonia 12** 编写。

## 状态

本仓库是 v2 重写。完整的目标行为见
[`docs/spec/functional-spec.md`](docs/spec/functional-spec.md)。全局快捷键（Windows 应用内注册，
Linux 通过绑定 `randplay --open-random`）、单实例与命令转发、Arch 桌面入口、原生 Wayland 后端
（失败时回退 X11）均已实现。

## 功能

- 按文件类型（视频、图像）或自定义扩展名递归建立索引
- 建立、重建与取消索引，扫描在后台进行
- 用系统默认程序随机打开索引中的文件
- 全局快捷键：Windows 应用内快捷键；Linux 由你在桌面环境中绑定 `randplay --open-random`
- 单实例：重复启动不再新开窗口，而是把动作转发给运行中的实例；Windows 与纯 X11 桌面尝试把已有
  窗口带到前台，Wayland 会话不请求激活/映射，只执行动作（FR-4.7）
- 最近打开列表（最新在前，上限 100 项）：打开文件、打开所在文件夹、从列表移除
- 打开所在文件夹：Windows 在资源管理器中选中文件；Linux 通过
  `org.freedesktop.FileManager1.ShowItems` 请求文件管理器，失败时回退为打开文件夹
- 设置文件夹、文件类型、自定义扩展名与语言（简体中文 / 英文，默认跟随系统）
- 固定浅色主题、系统界面字体，支持高 DPI
- 便携模式（可执行文件旁的 `portable` 标记文件）与 `--data-dir`
- 命令行：`--version`、`--help`、`--data-dir <路径>`、`--open-random`（已有实例时转发动作，
  否则启动后打开随机文件）

## 构建与运行

需要 .NET 10 或更高版本 SDK。在仓库根目录执行：

```
dotnet build RandPlay.sln -c Release
dotnet test --solution RandPlay.sln
dotnet run --project src/RandPlay.App
```

## 打包

版本号与包文件名都取自 [`Directory.Build.props`](Directory.Build.props)。

Windows（PowerShell；框架依赖单文件可执行程序 + `LICENSE` + `README.md` + `THIRD-PARTY-NOTICES.md`；
目标机器需安装 [.NET 10 或更高版本运行时](https://dotnet.microsoft.com/download/dotnet)）：

```
powershell -ExecutionPolicy Bypass -File packaging/windows/pack.ps1
```

产物：`dist/RandPlay-<版本>-win-x64.zip`（ARM64 用 `-Runtime win-arm64`）。
包内不含 .NET 运行时，详见 [`docs/adr/0007-windows-framework-dependent.md`](docs/adr/0007-windows-framework-dependent.md)。

Arch Linux（需要 `base-devel`、`git` 与 `dotnet-sdk`，包本身依赖 `dotnet-runtime`）：

```
bash packaging/arch/build.sh
```

产物：`dist/arch/randplay-<版本>-1-<架构>.pkg.tar.zst`，可直接 `sudo pacman -U` 安装。
加 `--dirty` 可打包当前工作树（含未提交改动）而不是 `HEAD`。

## 数据位置

| 文件 | Windows | Linux | 便携模式 |
|---|---|---|---|
| `settings.json` | `%APPDATA%\RandPlay\` | `$XDG_CONFIG_HOME/randplay/` | `<exe>/data/` |
| `index.json` | `%LOCALAPPDATA%\RandPlay\` | `$XDG_DATA_HOME/randplay/` | `<exe>/data/` |

可执行文件旁存在名为 `portable` 的文件时进入便携模式；`--data-dir` 的优先级高于两者。详见
[`docs/adr/0002-data-locations-and-formats.md`](docs/adr/0002-data-locations-and-formats.md)。

## 项目结构

```
RandPlay/
├── src/
│   ├── RandPlay.App/       Avalonia 界面、视图模型、本地化、启动
│   ├── RandPlay.Core/      设置、索引、扫描、最近文件、原子写入
│   └── RandPlay.Platform/  启动器、控制台附着、原生消息框
├── tests/                  应用与核心测试及公共辅助
├── docs/
│   ├── spec/               功能规格与验证清单
│   ├── adr/                架构决策记录
│   └── research/           调研存档
├── packaging/              Windows 与 Arch Linux 打包脚本
├── RandPlay.sln
└── AGENTS.md               编码代理的工作指引
```

## 许可

MIT，见 [`LICENSE`](LICENSE)。
