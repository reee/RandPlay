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
}
