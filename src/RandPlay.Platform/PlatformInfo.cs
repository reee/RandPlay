using RandPlay.Core;

namespace RandPlay.Platform;

/// <summary>当前操作系统的、核心层不该知道的那些事实。</summary>
public static class PlatformInfo
{
    /// <summary>
    /// 数据目录下以应用命名的子目录名。Windows 沿用产品名的大小写；
    /// 其他平台遵循小写惯例，与命令名一致。
    /// </summary>
    public static string DataFolderName
        => OperatingSystem.IsWindows() ? AppInfo.ProductName : AppInfo.DesktopAppId;

    /// <summary>
    /// 环境是否运行在 niri 下（功能规格 FR-8.15）：环境变量 <c>XDG_CURRENT_DESKTOP</c>
    /// 不区分大小写地等于 <c>niri</c>。纯函数，便于测试。
    /// </summary>
    public static bool IsNiri(string? xdgCurrentDesktop)
        => string.Equals(xdgCurrentDesktop, "niri", StringComparison.OrdinalIgnoreCase);

    /// <summary>按当前进程的环境变量判定是否在 niri 下。</summary>
    public static bool IsNiriDesktop => IsNiri(Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP"));

    /// <summary>
    /// niri 配置文件路径（功能规格 FR-8.17）：<c>$XDG_CONFIG_HOME/niri/config.kdl</c>，
    /// 未设置 <c>XDG_CONFIG_HOME</c> 时用 <c>~/.config</c>。
    /// </summary>
    public static string NiriConfigPath
    {
        get
        {
            string? configDirectory = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            if (string.IsNullOrEmpty(configDirectory))
            {
                configDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
            }

            return Path.Combine(configDirectory, "niri", "config.kdl");
        }
    }
}
