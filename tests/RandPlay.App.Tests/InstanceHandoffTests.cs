using RandPlay.App.Startup;
using RandPlay.Core;
using RandPlay.Platform.SingleInstance;
using RandPlay.Tests;
using Xunit;

namespace RandPlay.App.Tests;

/// <summary>
/// “锁被占用 → 转发动作并退出”的决策（功能规格 FR-9.2、FR-9.4）：
/// 已有实例应答时退出码 0，转发的动作按命令行参数选择；不应答时退出码 1（启动失败）。
/// </summary>
public sealed class InstanceHandoffTests
{
    private const string ApplicationName = "randplay-tests";

    [Fact]
    public async Task RunningInstance_OpenRandom_ForwardedExitZeroWithOpenRandom()
    {
        using TestDirectory directory = TestDirectory.Create();
        AppPaths paths = AppPaths.Resolve(ApplicationName, directory.Root, directory.Root);

        using ISingleInstanceLock instanceLock = SingleInstanceFactory.CreateLock(paths);
        Assert.True(instanceLock.TryAcquire());

        using ISingleInstanceServer server = StartServer(paths, out TaskCompletionSource<InstanceAction> received);

        int exitCode = InstanceHandoff.ForwardToRunningInstance(
            paths, CommandLineOptions.Parse(["--open-random"]), TimeSpan.FromSeconds(10));

        Assert.Equal(0, exitCode);
        InstanceAction action = await received.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(InstanceAction.OpenRandom, action);
    }

    [Fact]
    public async Task RunningInstance_NoActionArgument_ForwardsActivate()
    {
        using TestDirectory directory = TestDirectory.Create();
        AppPaths paths = AppPaths.Resolve(ApplicationName, directory.Root, directory.Root);

        using ISingleInstanceLock instanceLock = SingleInstanceFactory.CreateLock(paths);
        Assert.True(instanceLock.TryAcquire());

        using ISingleInstanceServer server = StartServer(paths, out TaskCompletionSource<InstanceAction> received);

        int exitCode = InstanceHandoff.ForwardToRunningInstance(
            paths, CommandLineOptions.Parse([]), TimeSpan.FromSeconds(10));

        Assert.Equal(0, exitCode);
        InstanceAction action = await received.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(InstanceAction.Activate, action);
    }

    [Fact]
    public void NoRespondingInstance_UnresponsiveExitOne()
    {
        using TestDirectory directory = TestDirectory.Create();
        AppPaths paths = AppPaths.Resolve(ApplicationName, directory.Root, directory.Root);

        // 锁被占用但没有 IPC 服务在应答：按 FR-9.4 处理。
        using ISingleInstanceLock instanceLock = SingleInstanceFactory.CreateLock(paths);
        Assert.True(instanceLock.TryAcquire());

        // 无界面测试关掉原生消息框（Windows 上模态框无人关闭会挂起），stderr 输出不受影响。
        int exitCode = InstanceHandoff.ForwardToRunningInstance(
            paths, CommandLineOptions.Parse(["--open-random"]), TimeSpan.FromMilliseconds(600), showUnresponsiveDialog: false);

        Assert.Equal(1, exitCode);
    }

    /// <summary>模拟“已有实例”侧：与给定数据目录绑定的 IPC 服务，收到的动作写进 <paramref name="received"/>。</summary>
    private static ISingleInstanceServer StartServer(
        AppPaths paths, out TaskCompletionSource<InstanceAction> received)
    {
        ISingleInstanceServer server = SingleInstanceFactory.CreateServer(paths);
        TaskCompletionSource<InstanceAction> source = new(TaskCreationOptions.RunContinuationsAsynchronously);
        server.ActionReceived += action =>
        {
            source.TrySetResult(action);
            return Task.CompletedTask;
        };
        received = source;
        server.Start();
        return server;
    }
}
