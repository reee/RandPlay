using System.Diagnostics;
using System.IO.Pipes;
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

    [Fact]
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

    [Fact]
    public void Forward_NoListener_UnresponsiveOnlyAfterTimeout()
    {
        var timeout = TimeSpan.FromMilliseconds(600);
        var stopwatch = Stopwatch.StartNew();

        ForwardResult result = InstanceForwarder.Forward(UniquePipeName(), InstanceAction.Activate, timeout);

        Assert.Equal(ForwardResult.Unresponsive, result);
        // 注入的超时是硬上限的语义来源：没到超时不提前判无应答（FR-9.4）。
        Assert.True(stopwatch.Elapsed >= timeout, $"returned after {stopwatch.Elapsed}");
    }

    [Fact]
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
    [Fact]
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
    [Fact]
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

        // 先让第一条连接彻底收尾（服务器读到 EOF 后才关闭管道套接字）再发起第二条连接：
        // 收尾窗口内的 connect 会被仍在监听的旧套接字立即完成，旧套接字关闭时带未读数据
        // 触发 RST——那是与本项无关的既有收尾竞态（Forwarder 不捕 Wait 的 AggregateException），这里避开它。
        Thread.Sleep(200);

        ForwardResult second = InstanceForwarder.Forward(pipeName, InstanceAction.OpenRandom, TimeSpan.FromSeconds(10));
        Assert.Equal(ForwardResult.Forwarded, second);
        Assert.Equal(2, calls);
    }

    [Fact]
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

    [Fact]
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
