using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using RandPlay.Core;
using RandPlay.Platform.SingleInstance;
using RandPlay.Tests;
using Xunit;

namespace RandPlay.App.Tests;

/// <summary>握手协议的编解码（功能规格 FR-9.3）。</summary>
public sealed class InstanceProtocolTests
{
    [Theory]
    [InlineData(InstanceAction.Activate, InstanceProtocol.ActivateCommand)]
    [InlineData(InstanceAction.OpenRandom, InstanceProtocol.OpenRandomCommand)]
    public void Encode_UsesActionNamesFromTheSpec(InstanceAction action, string command)
        => Assert.Equal(command, InstanceProtocol.Encode(action));

    [Theory]
    [InlineData(InstanceProtocol.ActivateCommand, InstanceAction.Activate)]
    [InlineData(InstanceProtocol.OpenRandomCommand, InstanceAction.OpenRandom)]
    public void TryDecode_KnownActions(string line, InstanceAction expected)
    {
        Assert.True(InstanceProtocol.TryDecode(line, out InstanceAction actual));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ACTIVATE")]
    [InlineData("open-random extra")]
    [InlineData("shutdown")]
    public void TryDecode_UnknownLines(string? line)
        => Assert.False(InstanceProtocol.TryDecode(line, out _));
}

/// <summary>命名管道 IPC：转发成功、无监听超时、连接但不应答超时（FR-9.2、FR-9.4）。</summary>
public sealed class SingleInstanceIpcTests
{
    private static string UniquePipeName() => "RandPlayTest." + Guid.NewGuid().ToString("N");

    [Fact(Timeout = 30_000)]
    public async Task Forward_LiveServer_ReceivesActionAndAcks()
    {
        string pipeName = UniquePipeName();
        using NamedPipeInstanceServer server = new(pipeName);
        var received = new TaskCompletionSource<InstanceAction>(TaskCreationOptions.RunContinuationsAsynchronously);
        server.ActionReceived += action =>
        {
            received.TrySetResult(action);
            return Task.CompletedTask;
        };
        server.Start();

        ForwardResult result = InstanceForwarder.Forward(pipeName, InstanceAction.OpenRandom, TimeSpan.FromSeconds(10));

        Assert.Equal(ForwardResult.Forwarded, result);
        InstanceAction action = await received.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(InstanceAction.OpenRandom, action);
    }

    [Fact(Timeout = 30_000)]
    public void Forward_NoListener_UnresponsiveOnlyAfterTimeout()
    {
        var timeout = TimeSpan.FromMilliseconds(600);
        var stopwatch = Stopwatch.StartNew();

        ForwardResult result = InstanceForwarder.Forward(UniquePipeName(), InstanceAction.Activate, timeout);

        Assert.Equal(ForwardResult.Unresponsive, result);
        // 注入的超时是硬上限的语义来源：没到超时不提前判无应答（FR-9.4）。
        Assert.True(stopwatch.Elapsed >= timeout, $"returned after {stopwatch.Elapsed}");
    }

