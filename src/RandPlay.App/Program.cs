using Avalonia;
using RandPlay.App.Startup;
using RandPlay.Core;
using RandPlay.Platform;
using RandPlay.Platform.SingleInstance;

namespace RandPlay.App;

internal static class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static int Main(string[] args)
    {
        CommandLineOptions options = CommandLineOptions.Parse(args);

        // 这几种结果不需要界面。图形界面的进程默认没有控制台，先接上父进程的。
        if (options.Error is not null)
        {
            ConsoleHelper.AttachToParentConsole();
            Console.Error.WriteLine($"randplay: {options.Error}");
            Console.Error.WriteLine(CommandLineOptions.Usage);
            return 2;
        }

        if (options.ShowHelp)
        {
            ConsoleHelper.AttachToParentConsole();
            Console.Out.WriteLine(CommandLineOptions.Usage);
            return 0;
        }

        if (options.ShowVersion)
        {
            ConsoleHelper.AttachToParentConsole();
            Console.Out.WriteLine($"{AppInfo.ProductName} {AppInfo.Version}");
            return 0;
        }

        // 启动序列第 2–3 步：确定数据目录，再做单实例检查（§8.2、§5.9）。
        AppPaths paths = AppPathResolver.Resolve(options);
        ISingleInstanceLock instanceLock = SingleInstanceFactory.CreateLock(paths);
        if (!instanceLock.TryAcquire())
        {
            // FR-9.2：已有实例在运行——把本次的动作转发给它，立即退出，不启动界面。
            return InstanceHandoff.ForwardToRunningInstance(paths, options);
        }

        // 本进程是运行中的实例：启动 IPC 服务接收后续进程转来的动作，退出时一并关闭（§8.3）。
        ISingleInstanceServer instanceServer = SingleInstanceFactory.CreateServer(paths);
        instanceServer.Start();
        SingleInstanceHost.Attach(instanceLock, instanceServer);

        StartupOptions.Parsed = options;

        // DI-1：尽早注册 AppDomain 兜底钩子；界面线程钩子（Avalonia 的 Dispatcher.UnhandledException）
        // 要等分发器就绪，在 App.OnFrameworkInitializationCompleted 里注册。
        UnhandledCrashHandler.RegisterAppDomainHook();

        try
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception exception)
        {
            SingleInstanceHost.Shutdown();
            StartupFailure.ReportWithoutUserInterface(options, exception);
            return StartupFailure.ExitCode;
        }
    }

    // Avalonia configuration, don't remove. The parameterless overload is what the visual
    // designer and the headless test host look for by convention.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // ADR-0008：Linux 优先原生 Wayland 后端，初始化失败自动回退 X11；非 Linux 平台原样返回，Windows 行为不变。
            .UseWaylandWithFallback()
            .LogToTrace();
}
