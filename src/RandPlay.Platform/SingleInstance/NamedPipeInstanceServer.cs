using System.Diagnostics;
using System.IO.Pipes;
using System.Text;

namespace RandPlay.Platform.SingleInstance;

/// <summary>
/// 命名管道 IPC 服务（功能规格 §5.9）：.NET 的命名管道在 Linux 上就是 Unix 域套接字，
/// 因此同一实现覆盖两个平台。每条连接完成一次握手（读一行动作、应答一行 ok），串行处理；
/// 监听器常驻，连接之间用 <c>Disconnect</c> 复位复用，不逐连接重建。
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
        // 常驻监听器：一次创建、跨连接复用（Disconnect 后继续 accept），
        // 不在"连接完成"时释放它——重建窗口里客户端的 connect 会撞上旧监听套接字的收尾。
        NamedPipeServerStream? listener = null;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                if (listener is null)
                {
                    // 监听器创建失败（绑定冲突、权限问题）：短暂等待后重试，不空转。
                    try
                    {
                        listener = new NamedPipeServerStream(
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

                    // AUD-22：Unix 上命名管道就是 /tmp/CoreFxPipe_<name> 套接字文件，
                    // 进程的 umask 可能让它带上 group/other 访问位；监听器一落盘就收紧权限。
                    RestrictSocketPermissions(_pipeName);

                    _currentConnection = listener;
                }

                try
                {
                    await listener.WaitForConnectionAsync(cancellationToken);

                    // 连接建立后才起总超时：空闲等待下一对端不受限制，进行中的握手有硬上限。
                    using var connectionTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    connectionTimeout.CancelAfter(ConnectionTimeout);
                    CancellationToken connectionToken = connectionTimeout.Token;

                    string? line = await ReadProtocolLineAsync(listener, connectionToken);
                    if (InstanceProtocol.TryDecode(line, out InstanceAction action))
                    {
                        HandlerOutcome outcome = await ActionAcceptedAsync(action, connectionToken);
                        if (outcome == HandlerOutcome.Accepted)
                        {
                            // FR-9.4：ok 的含义是"界面侧已受理这个动作"，因此必须等处理器的 Task 完成后才写。
                            // 写完 Flush 即结束本次连接（下面的 Disconnect），不等对端 EOF。
                            await listener.WriteAsync(Encoding.UTF8.GetBytes(InstanceProtocol.Acknowledgement + "\n"), connectionToken);
                            await listener.FlushAsync(connectionToken);
                        }

                        // Cancelled（等待期间进程退出或连接超时）与 NoHandler（无订阅者）都不写应答：
                        // 转发方按无应答处理；进程退出由循环顶部的取消检查结束监听。
                    }

                    // 不合法或超长的消息不应答；转发方按无应答处理。
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    // 连接总超时：按非法/无应答处理，断开该连接继续监听。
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

                // 复位这条连接：断开后同一监听器实例继续 accept。Disconnect 失败（或 Dispose 已释放）
                // 时释放这个监听器，回到循环顶部退避重建；这不是"连接完成"的正常路径。
                bool reusable = true;
                try
                {
                    if (listener.IsConnected)
                    {
                        listener.Disconnect();
                    }
                }
                catch (Exception exception)
                {
                    Trace.TraceError("RandPlay 单实例监听 Disconnect 失败，重建监听器: {0}", exception);
                    reusable = false;
                }

                if (!reusable)
                {
                    listener.Dispose();
                    _currentConnection = null;
                    listener = null;
                }
            }
        }
        finally
        {
            // 退出（外部取消）时才释放监听器。
            _currentConnection = null;
            listener?.Dispose();
        }
    }

    /// <summary>
    /// AUD-22（加固）：Unix 上 .NET 命名管道是 <c>/tmp/CoreFxPipe_&lt;管道名&gt;</c> 的套接字文件，
    /// 进程 umask 可能让它带上 group/other 访问位，本机任意进程都能连上投递动作；监听器一创建就收紧为
    /// 仅属主可读写（0600）。尽力而为：bind→chmod 之间有微小窗口且不值得为此换实现；chmod 失败
    /// （文件被换掉、文件系统不支持权限位）绝不能终止监听，异常一律吞掉。
    /// </summary>
    internal static void RestrictSocketPermissions(string pipeName)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            File.SetUnixFileMode(UnixSocketPath(pipeName), UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or PlatformNotSupportedException
            or NotSupportedException
            or FileNotFoundException)
        {
            // 收紧失败继续监听：加固不允许破坏单实例功能。
        }
    }

    /// <summary>命名管道在 Unix 上的落盘路径（.NET 运行时把命名管道实现为该前缀的 Unix 域套接字）。</summary>
    internal static string UnixSocketPath(string pipeName) => Path.Combine(Path.GetTempPath(), "CoreFxPipe_" + pipeName);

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
