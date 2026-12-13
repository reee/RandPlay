using System.Diagnostics;
using System.IO.Pipes;
using System.Text;

namespace RandPlay.Platform.SingleInstance;

/// <summary>
/// 把动作转发给已有实例并等它应答（功能规格 FR-9.2）。
/// 连接尚未建立时可以重试（对方可能正在启动）；一旦连上并发出了动作，就不再重试，
/// 避免同一个动作被执行两次——等不到应答即按无应答处理。
/// </summary>
public static class InstanceForwarder
{
    /// <summary>等待已有实例应答的默认时长（功能规格 FR-9.4）。调用方可注入更短的值做测试。</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(150);

    public static ForwardResult Forward(string pipeName, InstanceAction action, TimeSpan timeout)
    {
        var stopwatch = Stopwatch.StartNew();

        while (true)
        {
            TimeSpan remaining = timeout - stopwatch.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                return ForwardResult.Unresponsive;
            }

            try
            {
                return Handshake(pipeName, action, remaining);
            }
            catch (Exception exception) when (exception is IOException or TimeoutException or UnauthorizedAccessException)
            {
                // 已有实例可能还没开始监听：稍后重试，直到超时。
                Thread.Sleep(RetryDelay);
            }
        }
    }

    private static ForwardResult Handshake(string pipeName, InstanceAction action, TimeSpan remaining)
    {
        // 显式所有权管理，不用 using：Windows 上 PipeStream 的同步 Dispose 会等待进行中的异步读——
        // 对端不应答时"取消读令牌"不足以让读完成，超时路径若在本线程 Dispose 管道仍会挂死。
        // 因此只有"读已完成/已失败"的路径正常释放；超时路径把管道移交后台释放后立即返回。
        NamedPipeClientStream? pipe = null;
        StreamReader? reader = null;
        try
        {
            pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            pipe.Connect((int)Math.Clamp(remaining.TotalMilliseconds, 1, int.MaxValue));

            // 直接往管道写 UTF-8 字节：不用 StreamWriter 包装，避免它在管道已关闭后才随作用域 Dispose 补刷缓冲而抛异常。
            pipe.Write(Encoding.UTF8.GetBytes(InstanceProtocol.Encode(action) + "\n"));

            // leaveOpen：读取器不接管管道，关闭只由本方法对 pipe 负责一次。
            reader = new StreamReader(pipe, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 1024, leaveOpen: true);

            using var readCancellation = new CancellationTokenSource();
            Task<string?> acknowledgement = reader.ReadLineAsync(readCancellation.Token).AsTask();
            bool answered;
            try
            {
                answered = acknowledgement.Wait(remaining);
            }
            catch (AggregateException aggregate)
                when (aggregate.Flatten().InnerExceptions.All(e => e is IOException or TimeoutException or UnauthorizedAccessException or ObjectDisposedException or OperationCanceledException))
            {
                // 等待应答期间连接中断（例如对端恰在收尾时断开）：读已失败，动作已发出、不重试，按无应答处理（FR-9.4），
                // 不让异常逃逸出 Forward 崩溃第二个 CLI 进程。管道随 finally 正常释放。
                return ForwardResult.Unresponsive;
            }

            if (!answered)
            {
                // 超时：先取消挂起的读并观察其异常，再把读取器与管道的所有权移交给后台释放任务，
                // 本线程立即返回 Unresponsive——在 Windows 上同步 Dispose 带未完成读的管道会永久等待。
                readCancellation.Cancel();
                _ = acknowledgement.ContinueWith(
                    task => _ = task.Exception, TaskContinuationOptions.OnlyOnFaulted);

                NamedPipeClientStream handoffPipe = pipe;
                StreamReader handoffReader = reader;
                pipe = null;
                reader = null;
                _ = Task.Run(() =>
                {
                    try { handoffReader.Dispose(); } catch { /* 结果已定为无应答：释放错误与挂起都随它去 */ }
                    try { handoffPipe.Dispose(); } catch { }
                });
                return ForwardResult.Unresponsive;
            }

            return acknowledgement.Result == InstanceProtocol.Acknowledgement
                ? ForwardResult.Forwarded
                : ForwardResult.Unresponsive;
        }
        finally
        {
            reader?.Dispose();
            pipe?.Dispose();
        }
    }
}
