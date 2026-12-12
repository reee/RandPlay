namespace RandPlay.Platform.Launching;

/// <summary>启动失败的原因类别。</summary>
public enum LaunchFailure
{
    None = 0,

    /// <summary>目标文件或文件夹不存在。</summary>
    TargetMissing,

    /// <summary>系统没有为该文件类型注册默认程序。</summary>
    NoAssociation,

    /// <summary>用户在系统对话框中取消了操作。</summary>
    Cancelled,

    /// <summary>其他错误，详见 <see cref="LaunchResult.Error"/>。</summary>
    Unknown,
}

/// <summary>一次"用默认程序打开"操作的结果。没有失败原因就是成功，<c>default</c> 即成功。</summary>
public readonly record struct LaunchResult(LaunchFailure Failure, string? Error)
{
    public static LaunchResult Ok { get; } = new(LaunchFailure.None, null);

    public bool Success => Failure == LaunchFailure.None;

    public static LaunchResult Fail(LaunchFailure failure, string? error = null)
        => failure == LaunchFailure.None
            ? throw new ArgumentException("A failed result needs a failure kind.", nameof(failure))
            : new LaunchResult(failure, error);
}
