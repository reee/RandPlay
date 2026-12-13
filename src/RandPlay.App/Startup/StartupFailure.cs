using RandPlay.App.Localization;
using RandPlay.Core;
using RandPlay.Core.Diagnostics;
using RandPlay.Platform;

namespace RandPlay.App.Startup;

/// <summary>启动失败的记录与报告（功能规格 OP-1：不得静默退出）。</summary>
internal static class StartupFailure
{
    public const int ExitCode = 1;

    /// <summary>失败窗口的标题。文案表自身加载不了时退回产品名。</summary>
    public static string Title
    {
        get
        {
            try
            {
                return LocalizationService.Instance[LocKeys.ErrorUnexpectedTitle];
            }
            catch (Exception exception) when (exception is InvalidOperationException or System.Text.Json.JsonException)
            {
                return AppInfo.ProductName;
            }
        }
    }

    /// <summary>
    /// 界面框架尚未初始化时的报告：尽量接上父进程的控制台、写崩溃日志，
    /// 并在 Windows 上弹系统消息框（图形界面的进程没有控制台可写）。
    /// </summary>
    public static void ReportWithoutUserInterface(CommandLineOptions? options, Exception exception)
    {
        ConsoleHelper.AttachToParentConsole();
        Console.Error.WriteLine(exception);
        CrashLog.Append(AppPathResolver.Resolve(options).CrashLogPath, exception);
        NativeMessageBox.TryShowError(AppInfo.ProductName, exception.Message);
    }

    /// <summary>记录失败，并返回要在界面上显示的说明。</summary>
    public static string Describe(CommandLineOptions? options, Exception exception)
    {
        AppPaths paths = AppPathResolver.Resolve(options);
        CrashLog.Append(paths.CrashLogPath, exception);
        return DescribeBody(paths, exception);
    }

    /// <summary>组装要显示的正文（<c>Error.UnexpectedBody</c> 含日志位置；文案表读不出时用英文兜底）。
    /// 未处理异常的统一处理（DI-1）与启动失败窗口共用它。</summary>
    public static string DescribeBody(AppPaths paths, Exception exception)
    {
        try
        {
            string summary = LocalizationService.Instance.Format(LocKeys.ErrorUnexpectedBody, paths.CrashLogPath);
            return summary + Environment.NewLine + Environment.NewLine + exception.Message;
        }
        catch (Exception localizationFailure) when (localizationFailure is InvalidOperationException or System.Text.Json.JsonException)
        {
            // 连文案表都加载不了：只能用一句兜底文案把日志位置告诉用户。
            return "An unexpected error occurred. Details were saved to: " + paths.CrashLogPath
                + Environment.NewLine + Environment.NewLine + exception.Message;
        }
    }
}
