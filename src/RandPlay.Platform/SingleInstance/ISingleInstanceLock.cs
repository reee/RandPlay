namespace RandPlay.Platform.SingleInstance;

/// <summary>单实例锁（功能规格 FR-9.1）。释放发生在 <see cref="IDisposable.Dispose"/> 或进程退出时。</summary>
public interface ISingleInstanceLock : IDisposable
{
    /// <summary>
    /// 尝试取得锁：<c>true</c> 表示本进程是唯一运行的实例；
    /// <c>false</c> 表示已有实例在运行，调用方应转发动作后退出。
    /// </summary>
    bool TryAcquire();
}
