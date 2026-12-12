using System.ComponentModel;
using System.Diagnostics;

namespace RandPlay.Platform.Launching;

/// <summary>启动外部程序并归纳结果的共用逻辑。</summary>
internal static class ProcessLauncher
{
    /// <summary>目标文件已不存在时返回"目标不存在"的结果；否则返回 <c>null</c>。</summary>
    public static LaunchResult? ValidateTarget(string path)
        => File.Exists(path) ? null : LaunchResult.Fail(LaunchFailure.TargetMissing, path);

    /// <summary>
    /// 启动一个进程。<paramref name="quickExitWindow"/> 大于零时，进程若在这段时间内就以非零码退出，
    /// 视为启动失败；用于 <c>xdg-open</c> 这类"把请求转交给别的程序"的启动器。
    /// </summary>
    public static LaunchResult Start(
        ProcessStartInfo startInfo,
        Func<Win32Exception, LaunchFailure> classifyException,
        TimeSpan quickExitWindow)
    {
        try
        {
            using Process? process = Process.Start(startInfo);
            if (process is null)
            {
                return LaunchResult.Fail(LaunchFailure.Unknown, "Process.Start returned null.");
            }

            if (quickExitWindow > TimeSpan.Zero
                && process.WaitForExit(quickExitWindow)
                && process.ExitCode != 0)
            {
                return LaunchResult.Fail(
                    LaunchFailure.Unknown,
                    $"The launcher exited with code {process.ExitCode} immediately.");
            }

            return LaunchResult.Ok;
        }
        catch (Win32Exception exception)
        {
            return LaunchResult.Fail(classifyException(exception), exception.Message);
        }
    }
}
