namespace RandPlay.Platform.SingleInstance;

/// <summary>
/// Linux 上用锁文件实现的单实例锁（功能规格 FR-9.1）：.NET 在 Unix 上以 flock 落实
/// <see cref="FileShare.None"/>，文件被独占期间其他进程无法再次以独占方式打开它。
/// </summary>
public sealed class UnixInstanceLock : ISingleInstanceLock
{
    private readonly string _lockFilePath;
    private FileStream? _handle;

    public UnixInstanceLock(string lockFilePath) => _lockFilePath = lockFilePath;

    public bool TryAcquire()
    {
        if (_handle is not null)
        {
            return true;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_lockFilePath)!);
            _handle = new FileStream(_lockFilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        catch (IOException)
        {
            // 锁文件已被另一个进程独占（或写不进去）：视为已有实例在运行。
            return false;
        }
    }

    public void Dispose()
    {
        // 关闭句柄即释放 flock。不删除文件本身：空文件没有代价，还能避免“删除/持有”竞态。
        _handle?.Dispose();
        _handle = null;
    }
}
