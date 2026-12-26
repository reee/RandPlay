using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Threading;
using RandPlay.App.Views;
using RandPlay.Core.Diagnostics;
using RandPlay.Platform;

namespace RandPlay.App.Startup;

/// <summary>
/// 运行时未处理异常的全局处理（功能规格 DI-1）：把时间/版本/平台/堆栈追加写入 crash.log，
/// 再显示 <c>Error.UnexpectedTitle</c> / <c>Error.UnexpectedBody</c> 的文案，并以退出码 1 退出。
/// 两个钩子入口（Avalonia 界面线程与 AppDomain 兜底）共用防重复上报标志，
/// 一次崩溃只上报一次。
/// </summary>
internal static class UnhandledCrashHandler
{
    /// <summary>防重入标志：0 尚未上报，1 已上报。单元测试（InternalsVisibleTo）在用例前后复位。</summary>
    internal static int FirstReport;

    /// <summary>未处理异常的退出码，与启动失败的约定一致（<see cref="StartupFailure.ExitCode"/>）。</summary>
    public const int ExitCode = StartupFailure.ExitCode;

    /// <summary>决策结果：本次是否要动作；要的话，报告到哪里。报告路径（界面窗口或同步报告）
    /// 由进入的钩子决定，退出码统一为 <see cref="ExitCode"/>。</summary>
    internal readonly record struct Decision(
        bool Report,
        string CrashLogPath,
        string Title,
        string Body);

    /// <summary>
    /// 决策（可单测）：给定异常与状态，决定是否写日志并组装报告文案。
    /// 只有首次进入写 crash.log 并返回可执行的决策；后续进入返回不动作的决策。
    /// </summary>
    internal static Decision Decide(Exception? exception, CommandLineOptions? options)
    {
        // 路径解析走 StartupFailure 的回退逻辑（解析不了退临时目录），钩子自身绝不因解析抛出。
        string crashLogPath = StartupFailure.ResolveCrashLogPath(options);
        if (Interlocked.Exchange(ref FirstReport, 1) == 1)
        {
            return new Decision(false, crashLogPath, string.Empty, string.Empty);
        }

        Exception failure = exception ?? new InvalidOperationException("未处理异常：运行时未提供异常对象。");
        CrashLog.Append(crashLogPath, failure);
        return new Decision(true, crashLogPath, StartupFailure.Title, StartupFailure.DescribeBody(crashLogPath, failure));
    }

    /// <summary>注册 AppDomain 兜底钩子：启动早期（Program.Main）、Avalonia 初始化之前调用。</summary>
    public static void RegisterAppDomainHook()
        => AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

    /// <summary>
    /// 注册界面线程钩子：Avalonia 12 的 <c>Dispatcher.UnhandledException</c> 事件
    /// （Avalonia.Base 12.2.1 中的 <c>Avalonia.Threading.Dispatcher.UnhandledException</c>）。
    /// Dispatcher.UIThread 在 Avalonia 初始化之后才存在，须在 App 框架初始化完成后调用。
    /// </summary>
    public static void RegisterUiThreadHook()
        => Dispatcher.UIThread.UnhandledException += OnUiThreadUnhandledException;

    private static void OnUiThreadUnhandledException(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Decision decision = Decide(e.Exception, StartupOptions.Parsed);
        if (!decision.Report)
        {
            // 重入：本次崩溃已由另一钩子入口上报过。受理异常，阻止它逸出到 Program.Main 的 catch
            // 触发第二次 crash.log/弹窗（DI-1"不得重复上报"），再按退出码 1 静默退出。
            e.Handled = true;
            Environment.Exit(ExitCode);
            return;
        }

        // 受理异常，阻止分发器拆除、界面保持存活；用户关掉崩溃窗口后按退出码 1 退出。
        e.Handled = TryShowCrashWindow(decision);
        if (!e.Handled)
        {
            Environment.Exit(ExitCode);
        }
    }

    private static void OnDomainUnhandledException(object? sender, UnhandledExceptionEventArgs e)
    {
        Decision decision = Decide(e.ExceptionObject as Exception, StartupOptions.Parsed);
        if (!decision.Report)
        {
            return;
        }

        // 兜底钩子：处理器返回后运行时必然结束进程，保不住界面窗口，只能同步报告：
        // 标准错误输出（DI-2）加 Windows 原生消息框（Linux 无对应原语，按 DI-2 只写标准错误），
        // 两处用同一份报告字符串。
        ConsoleHelper.AttachToParentConsole();
        Console.Error.WriteLine(decision.Body);
        NativeMessageBox.TryShowError(decision.Title, decision.Body);
        Environment.Exit(ExitCode);
    }

    /// <summary>DI-1 的界面显示：仿 OP-1 启动失败窗口（App.ShowStartupFailure），换掉主窗口，关掉后按退出码 1 退出。</summary>
    private static bool TryShowCrashWindow(Decision decision)
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return false;
        }

        Window? previous = desktop.MainWindow;
        Window crashWindow = DialogWindow.Create(
            owner: null,
            decision.Title,
            560,
            new SelectableTextBlock
            {
                Text = decision.Body,
                TextWrapping = TextWrapping.Wrap,
            });

        // 先换掉主窗口、定好退出模式，再关旧窗口：顺序反了的话，在 OnLastWindowClose 口径下
        // 关闭旧主窗口会当场触发退出，崩溃窗口还没亮相进程就结束了。
        desktop.MainWindow = crashWindow;
        desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
        desktop.Exit += (_, args) => args.ApplicationExitCode = ExitCode;
        CloseReplacedWindow(previous, crashWindow);
        return true;
    }

    /// <summary>
    /// 关闭被失败 / 崩溃窗口顶掉旧主窗口（<c>desktop.MainWindow</c>）。为空或与替换后的同一个窗口时
    /// 什么都不做；旧窗口已关闭或正在关闭时的异常就地吞掉——不能让收尾动作反过来妨碍报告窗口的显示。
    /// </summary>
    internal static void CloseReplacedWindow(Window? previous, Window replacement)
    {
        if (previous is null || ReferenceEquals(previous, replacement))
        {
            return;
        }

        try
        {
            previous.Close();
        }
        catch (Exception)
        {
            // 旧窗口可能已经关闭或在退出竞态中；无论哪种都不影响新窗口接管主窗口。
        }
    }
}
