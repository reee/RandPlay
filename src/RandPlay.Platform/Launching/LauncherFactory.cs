namespace RandPlay.Platform.Launching;

/// <summary>按当前操作系统创建启动器实现。</summary>
public static class LauncherFactory
{
    public static ILauncher Create()
        => OperatingSystem.IsWindows() ? new WindowsLauncher() : (ILauncher)new XdgOpenLauncher();
}
