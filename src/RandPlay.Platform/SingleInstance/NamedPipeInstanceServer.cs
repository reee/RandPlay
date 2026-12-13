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

    public event Action<InstanceAction>? ActionReceived;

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
                    ActionReceived?.Invoke(action);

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
