using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using RandPlay.App.Startup;
using RandPlay.App.Views;
using RandPlay.Core;
using RandPlay.Platform.SingleInstance;

namespace RandPlay.App;

public partial class App : Application
{
    public AppServices Services { get; private set; } = null!;

    public override void Initialize()
    {
        // 功能规格 §11：桌面入口的 StartupWMClass / Wayland app_id 与 Linux 命令名一致。
        Name = AppInfo.DesktopAppId;
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Main 已经解析过命令行时直接复用；设计器与无界面测试不经过 Main，才在这里解析。
            CommandLineOptions options = StartupOptions.Parsed
                ?? CommandLineOptions.Parse(desktop.Args ?? []);

            // 退出时关闭 IPC 服务并释放实例锁（功能规格 §8.3）。设计器与无界面测试没有单实例服务。
            if (SingleInstanceHost.Server is not null)
            {
                desktop.Exit += (_, _) => SingleInstanceHost.Shutdown();
            }

            try
            {
                Services = AppServices.Create(options);
                desktop.MainWindow = new MainWindow(Services);
            }
            catch (Exception exception)
            {
                ShowStartupFailure(desktop, options, exception);
            }

            // FR-9.2：第二个进程转来动作时，把主窗口带到前台并执行动作。
            if (SingleInstanceHost.Server is { } server)
            {
                server.ActionReceived += action => Dispatcher.UIThread.Post(() => OnInstanceAction(desktop, action));
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    // FR-9.2。与 FR-4.7 相同的 Wayland 防抢焦点约束：只做恢复与激活，不强抢焦点，合成器拒绝也不报错。
    private static void OnInstanceAction(IClassicDesktopStyleApplicationLifetime desktop, InstanceAction action)
    {
        if (desktop.MainWindow is not { } window)
        {
            return;
        }

        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        if (!window.IsVisible)
        {
            window.Show();
        }

        window.Activate();

        if (action == InstanceAction.OpenRandom && window is MainWindow mainWindow)
        {
            _ = mainWindow.ViewModel.OpenRandomCommand.ExecuteAsync();
        }
    }

    // 功能规格 OP-1：界面框架已经可用时，用一个窗口把失败原因摆给用户看，而不是静默退出。
    private static void ShowStartupFailure(
        IClassicDesktopStyleApplicationLifetime desktop,
        CommandLineOptions options,
        Exception exception)
    {
        desktop.MainWindow = DialogWindow.Create(
            owner: null,
            StartupFailure.Title,
            560,
            new SelectableTextBlock
            {
                Text = StartupFailure.Describe(options, exception),
                TextWrapping = TextWrapping.Wrap,
            });

        desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
        desktop.Exit += (_, args) => args.ApplicationExitCode = StartupFailure.ExitCode;
    }
}
