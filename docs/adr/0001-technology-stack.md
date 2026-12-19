# ADR-0001：技术栈采用 C# / .NET 10 + Avalonia 12

- **状态**：已采纳（2026-12-12）；Windows 的分发方式（自包含）已被 [ADR-0007](0007-windows-framework-dependent.md) 取代。
- **背景**：v1 为 C++17 / Win32，仅支持 Windows。重写要求原生支持 Windows 与 Arch Linux。

## 决定

- 语言与运行时：**C# / .NET 10（LTS）**。
- 界面框架：**Avalonia 12**（当前 12.2.1），MVVM 模式，`CommunityToolkit.Mvvm`。
- Avalonia 相关的依赖以官方 12.2.1 应用模板为准，版本彼此保持一致：`Avalonia`、`Avalonia.Desktop`、`Avalonia.Themes.Fluent2`，以及仅 Debug 构建带入资产的 `AvaloniaUI.DiagnosticsSupport`（开发期诊断工具）。模板里的 `Avalonia.Fonts.Inter` 已按 UI-8（使用系统界面字体）移除，见 ADR-0006。
- 测试：xUnit v3；界面装配层目前由人工 parity 清单覆盖，`Avalonia.Headless` 尚未引入。

## 理由

- 一套代码、一套工程文件在两个平台上构建，无需 MSVC / GCC 两套工具链与各自的原生构建脚本。
- 设置存储、后台任务、JSON、命名管道、加密随机数均为 .NET 基础库自带，依赖面小。
- Avalonia 为 MIT 许可，自带 HiDPI、主题跟随系统、桌面门户文件选择器；Linux 上 X11 与 Wayland 两个后端可选。
- 开发者本机已有 .NET 10 SDK 与 Avalonia 使用经验。

## 曾考虑的方案

- **Qt 6 Widgets / wxWidgets**：生态成熟、包体更小（wx 使用原生控件），但仍需维护两平台的原生构建与依赖；运行时切换语言的体验不如 MVVM + 绑定自然。
- **Win32 + GTK 双后端**：界面需写两套，维护成本约翻倍。

## 后果

- 运行时体积显著大于 v1（v1 不足 1 MB）。Windows 端原以自包含方式发布以免除用户安装 .NET，现已改为框架依赖（依赖系统 .NET 10 或更高版本运行时，见 ADR-0007）；Arch 端依赖系统的 `dotnet-runtime`。
- 语言从 C++ 变为 C#，v1 代码没有任何可复用之处——这与净室重写的目标一致。
- `Avalonia.Controls.DataGrid` 的发布节奏落后于主包（停在 12.1.x），不引入；表格用内置 `ListBox` 实现。
