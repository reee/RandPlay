using RandPlay.Core;

namespace RandPlay.Platform;

/// <summary>当前操作系统的、核心层不该知道的那些事实。</summary>
public static class PlatformInfo
{
    /// <summary>当前是否运行在 Windows 上。</summary>
    public static bool IsWindows => OperatingSystem.IsWindows();

    /// <summary>当前是否运行在 Linux 上。</summary>
    public static bool IsLinux => OperatingSystem.IsLinux();

    /// <summary>
    /// 数据目录下以应用命名的子目录名。Windows 沿用产品名的大小写；
    /// 其他平台遵循小写惯例，与命令名一致。
    /// </summary>
    public static string DataFolderName
        => OperatingSystem.IsWindows() ? AppInfo.ProductName : AppInfo.DesktopAppId;

    /// <summary>
    /// 当前是否处于 Wayland 会话（含 X11 窗口后端经兼容层跑在 Wayland 上的情形）。
    /// 功能规格 FR-4.7 的口径依据：Wayland 会话下后台触发不发窗口激活请求。
    /// </summary>
    public static bool IsWaylandSession
        => DetectWaylandSession(Environment.GetEnvironmentVariable);

    /// <summary>
    /// Wayland 会话检测：<c>WAYLAND_DISPLAY</c> 有值表示会话里有 Wayland 套接字；
    /// <c>XDG_SESSION_TYPE=wayland</c> 是登录会话标记。任一命中即判为 Wayland 会话。
    /// 环境变量读取器参数化以便单元测试。
    /// </summary>
    public static bool DetectWaylandSession(Func<string, string?> getEnvironmentVariable)
        => !string.IsNullOrEmpty(getEnvironmentVariable("WAYLAND_DISPLAY"))
            || string.Equals(getEnvironmentVariable("XDG_SESSION_TYPE"), "wayland", StringComparison.OrdinalIgnoreCase);
}
