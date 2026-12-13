namespace RandPlay.Platform.SingleInstance;

/// <summary>已有实例侧的 IPC 服务（功能规格 §5.9）。Dispose 时停止监听。</summary>
public interface ISingleInstanceServer : IDisposable
{
    /// <summary>收到合法动作时触发。在后台线程上触发，界面侧自行转回界面线程。</summary>
    event Action<InstanceAction>? ActionReceived;

    /// <summary>开始监听转发连接。</summary>
    void Start();
}
