using RandPlay.App.Localization;
using RandPlay.Core;
using RandPlay.Platform;
using RandPlay.Platform.SingleInstance;

namespace RandPlay.App.Startup;

/// <summary>已有实例在运行时的处理：转发动作后立即退出（功能规格 §5.9）。</summary>
internal static class InstanceHandoff
{
    /// <summary>
    /// 已有实例超时未应答时的提示（<c>Error.InstanceUnresponsive</c>，附录 B）。命令行输出固定为英文
    /// （FR-9.7），不进本地化切换；文本经 <see cref="LocalizationService.EnglishText"/> 取内嵌英文文案表
    /// （附录 B 是唯一来源），不在这里另读一份。
    /// </summary>
    public static string UnresponsiveMessage => LocalizationService.Instance.EnglishText(LocKeys.ErrorInstanceUnresponsive);

    /// <param name="timeout">等待已有实例应答的时长；省略时为 5 秒（FR-9.4）。测试注入更短的值。</param>
    /// <param name="showUnresponsiveDialog">是否弹原生消息框。生产路径默认弹；无界面测试传 <c>false</c>
    /// 关掉模态框——Windows 上它没人关，测试会挂起。</param>
    public static int ForwardToRunningInstance(
        AppPaths paths,
        CommandLineOptions options,
        TimeSpan? timeout = null,
        bool showUnresponsiveDialog = true)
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
        string message = UnresponsiveMessage;
        ConsoleHelper.AttachToParentConsole();
        Console.Error.WriteLine($"randplay: {message}");
        // 桌面环境按键绑定启动的 CLI 没有控制台，stderr 无人可见；原生对话框是 FR-9.4 的
        // “提示”对用户可达的必要手段，两种通道都要给（无界面测试经参数关掉对话框，stderr 始终保留）。
        if (showUnresponsiveDialog)
        {
            NativeMessageBox.TryShowError(AppInfo.ProductName, message);
        }

        return StartupFailure.ExitCode;
    }

}
