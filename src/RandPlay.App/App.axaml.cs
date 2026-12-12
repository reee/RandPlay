using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using RandPlay.App.Startup;
using RandPlay.App.Views;
using RandPlay.Core;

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

            try
            {
                Services = AppServices.Create(options);
                desktop.MainWindow = new MainWindow(Services);
            }
            catch (Exception exception)
            {
                ShowStartupFailure(desktop, options, exception);
            }
        }

        base.OnFrameworkInitializationCompleted();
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
