using System.ComponentModel;
using System.Diagnostics;

namespace RandPlay.Platform.Launching;

/// <summary>Linux：交给 freedesktop.org 规定的 <c>xdg-open</c>。</summary>
internal sealed class XdgOpenLauncher : ILauncher
{
    private const string XdgOpen = "xdg-open";

    // Win32 错误码 2、3：找不到要执行的程序。
    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;

    // xdg-open 找不到处理程序时会很快以非零码退出；它也可能阻塞到被启动的程序退出，所以只等这么久。
    private static readonly TimeSpan QuickExitWindow = TimeSpan.FromSeconds(2);

    public LaunchResult OpenFile(string path)
    {
        LaunchResult? missing = ProcessLauncher.ValidateTarget(path);
        if (missing is not null)
        {
            return missing.Value;
        }

        var startInfo = new ProcessStartInfo(XdgOpen)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add(path);

        return ProcessLauncher.Start(startInfo, ClassifyException, QuickExitWindow);
    }

    private static LaunchFailure ClassifyException(Win32Exception exception)
        => exception.NativeErrorCode is ErrorFileNotFound or ErrorPathNotFound
            ? LaunchFailure.NoAssociation
            : LaunchFailure.Unknown;
}
