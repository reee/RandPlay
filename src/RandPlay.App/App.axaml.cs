using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using RandPlay.App.Startup;
using RandPlay.App.Views;
using RandPlay.Core;
using RandPlay.Platform;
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
        // DI-1：分发器已就绪，注册界面线程的未处理异常钩子。
        UnhandledCrashHandler.RegisterUiThreadHook();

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

                // FR-8.8（启动序列第 6 步）：已启用且已设置时注册全局快捷键（非 Windows 为空操作）。
                // 失败不弹窗，状态变化由状态栏的快捷键区显示（FR-8.8）。
                Services.Hotkey.TryApply(Services.Settings.Current.Hotkey);

                // FR-8.14 / §8.3：退出时注销快捷键。
                desktop.Exit += (_, _) => Services.Hotkey.Dispose();

                // FR-8.12：触发后与点击“打开随机文件”完全相同；与后台触发一样先尝试把主窗口
                // 带到前台（FR-4.7）。事件来自平台层的监听线程，切回界面线程再执行。
                Services.Hotkey.Triggered += (_, _) =>
                {
                    try
                    {
                        Dispatcher.UIThread.Post(() => OnHotkeyTriggered(desktop));
                    }
                    catch (Exception)
                    {
                        // 退出竞态：分发器已在拆除，Post 本身就抛。与实例动作路径同样就地吞掉，
                        // 不让它逸到监听线程进而撞上 AppDomain 兜底钩子、误报一次崩溃。
                    }
                };

                desktop.MainWindow = new MainWindow(Services);
            }
            catch (Exception exception)
            {
                ShowStartupFailure(desktop, options, exception);
            }

            // FR-9.2：第二个进程转来动作时，按 FR-4.7 处理主窗口并执行动作。
            // FR-9.4：ok 只有在界面线程真正受理动作后才回——返回的 Task 等 Post 排入界面线程队列、
            // 回调执行完才完成；界面线程挂死排不到队列时不回应答，转发方按超时判无应答。
            // 先接上处理器、主窗口确认就绪后才开始监听：启动失败（主窗口是失败窗口）时不监听，
            // 让转发方按超时判无应答，好过应答 ok 却把动作丢弃。
            if (SingleInstanceHost.Server is { } server)
            {
                server.ActionReceived += action =>
                {
                    var accepted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    try
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            try
                            {
                                OnInstanceAction(desktop, action);
                            }
                            catch (Exception)
                            {
                                // 动作执行失败不影响活性判定：界面线程已受理并执行（FR-4.6 后台失败只进状态栏）。
                            }

                            accepted.TrySetResult();
                        });
                    }
                    catch (Exception)
                    {
                        // 退出竞态：分发器已在拆除，Post 本身就抛（回调永远轮不到执行）。
                        // 按"已受理"就地完成 TCS 照常应答 ok，避免连接悬挂到转发超时误判无应答。
                        accepted.TrySetResult();
                    }

                    return accepted.Task;
                };

                if (desktop.MainWindow is MainWindow)
                {
                    server.Start();
                }
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    // FR-9.2。
    private static void OnInstanceAction(IClassicDesktopStyleApplicationLifetime desktop, InstanceAction action)
    {
        if (desktop.MainWindow is not MainWindow window)
        {
            return;
        }

        TryBringMainWindowToFront(window, TriggerSource.CommandForward);

        if (action == InstanceAction.OpenRandom)
        {
            // FR-4.6：命令行转发属于后台触发，失败只显示状态栏，不弹模态框。
            window.ViewModel.OpenRandomFromBackgroundAsync().Observe();
        }
    }

    // FR-8.12：快捷键触发与点击“随机打开”行为一致；按 FR-4.7 先尝试把主窗口带到前台，
    // 失败按 FR-4.6 只进状态栏（后台触发不弹模态框）。
    private static void OnHotkeyTriggered(IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (desktop.MainWindow is not MainWindow window)
        {
            return;
        }

        TryBringMainWindowToFront(window, TriggerSource.Hotkey);

        window.ViewModel.OpenRandomFromBackgroundAsync().Observe();
    }

    // FR-4.7 的前台处理，按会话口径：Windows 与纯 X11 会话尝试把主窗口带到前台；Wayland 会话
    // （含 X11 回退跑在 Wayland 上时）后台触发整段跳过——不发激活/映射请求，也不改变显示/最小化
    // 状态，以免把用户切到 RandPlay 所在工作区。快捷键只在 Windows 注册，该来源恒为"尝试带到前台"。
    private static void TryBringMainWindowToFront(Window window, TriggerSource source)
    {
        if (ForegroundPolicy.ShouldRequestActivation(PlatformInfo.IsWaylandSession, source))
        {
            BringMainWindowToFront(window);
        }
    }

    // FR-4.7 的前台尝试：最小化时恢复、隐藏时显示，然后只 Activate，不强抢焦点。
    private static void BringMainWindowToFront(Window window)
    {
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        if (!window.IsVisible)
        {
            window.Show();
        }

        window.Activate();
    }

    // 功能规格 OP-1：界面框架已经可用时，用一个窗口把失败原因摆给用户看，而不是静默退出。
    private static void ShowStartupFailure(
        IClassicDesktopStyleApplicationLifetime desktop,
        CommandLineOptions options,
        Exception exception)
    {
        // OP-1：可能已有主窗口在建（组装到一半才失败）。先换掉主窗口、定好退出模式，再关旧窗口：
        // 顺序反了的话，在 OnLastWindowClose 口径下关闭旧主窗口会当场触发退出，失败窗口还没亮相就结束。
        Window? previous = desktop.MainWindow;
        Window failureWindow = DialogWindow.Create(
            owner: null,
            StartupFailure.Title,
            560,
            new SelectableTextBlock
            {
                Text = StartupFailure.Describe(options, exception),
                TextWrapping = TextWrapping.Wrap,
            });

        desktop.MainWindow = failureWindow;
        desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
        desktop.Exit += (_, args) => args.ApplicationExitCode = StartupFailure.ExitCode;
        UnhandledCrashHandler.CloseReplacedWindow(previous, failureWindow);
    }
}
