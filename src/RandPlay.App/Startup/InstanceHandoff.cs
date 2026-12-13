using RandPlay.Core;
using RandPlay.Platform;
using RandPlay.Platform.SingleInstance;

namespace RandPlay.App.Startup;

/// <summary>已有实例在运行时的处理：转发动作后立即退出（功能规格 §5.9）。</summary>
internal static class InstanceHandoff
{
    /// <summary>已有实例超时未应答时的提示。命令行输出固定为英文（FR-9.7），不进文案表。</summary>
    public const string UnresponsiveMessage = "RandPlay is already running but is not responding.";

    /// <param name="timeout">等待已有实例应答的时长；省略时为 5 秒（FR-9.4）。测试注入更短的值。</param>
    public static int ForwardToRunningInstance(AppPaths paths, CommandLineOptions options, TimeSpan? timeout = null)
    {
        // FR-9.3：--open-random 转发“打开随机文件”；没有动作参数时只要求把窗口带到前台。
        InstanceAction action = options.OpenRandom ? InstanceAction.OpenRandom : InstanceAction.Activate;
        ForwardResult result = InstanceForwarder.Forward(
            SingleInstanceFactory.PipeName(paths), action, timeout ?? InstanceForwarder.DefaultTimeout);

        if (result == ForwardResult.Forwarded)
        {
            return 0;
        }

        // FR-9.4：不得启动第二个界面。退出码 1（启动失败，规格 §8.3）。
        ConsoleHelper.AttachToParentConsole();
        Console.Error.WriteLine($"randplay: {UnresponsiveMessage}");
        NativeMessageBox.TryShowError(AppInfo.ProductName, UnresponsiveMessage);
        return StartupFailure.ExitCode;
    }
}
