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

    /// <summary>
    /// 资源管理器打开文件所在目录并选中该文件（功能规格 §5.10）。
    /// <c>/select,</c> 必须与路径连写成一个参数，所以这里用字符串形式的参数而不是 ArgumentList。
    /// </summary>
    public LaunchResult OpenContainingFolder(string path)
    {
        LaunchResult? missing = ProcessLauncher.ValidateTarget(path);
        if (missing is not null)
        {
            return missing.Value;
        }

        // 资源管理器即使成功也常以非零码退出，所以不设"快速退出即失败"的判定窗口。
        var startInfo = new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"")
        {
            UseShellExecute = false,
        };

        return ProcessLauncher.Start(startInfo, _ => LaunchFailure.Unknown, quickExitWindow: TimeSpan.Zero);
    }

    private static LaunchFailure Classify(int nativeErrorCode) => nativeErrorCode switch
    {
        ErrorFileNotFound or ErrorPathNotFound => LaunchFailure.TargetMissing,
        ErrorNoAssociation or ErrorGenFailure => LaunchFailure.NoAssociation,
        ErrorOperationCancelled => LaunchFailure.Cancelled,
        _ => LaunchFailure.Unknown,
    };
}
