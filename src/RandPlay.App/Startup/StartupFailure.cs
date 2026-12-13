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
        AppendCrashLog(ResolveCrashLogPath(options), exception);
        NativeMessageBox.TryShowError(AppInfo.ProductName, exception.Message);
    }

    /// <summary>记录失败，并返回要在界面上显示的说明。</summary>
    public static string Describe(CommandLineOptions? options, Exception exception)
    {
        string crashLogPath = ResolveCrashLogPath(options);
        AppendCrashLog(crashLogPath, exception);
        return DescribeBody(crashLogPath, exception);
    }

    /// <summary>
    /// 崩溃日志的位置：数据目录本身解析不了（典型：非法 <c>--data-dir</c> 让
    /// <see cref="AppPathResolver.Resolve"/> 抛）时回退系统临时目录。绝不抛出——
    /// 崩溃钩子 / 报告器自己不能因路径解析再炸一次。
    /// </summary>
    internal static string ResolveCrashLogPath(CommandLineOptions? options)
    {
        try
        {
            return AppPathResolver.Resolve(options).CrashLogPath;
        }
        catch (Exception)
        {
            return Path.Combine(Path.GetTempPath(), "randplay-crash.log");
        }
    }

    /// <summary>追加崩溃日志。写日志失败不再上报——标准错误 / 消息框 / 失败窗口已经拿到异常本身，绝不抛出。</summary>
    internal static void AppendCrashLog(string crashLogPath, Exception exception)
    {
        try
        {
            CrashLog.Append(crashLogPath, exception);
        }
        catch (Exception)
        {
            // 写日志再失败：不再往外抛，否则会把真正要报告的异常吞掉。
        }
    }

    /// <summary>组装要显示的正文（<c>Error.UnexpectedBody</c> 含日志位置；文案表读不出时用英文兜底）。
    /// 未处理异常的统一处理（DI-1）与启动失败窗口共用它。</summary>
    public static string DescribeBody(string crashLogPath, Exception exception)
    {
        try
        {
            string summary = LocalizationService.Instance.Format(LocKeys.ErrorUnexpectedBody, crashLogPath);
            return summary + Environment.NewLine + Environment.NewLine + exception.Message;
        }
        catch (Exception localizationFailure) when (localizationFailure is InvalidOperationException or System.Text.Json.JsonException)
        {
            // 连文案表都加载不了：只能用一句兜底文案把日志位置告诉用户。
            return "An unexpected error occurred. Details were saved to: " + crashLogPath
                + Environment.NewLine + Environment.NewLine + exception.Message;
        }
    }
}
