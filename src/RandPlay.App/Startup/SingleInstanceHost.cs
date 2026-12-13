using RandPlay.Platform.SingleInstance;

namespace RandPlay.App.Startup;

/// <summary>
/// 持有本进程的实例锁与 IPC 服务：Main 取得锁后挂到这里，界面退出时一并关闭。
/// 设计器与无界面测试不经过 Main，因此这里没有服务。
/// </summary>
internal static class SingleInstanceHost
{
    private static ISingleInstanceLock? _lock;
    private static ISingleInstanceServer? _server;

    public static ISingleInstanceServer? Server => _server;

    public static void Attach(ISingleInstanceLock instanceLock, ISingleInstanceServer instanceServer)
    {
        _lock = instanceLock;
        _server = instanceServer;
    }

    /// <summary>退出时关闭单实例通道、释放实例锁（功能规格 §8.3）。</summary>
    public static void Shutdown()
    {
        _server?.Dispose();
        _server = null;
        _lock?.Dispose();
        _lock = null;
    }
}
