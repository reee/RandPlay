using RandPlay.App.Localization;
using RandPlay.Core;
using RandPlay.Core.Settings;
using RandPlay.Platform;
using RandPlay.Platform.SingleInstance;

namespace RandPlay.App.Startup;

/// <summary>已有实例在运行时的处理：转发动作后立即退出（功能规格 §5.9）。</summary>
internal static class InstanceHandoff
{
    /// <summary>
    /// 已有实例超时未应答时的提示（<c>Error.InstanceUnresponsive</c>，附录 B）。命令行输出固定为英文
    /// （FR-9.7），不进本地化切换；文本直接读内嵌的英文文案表（附录 B 是唯一来源），不在这里复制一份。
    /// </summary>
    public static string UnresponsiveMessage => EnglishText(LocKeys.ErrorInstanceUnresponsive);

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
        string message = UnresponsiveMessage;
        ConsoleHelper.AttachToParentConsole();
        Console.Error.WriteLine($"randplay: {message}");
        // 键盘绑定经 niri spawn 启动的 CLI 没有控制台，stderr 无人可见；原生对话框是 FR-9.4 的
        // “提示”对用户可达的必要手段，两种通道都要给。
        NativeMessageBox.TryShowError(AppInfo.ProductName, message);
        return StartupFailure.ExitCode;
    }

    /// <summary>取英文文案表里指定键的文本（FR-9.7：命令行输出不跟随界面语言）。</summary>
    private static string EnglishText(string key)
        => LocalizationService.TryLoadCatalog(LanguageIds.DefaultCode)?[key]
            ?? throw new InvalidOperationException(
                $"The locale resource '{LocalizationService.ResourcePrefix}{LanguageIds.DefaultCode}{LocalizationService.ResourceSuffix}' is missing.");
}
