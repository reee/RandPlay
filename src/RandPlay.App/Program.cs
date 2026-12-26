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
        // DI-1：第一行就注册 AppDomain 兜底钩子，让解析参数、解析数据目录这些最早阶段的异常
        // 也走统一崩溃报告；界面线程钩子（Avalonia 的 Dispatcher.UnhandledException）要等分发器
        // 就绪，在 App.OnFrameworkInitializationCompleted 里注册。
        UnhandledCrashHandler.RegisterAppDomainHook();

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
        AppPaths paths;
        try
        {
            paths = AppPathResolver.Resolve(options);
            ISingleInstanceLock instanceLock = SingleInstanceFactory.CreateLock(paths);
            if (!instanceLock.TryAcquire())
            {
                // FR-9.2：已有实例在运行——把本次的动作转发给它，立即退出，不启动界面。
                return InstanceHandoff.ForwardToRunningInstance(paths, options);
            }

            // 本进程是运行中的实例：创建 IPC 服务挂到这里，但先不监听——等界面就绪、
            // 动作处理器接上之后由 App 启动监听（§8.3），否则转来的动作会被假应答丢弃。
            ISingleInstanceServer instanceServer = SingleInstanceFactory.CreateServer(paths);
            SingleInstanceHost.Attach(instanceLock, instanceServer);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            // 典型来源：非法的 --data-dir 让 Path.GetFullPath 抛 ArgumentException/NotSupportedException。
            // 与参数解析错误同样处理：说明原因并给出用法，退出码 2（FR-9.7）。
            // 异常可能发生在取得锁之后：这里同样关一次单实例通道（无则空操作），与兄弟分支口径一致。
            SingleInstanceHost.Shutdown();
            ConsoleHelper.AttachToParentConsole();
            Console.Error.WriteLine($"randplay: {exception.Message}");
            Console.Error.WriteLine(CommandLineOptions.Usage);
            return 2;
        }
        catch (Exception exception)
        {
            SingleInstanceHost.Shutdown();
            StartupFailure.ReportWithoutUserInterface(options, exception);
            return StartupFailure.ExitCode;
        }

        StartupOptions.Parsed = options;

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
    {
        AppBuilder builder = AppBuilder.Configure<App>()
            // ADR-0008：Linux 优先原生 Wayland 后端，初始化失败自动回退 X11；非 Linux 平台原样返回，Windows 行为不变。
            .UsePlatformDetect()
            .UseWaylandWithFallback()
            .LogToTrace();

        // 功能规格 §11：Wayland app_id 必须是 randplay。Avalonia 12 的 Wayland 后端把 app_id 默认取
        // 入口程序集名（RandPlay），Application.Name 不参与；AssemblyName 为 Windows 二进制必须保持
        // RandPlay.exe，所以经 AppBuilder.With 注册平台选项（12.2.1 的公开引用程序集不含
        // AvaloniaLocator.CurrentMutable，With 是官方口径；服务在 Start 装配后端时才被读取，链后注册同样生效）。
        if (PlatformInfo.IsLinux)
        {
            builder = builder.With(new WaylandPlatformOptions { AppId = AppInfo.DesktopAppId });
        }

        return builder;
    }
}
