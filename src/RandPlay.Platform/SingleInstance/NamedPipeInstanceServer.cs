using System.Diagnostics;
using System.IO.Pipes;
using System.Text;

namespace RandPlay.Platform.SingleInstance;

/// <summary>
/// 命名管道 IPC 服务（功能规格 §5.9）：.NET 的命名管道在 Linux 上就是 Unix 域套接字，
/// 因此同一实现覆盖两个平台。每条连接完成一次握手（读一行动作、应答一行 ok），串行处理。
/// </summary>
public sealed class NamedPipeInstanceServer : ISingleInstanceServer
{
    // 协议动作只有 InstanceProtocol 的两个短命令。超过这个长度的一律按非法处理：
    // 异常对端不能用超长行占住串行的监听，也不缓存超长内容。
    private const int MaxProtocolLineLength = 64;

    // 单条连接的总超时（读一行 + 等处理器受理 + 写应答）：超时按无应答处理，
    // 关闭该连接继续监听，不让对端无限期占住串行的监听。
    private static readonly TimeSpan ConnectionTimeout = TimeSpan.FromSeconds(10);

    // 监听器创建失败（绑定冲突、权限问题）后的重试间隔：短暂等待而不是全速空转。
    private static readonly TimeSpan BindRetryDelay = TimeSpan.FromMilliseconds(250);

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
        while (!cancellationToken.IsCancellationRequested)
        {
            NamedPipeServerStream? connection = null;
            try
            {
                // 监听器创建单独兜底：失败时短暂等待后重建，不在连接处理里全速空转。
                try
                {
                    connection = new NamedPipeServerStream(
                        _pipeName,
                        PipeDirection.InOut,
                        maxNumberOfServerInstances: 1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    await Task.Delay(BindRetryDelay, cancellationToken);
                    continue;
                }

                _currentConnection = connection;
                await connection.WaitForConnectionAsync(cancellationToken);

                // 连接建立后才起总超时：空闲等待下一对端不受限制，进行中的握手有硬上限。
                using var connectionTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                connectionTimeout.CancelAfter(ConnectionTimeout);
                CancellationToken connectionToken = connectionTimeout.Token;

                string? line = await ReadProtocolLineAsync(connection, connectionToken);
                if (InstanceProtocol.TryDecode(line, out InstanceAction action))
                {
                    HandlerOutcome outcome = await ActionAcceptedAsync(action, connectionToken);
                    if (outcome == HandlerOutcome.Accepted)
                    {
                        // FR-9.4：ok 的含义是"界面侧已受理这个动作"，因此必须等处理器的 Task 完成后才写。
                        // 写完并 Flush 后立即结束连接（随作用域关闭）：Unix 流套接字的 close 会送达已写数据，
                        // 不再等对端 EOF——那会在旧监听套接字上留下收尾窗口，让紧随其后的 connect 撞上它。
                        await connection.WriteAsync(Encoding.UTF8.GetBytes(InstanceProtocol.Acknowledgement + "\n"), connectionToken);
                        await connection.FlushAsync(connectionToken);
                    }

                    // Cancelled（等待期间进程退出或连接超时）与 NoHandler（无订阅者）都不写应答：
                    // 转发方按无应答处理；进程退出由循环顶部的取消检查结束监听。
                }

                // 不合法或超长的消息不应答，直接断开；转发方按无应答处理。
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // 连接总超时：按非法/无应答处理，关闭该连接继续监听。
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
            catch (Exception exception)
            {
                // 兜底：白名单之外的意外异常不能静默杀死监听 Task，记录后继续监听。
                Trace.TraceError("RandPlay 单实例监听循环捕获到意外异常: {0}", exception);
            }
            finally
            {
                _currentConnection = null;
                connection?.Dispose();
            }
        }
    }

    /// <summary>
    /// 按协议读一行：逐字节读到换行符，累计超过 <see cref="MaxProtocolLineLength"/> 仍未见换行
    /// 即按非法返回 <c>null</c>，不继续读取也不缓存超长内容。
    /// </summary>
    private static async Task<string?> ReadProtocolLineAsync(NamedPipeServerStream connection, CancellationToken cancellationToken)
    {
        var line = new byte[MaxProtocolLineLength];
        int count = 0;
        while (true)
        {
            int read = await connection.ReadAsync(line.AsMemory(count, 1), cancellationToken);
            if (read == 0)
            {
                return null; // 对端提前断开
            }

            if (line[count] == (byte)'\n')
            {
                int end = count;
                if (end > 0 && line[end - 1] == (byte)'\r')
                {
                    end--;
                }

                return Encoding.UTF8.GetString(line, 0, end);
            }

            count++;
            if (count == line.Length)
            {
                return null; // 超过协议行长上限：按非法处理
            }
        }
    }

    /// <summary>动作在处理器一侧的受理结果。</summary>
    private enum HandlerOutcome
    {
        /// <summary>没有订阅者：不假应答（App 把 Start() 移到订阅之后，此分支只是防御）。</summary>
        NoHandler,

        /// <summary>处理器均已受理：写 ok。</summary>
        Accepted,

        /// <summary>等待期间取消（进程退出或连接超时）：不应答。</summary>
        Cancelled,
    }

    /// <summary>
    /// 按订阅顺序调用动作处理器，并等每个返回的 Task 完成（= 界面线程已受理动作，FR-9.4）。
    /// 等待期间取消（进程退出或连接超时）时返回 <see cref="HandlerOutcome.Cancelled"/>，本次连接不写应答；
    /// 是否结束监听由调用方按取消来源区分。处理器的 Task 以异常结束
    /// 说明动作已执行但失败——界面线程仍然活着，活性判定按已受理算，异常只观察不外抛；
    /// 处理器同步抛出（如退出竞态下界面线程 Post 失败）同样按已受理算，任何处理器异常都不能终止监听循环。
    /// </summary>
    private async Task<HandlerOutcome> ActionAcceptedAsync(InstanceAction action, CancellationToken connectionToken)
    {
        Func<InstanceAction, Task>? handlers = ActionReceived;
        if (handlers is null)
        {
            return HandlerOutcome.NoHandler;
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

            await Task.WhenAny(accepted, Task.Delay(Timeout.InfiniteTimeSpan, connectionToken));
            if (!accepted.IsCompleted)
            {
                // 等待期间取消：本次连接不应答。处理器稍后若以异常结束也要观察，避免未观察任务异常。
                _ = accepted.ContinueWith(
                    static task => _ = task.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted,
                    TaskScheduler.Default);
                return HandlerOutcome.Cancelled;
            }

            _ = accepted.Exception; // 观察异常，避免未观察任务异常
        }

        return HandlerOutcome.Accepted;
    }
}
