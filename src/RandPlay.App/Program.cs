using Avalonia;
using RandPlay.App.Startup;
using RandPlay.Core;
using RandPlay.Platform;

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

        StartupOptions.Parsed = options;

        try
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception exception)
        {
            StartupFailure.ReportWithoutUserInterface(options, exception);
            return StartupFailure.ExitCode;
        }
    }

    // Avalonia configuration, don't remove. The parameterless overload is what the visual
    // designer and the headless test host look for by convention.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