    [Fact(Timeout = 30_000)]
    public void Forward_ServerAcceptsButNeverAcks_Unresponsive()
    {
        string pipeName = UniquePipeName();
        using var silentServer = new NamedPipeServerStream(
            pipeName, PipeDirection.InOut, maxNumberOfServerInstances: 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        _ = Task.Run(async () =>
        {
            try
            {
                await silentServer.WaitForConnectionAsync(TestContext.Current.CancellationToken);
                // 接受连接但始终不应答。
                await Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            }
            catch (Exception exception) when (exception is IOException or ObjectDisposedException or OperationCanceledException)
            {
            }
        }, TestContext.Current.CancellationToken);

        ForwardResult result = InstanceForwarder.Forward(pipeName, InstanceAction.Activate, TimeSpan.FromMilliseconds(600));

        Assert.Equal(ForwardResult.Unresponsive, result);
    }

    // FR-9.4 活性判定的实质：ok 必须等动作被界面侧受理（处理器 Task 完成）后才写。
    // 处理器永不完成（模拟界面线程挂死）时，即使管道与握手都在，也按无应答处理。
    [Fact(Timeout = 30_000)]
    public void Forward_HandlerTaskNeverCompletes_Unresponsive()
    {
        string pipeName = UniquePipeName();
        using NamedPipeInstanceServer server = new(pipeName);
        var neverAccepted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        server.ActionReceived += _ => neverAccepted.Task;
        server.Start();

        ForwardResult result = InstanceForwarder.Forward(pipeName, InstanceAction.Activate, TimeSpan.FromMilliseconds(600));

        Assert.Equal(ForwardResult.Unresponsive, result);
    }

    // 监听循环健壮性：处理器同步抛出（退出竞态下界面线程 Post 失败这类 InvalidOperationException）
    // 按"已受理"计——仍然应答 ok，且监听循环存活，能继续处理下一次转发（FR-9.4）。
    [Fact(Timeout = 30_000)]
    public void Forward_HandlerThrowsSynchronously_AcksOkAndLoopSurvives()
    {
        string pipeName = UniquePipeName();
        using NamedPipeInstanceServer server = new(pipeName);
        int calls = 0;
        server.ActionReceived += _ =>
        {
            calls++;
            if (calls == 1)
            {
                throw new InvalidOperationException("Dispatcher is shutting down.");
            }

            return Task.CompletedTask;
        };
        server.Start();

        ForwardResult first = InstanceForwarder.Forward(pipeName, InstanceAction.Activate, TimeSpan.FromSeconds(10));
        Assert.Equal(ForwardResult.Forwarded, first);

        ForwardResult second = InstanceForwarder.Forward(pipeName, InstanceAction.OpenRandom, TimeSpan.FromSeconds(10));
        Assert.Equal(ForwardResult.Forwarded, second);
        Assert.Equal(2, calls);
    }

    // 服务器写完 ok 后立即关闭连接（不等对端 EOF），旧监听套接字不再留下收尾窗口：
    // 连续转发应稳定成功，无需任何等待。
    [Fact(Timeout = 30_000)]
    public void Forward_RepeatedHandshakes_AllForwarded()
    {
        string pipeName = UniquePipeName();
        using NamedPipeInstanceServer server = new(pipeName);
        int handled = 0;
        server.ActionReceived += _ =>
        {
            handled++;
            return Task.CompletedTask;
        };
        server.Start();

        for (int i = 0; i < 20; i++)
        {
            ForwardResult result = InstanceForwarder.Forward(pipeName, InstanceAction.Activate, TimeSpan.FromSeconds(10));
            Assert.Equal(ForwardResult.Forwarded, result);
        }

        // ok 在处理器受理之后才写：每条 Forwarded 都意味着对应处理器已经跑过。
        Assert.Equal(20, handled);
    }

    // 没有订阅者时服务器不得替界面线程假应答 ok（FR-9.4 的活性判定要求 ok 只代表界面侧受理）：
    // 连接被直接关闭，转发方读到 EOF，按无应答处理。
    [Fact(Timeout = 30_000)]
    public void Forward_NoSubscriber_NoAckUnresponsive()
    {
        string pipeName = UniquePipeName();
        using NamedPipeInstanceServer server = new(pipeName);
        // 故意不订阅 ActionReceived。
        server.Start();

        ForwardResult result = InstanceForwarder.Forward(pipeName, InstanceAction.Activate, TimeSpan.FromMilliseconds(600));

        Assert.Equal(ForwardResult.Unresponsive, result);
    }

    // 协议命令都是短行：绕过协议直连管道灌超长行，服务器按非法处理（不应答、关闭连接），
    // 且监听继续，能处理之后的正常转发。
    [Fact(Timeout = 30_000)]
    public async Task OverlongLine_NoAckAndListeningContinues()
    {
        string pipeName = UniquePipeName();
        using NamedPipeInstanceServer server = new(pipeName);
        server.ActionReceived += _ => Task.CompletedTask;
        server.Start();

        using (NamedPipeClientStream probe = new(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous))
        {
            await probe.ConnectAsync(5000, TestContext.Current.CancellationToken);
            await probe.WriteAsync(Encoding.UTF8.GetBytes(new string('x', 200) + "\n"), TestContext.Current.CancellationToken);

            // leaveOpen：读取器不接管管道，关闭只由 probe 负责。
            using var reader = new StreamReader(probe, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 1024, leaveOpen: true);
            using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            readTimeout.CancelAfter(TimeSpan.FromSeconds(5)); // 服务器应关闭连接让读取收到 EOF；超时即失败
            string? response;
            try
            {
                response = await reader.ReadLineAsync(readTimeout.Token);
            }
            catch (IOException)
            {
                // 服务器带着未读完的超长行直接关闭连接（ECONNRESET）：同样是"不应答"，只是断开方式不同。
                response = null;
            }

            Assert.Null(response); // 不应答，直接断开
        }

        ForwardResult result = InstanceForwarder.Forward(pipeName, InstanceAction.Activate, TimeSpan.FromSeconds(10));
        Assert.Equal(ForwardResult.Forwarded, result);
    }

    [Fact(Timeout = 30_000)]
    public void Lock_SecondAcquireFailsWhileHeld()
    {
        using TestDirectory directory = TestDirectory.Create();
        AppPaths paths = AppPaths.Resolve("randplay-tests", directory.Root, directory.Root);

        using ISingleInstanceLock first = SingleInstanceFactory.CreateLock(paths);
        Assert.True(first.TryAcquire());

        using ISingleInstanceLock second = SingleInstanceFactory.CreateLock(paths);
        Assert.False(second.TryAcquire());

        // 同一实例重复申请仍然成功。
        Assert.True(first.TryAcquire());
    }

    [Fact(Timeout = 30_000)]
    public void Lock_AfterReleaseAcquireSucceeds()
    {
        using TestDirectory directory = TestDirectory.Create();
        AppPaths paths = AppPaths.Resolve("randplay-tests", directory.Root, directory.Root);

        ISingleInstanceLock first = SingleInstanceFactory.CreateLock(paths);
        Assert.True(first.TryAcquire());
        first.Dispose();

        using ISingleInstanceLock second = SingleInstanceFactory.CreateLock(paths);
        Assert.True(second.TryAcquire());
    }
}
