namespace RandPlay.Platform.SingleInstance;

/// <summary>
/// Windows 的单实例锁：命名 Mutex（功能规格 FR-9.1）。优先使用 <c>Global\</c> 前缀，
/// 否则同一用户在 console 与 RDP 会话里各有一个会话内命名空间，两处能双开同一数据目录。
/// </summary>
public sealed class WindowsInstanceLock : ISingleInstanceLock
{
    private readonly string _name;
    private Mutex? _mutex;
    private bool _acquired;

    public WindowsInstanceLock(string name) => _name = name;

    public bool TryAcquire()
    {
        if (_acquired)
        {
            return true;
        }

        // 先尝试 Global\ 前缀：让跨会话（console / RDP）的同一用户实例互相看见。
        LockAttempt attempt = TryAcquireMutex("Global\\" + _name, out Mutex? globalMutex);
        if (attempt == LockAttempt.Acquired)
        {
            _mutex = globalMutex;
            _acquired = true;
            return true;
        }

        if (attempt == LockAttempt.Held)
        {
            // 另一会话已持锁：这正是 FR-9.1 要拦的情形，不回退。
            return false;
        }

        // 回退到会话内原名：受限环境（缺少"创建全局对象"特权、名称超限）无法创建 Global 对象，
        // 此时至少保证会话内单实例。
        if (TryAcquireMutex(_name, out Mutex? localMutex) == LockAttempt.Acquired)
        {
            _mutex = localMutex;
            _acquired = true;
        }

        return _acquired;
    }

    public void Dispose()
    {
        if (_mutex is null)
        {
            return;
        }

        if (_acquired)
        {
            _mutex.ReleaseMutex();
        }

        _mutex.Dispose();
        _mutex = null;
        _acquired = false;
    }

    /// <summary>一次 Mutex 申请的结果。Held 与 Unavailable 必须区分：前者是别人持锁（拦），后者是创建失败（回退）。</summary>
    private enum LockAttempt
    {
        Acquired,
        Held,
        Unavailable,
    }

    private static LockAttempt TryAcquireMutex(string name, out Mutex? mutex)
    {
        mutex = null;
        Mutex candidate;
        try
        {
            candidate = new Mutex(initiallyOwned: false, name, out _);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or ArgumentException)
        {
            return LockAttempt.Unavailable;
        }

        // 无论 Mutex 是不是本进程首次创建，都显式 WaitOne 取得所有权：
        // initiallyOwned:false 即使 createdNew 也不持有它，不取所有权的话 Dispose 的
        // ReleaseMutex 会抛"从未同步的代码块调用"（正常退出路径崩溃）。
        bool acquired;
        try
        {
            acquired = candidate.WaitOne(TimeSpan.Zero);
        }
        catch (AbandonedMutexException)
        {
            // 上一个持有者未释放就退出了：Mutex 已转移给本进程，所有权归我们。
            acquired = true;
        }

        if (!acquired)
        {
            candidate.Dispose();
            return LockAttempt.Held;
        }

        mutex = candidate;
        return LockAttempt.Acquired;
    }
}
