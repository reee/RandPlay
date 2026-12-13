using System.IO.Pipes;
using System.Text;

namespace RandPlay.Platform.SingleInstance;

/// <summary>
/// 命名管道 IPC 服务（功能规格 §5.9）：.NET 的命名管道在 Linux 上就是 Unix 域套接字，
/// 因此同一实现覆盖两个平台。每条连接完成一次握手（读一行动作、应答一行 ok），串行处理。
/// </summary>
public sealed class NamedPipeInstanceServer : ISingleInstanceServer
{
    private readonly string _pipeName;
    private CancellationTokenSource? _cancellation;
    private NamedPipeServerStream? _currentConnection;

    public NamedPipeInstanceServer(string pipeName) => _pipeName = pipeName;

    public event Func<InstanceAction, Task>? ActionReceived;

    public void Start()
    {
        if (_cancellation is not null)
        {
            return;
        }

        var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        _ = Task.Run(() => ListenAsync(cancellation.Token));
    }

    public void Dispose()
    {
        _cancellation?.Cancel();
        _currentConnection?.Dispose();
    }

    private async Task ListenAsync(CancellationToken cancellationToken)
    {
        DeleteStalePipeFile();

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                using NamedPipeServerStream connection = new(
                    _pipeName,
                    PipeDirection.InOut,
                    maxNumberOfServerInstances: 1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);
                _currentConnection = connection;

                await connection.WaitForConnectionAsync(cancellationToken);

                using var reader = new StreamReader(connection);
                string? line = await reader.ReadLineAsync(cancellationToken);
                if (InstanceProtocol.TryDecode(line, out InstanceAction action))
                {
                    // FR-9.4：ok 的含义是"界面侧已受理这个动作"。事件刚触发就应答会让界面线程
                    // 死锁的实例看起来是活的；必须等处理器的 Task 完成后才写 ok。
                    if (!await ActionAcceptedAsync(action, cancellationToken))
                    {
                        break; // 等待期间进程退出：不应答，转发方按超时判无应答
                    }

                    using var writer = new StreamWriter(connection, new UTF8Encoding(false))
                    {
                        NewLine = "\n",
                        AutoFlush = true,
                    };
                    writer.WriteLine(InstanceProtocol.Acknowledgement);

                    // 等对端断开再关闭连接：确保 ok 一定送达，不会被我们的关闭截断。
                    await reader.ReadLineAsync(cancellationToken);
                }

                // 不合法的消息不应答，直接断开；转发方按无应答处理。
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (IOException)
            {
                // 单条连接异常结束不影响监听。
            }
            catch (ObjectDisposedException)
            {
                // Dispose（退出路径）打断进行中的读写：回到循环顶部复核取消状态。
            }
            finally
            {
                _currentConnection = null;
            }
        }
    }

    /// <summary>
    /// 按订阅顺序调用动作处理器，并等每个返回的 Task 完成（= 界面线程已受理动作，FR-9.4）。
    /// 等待期间进程退出（取消）时返回 <c>false</c>，本次连接不写应答。处理器的 Task 以异常结束
    /// 说明动作已执行但失败——界面线程仍然活着，活性判定按已受理算，异常只观察不外抛；
    /// 处理器同步抛出（如退出竞态下界面线程 Post 失败）同样按已受理算，任何处理器异常都不能终止监听循环。
    /// </summary>
    private async Task<bool> ActionAcceptedAsync(InstanceAction action, CancellationToken cancellationToken)
    {
        Func<InstanceAction, Task>? handlers = ActionReceived;
        if (handlers is null)
        {
            return true; // 没有订阅者：维持"已收到握手"的旧语义
        }

        foreach (Func<InstanceAction, Task> handler in handlers.GetInvocationList().Cast<Func<InstanceAction, Task>>())
        {
            Task accepted;
            try
            {
                accepted = handler(action);
            }
            catch (Exception)
            {
                // 处理器同步抛出（退出竞态下 Dispatcher.UIThread.Post 抛 InvalidOperationException 这类）：
                // 与"Task 以异常结束"同等按已受理计，异常只观察不外抛，继续处理下一个处理器、循环存活。
                continue;
            }

            await Task.WhenAny(accepted, Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken));
            if (!accepted.IsCompleted)
            {
                // 等待期间进程退出：本次连接不应答。处理器稍后若以异常结束也要观察，避免未观察任务异常。
                _ = accepted.ContinueWith(
                    static task => _ = task.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted,
                    TaskScheduler.Default);
                return false;
            }

            _ = accepted.Exception; // 观察异常，避免未观察任务异常
        }

        return true;
    }

    // Linux 上命名管道是一个套接字文件，进程异常退出时它会残留。本进程已持有实例锁，
    // 残留文件不可能有新的监听者，先删掉才能让新的监听绑定同名管道。
    private void DeleteStalePipeFile()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            File.Delete(Path.Combine(Path.GetTempPath(), ".netpipes", _pipeName));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
