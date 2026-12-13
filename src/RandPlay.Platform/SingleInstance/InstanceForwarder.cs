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
        using NamedPipeClientStream pipe = new(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        pipe.Connect((int)Math.Clamp(remaining.TotalMilliseconds, 1, int.MaxValue));

        // 直接往管道写 UTF-8 字节：不用 StreamWriter 包装，避免它在管道已关闭后才随作用域 Dispose 补刷缓冲而抛异常。
        pipe.Write(Encoding.UTF8.GetBytes(InstanceProtocol.Encode(action) + "\n"));

        // leaveOpen：读取器不接管管道，关闭只由上面的 using（客户端流）负责一次。
        using var reader = new StreamReader(pipe, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 1024, leaveOpen: true);

        // 释放管道之前必须先取消挂起的读：Windows 上 NamedPipeClientStream 的同步 Dispose
        // 会等待进行中的异步读——对端不应答时读永不完成，整个 Forward 就挂死在离开作用域处。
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
            // 等待应答期间连接中断（例如对端恰在收尾时断开）：动作已发出、不重试，按无应答处理（FR-9.4），
            // 不让异常逃逸出 Forward 崩溃第二个 CLI 进程。取消并观察读任务后再离开 using（管道）。
            readCancellation.Cancel();
            _ = acknowledgement.ContinueWith(
                task => _ = task.Exception, TaskContinuationOptions.OnlyOnFaulted);
            return ForwardResult.Unresponsive;
        }

        if (!answered)
        {
            // 超时：先取消挂起的读再返回 Unresponsive——不同步等待读完成，
            // 也不让结果已定的读以未观察异常收场（观察掉它）。
            readCancellation.Cancel();
            _ = acknowledgement.ContinueWith(
                task => _ = task.Exception, TaskContinuationOptions.OnlyOnFaulted);
            return ForwardResult.Unresponsive;
        }

        return acknowledgement.Result == InstanceProtocol.Acknowledgement
            ? ForwardResult.Forwarded
            : ForwardResult.Unresponsive;
    }
}
