using System.ComponentModel;
using System.Diagnostics;

namespace RandPlay.Platform.Launching;

/// <summary>Windows：通过 ShellExecute 交给系统的文件关联处理程序。</summary>
internal sealed class WindowsLauncher : ILauncher
{
    // Win32 错误码：2、3 目标不存在；1155 没有关联程序；31 关联损坏；1223 用户取消。
    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;
    private const int ErrorGenFailure = 31;
    private const int ErrorNoAssociation = 1155;
    private const int ErrorOperationCancelled = 1223;

    public LaunchResult OpenFile(string path)
    {
        LaunchResult? missing = ProcessLauncher.ValidateTarget(path);
        if (missing is not null)
        {
            return missing.Value;
        }

        // ShellExecute 不提供可判断成败的进程信息，交给系统后即视为成功；
        // 没有关联程序等错误由它直接以异常报告。
        return ProcessLauncher.Start(
            new ProcessStartInfo(path) { UseShellExecute = true },
            exception => Classify(exception.NativeErrorCode),
            quickExitWindow: TimeSpan.Zero);
    }

    private static LaunchFailure Classify(int nativeErrorCode) => nativeErrorCode switch
    {
        ErrorFileNotFound or ErrorPathNotFound => LaunchFailure.TargetMissing,
        ErrorNoAssociation or ErrorGenFailure => LaunchFailure.NoAssociation,
        ErrorOperationCancelled => LaunchFailure.Cancelled,
        _ => LaunchFailure.Unknown,
    };
}
