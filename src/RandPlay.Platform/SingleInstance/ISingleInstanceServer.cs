namespace RandPlay.Platform.SingleInstance;

/// <summary>已有实例侧的 IPC 服务（功能规格 §5.9）。Dispose 时停止监听。</summary>
public interface ISingleInstanceServer : IDisposable
{
    /// <summary>
    /// 收到合法动作时触发。在后台线程上触发，界面侧自行转回界面线程。返回的 Task 在动作被界面线程
    /// 受理（执行完成或已可靠排队执行）后完成；服务器要等它完成才写 ok 应答（FR-9.4 的活性判定：
    /// 界面线程挂死、Task 永不完成时不回应答，转发方按无应答处理）。
    /// </summary>
    event Func<InstanceAction, Task>? ActionReceived;

    /// <summary>开始监听转发连接。</summary>
    void Start();
}
