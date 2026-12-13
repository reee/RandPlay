namespace RandPlay.Platform.SingleInstance;

/// <summary>Windows 的单实例锁：当前会话内的命名 Mutex（功能规格 FR-9.1）。</summary>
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

        _mutex = new Mutex(initiallyOwned: false, _name, out bool createdNew);
        if (createdNew)
        {
            _acquired = true;
        }
        else
        {
            try
            {
                _acquired = _mutex.WaitOne(TimeSpan.Zero);
            }
            catch (AbandonedMutexException)
            {
                // 上一个持有者未释放就退出了：Mutex 已转移给本进程，锁归我们。
                _acquired = true;
            }
        }

        if (!_acquired)
        {
            _mutex.Dispose();
            _mutex = null;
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
}
