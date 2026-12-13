using System.Diagnostics;

namespace RandPlay.App.Startup;

/// <summary>“发射后不管”的后台任务不能留未观察异常：失败时至少留下跟踪记录（DI-1 的兜底口径）。</summary>
internal static class TaskObservation
{
    /// <summary>给不等待的任务挂上故障观察：仅在任务失败时把异常写进跟踪日志，不改变任务本身的处理语义。</summary>
    public static void Observe(this Task task)
        => task.ContinueWith(
            faulted => Trace.TraceError(faulted.Exception?.ToString() ?? string.Empty),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
}
