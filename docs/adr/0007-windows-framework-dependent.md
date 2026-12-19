# ADR-0007：Windows 包改为框架依赖分发

- **状态**：已采纳（2026-12-12），2026-12-19 增补运行时滚转决定；取代 [ADR-0001](0001-technology-stack.md) 中"Windows 端以自包含方式发布"的分发决定。

## 背景

自包含单文件（`PublishSingleFile` + `EnableCompressionInSingleFile`）打出的 Windows 便携 zip 约 41 MB（解压后更大），其中绝大部分是随包分发的 .NET 运行库与 JIT 等原生组件。评估过降低体积的常规手段：IL 裁剪受 Avalonia 与 `JsonSerializer` 反射约束、需要额外的裁剪配置与回归；NativeAOT 需要为 JSON 引入源生成器并做完整回归，复杂度与收益不成比例。同一时期 Arch 包本就依赖系统的 `dotnet-runtime`，两个平台的分发模型因此不一致。

## 决定

- Windows 包改为**框架依赖**：仍然发布单文件 `RandPlay.exe`，但使用 `--self-contained false`，依赖目标机器已安装的 **.NET 10 或更高版本运行时**。
- 框架依赖产物（应用与测试）统一启用**主版本运行时滚转**（`Directory.Build.props` 中的 `RollForward=Major`）：机器缺少 .NET 10 运行时时滚转到更高主版本运行，已安装 .NET 10 时仍优先使用 .NET 10。因此要求系统安装 .NET 10 或更高版本的运行时。
- 包内容仍为 exe、`LICENSE`、说明与第三方声明；分发说明必须写明运行时要求。
- 同步修改功能规格 NFR-7 与 §11（本 ADR 是那次规格变更的依据）。

## 后果

- 包体显著减小：不再携带自包含发布解压后约 60 MB 的托管运行库与 JIT 等原生组件，框架依赖的 zip 当前约 11 MB；但用户需先安装 .NET 10 或更高版本运行时；均未安装时由 .NET 主机在启动阶段给出提示。
- Windows 与 Arch 的分发模型一致，都不随包分发运行时；打包脚本不再需要自包含发布相关的裁剪配置。
- 若将来重新要求"免安装运行时"，需要重新引入自包含发布（以及可能的裁剪/AOT 工作），并另立 ADR。
