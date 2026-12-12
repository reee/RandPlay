using RandPlay.Core;
using RandPlay.Platform;

namespace RandPlay.App.Startup;

/// <summary>按命令行与平台规则解析数据目录（功能规格 §6.5）。启动的任何阶段都可以调用。</summary>
internal static class AppPathResolver
{
    public static AppPaths Resolve(CommandLineOptions? options)
        => AppPaths.Resolve(PlatformInfo.DataFolderName, options?.DataDirectory);
}
