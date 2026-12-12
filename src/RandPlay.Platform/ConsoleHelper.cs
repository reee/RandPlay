using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace RandPlay.Platform;

/// <summary>与控制台相关的平台辅助。</summary>
public static class ConsoleHelper
{
    /// <summary>
    /// 图形界面的进程不会自动连接父进程的控制台。需要在命令行输出结果（用法、版本号）之前调用，
    /// 否则在 Windows 终端中看不到任何输出。
    /// </summary>
    public static void AttachToParentConsole()
    {
        if (OperatingSystem.IsWindows())
        {
            NativeMethods.AttachConsole(NativeMethods.AttachParentProcess);
        }
    }

    [SupportedOSPlatform("windows")]
    private static class NativeMethods
    {
        public const uint AttachParentProcess = 0xFFFFFFFF;

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool AttachConsole(uint processId);
    }
}
