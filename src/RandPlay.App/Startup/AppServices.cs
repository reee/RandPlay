using RandPlay.App.Localization;
using RandPlay.App.Services;
using RandPlay.Core;
using RandPlay.Core.Indexing;
using RandPlay.Core.Settings;
using RandPlay.Platform;
using RandPlay.Platform.Hotkeys;
using RandPlay.Platform.Launching;

namespace RandPlay.App.Startup;

/// <summary>
/// 应用的全部长期服务，在界面初始化时创建一次，再传给各窗口。
/// 手工装配（不用容器）：依赖关系一目了然。
/// </summary>
public sealed class AppServices
{
    private AppServices(
        AppPaths paths,
        SettingsService settings,
        LocalizationService localization,
        IndexService index,
        RecentFiles recentFiles,
        ILauncher launcher,
        HotkeyService hotkey)
    {
        Paths = paths;
        Settings = settings;
        Localization = localization;
        Index = index;
        RecentFiles = recentFiles;
        Launcher = launcher;
        Hotkey = hotkey;
    }

    public AppPaths Paths { get; }

    public SettingsService Settings { get; }

    public LocalizationService Localization { get; }

    /// <summary>索引：载入、保存、判定状态、抽取（功能规格 §4.1）。</summary>
    public IndexService Index { get; }

    /// <summary>本次运行期间打开过的文件（功能规格 §5.5）。</summary>
    public RecentFiles RecentFiles { get; }

    public ILauncher Launcher { get; }

    /// <summary>全局快捷键的注册与触发（功能规格 §5.8.3）。退出时随应用一起注销（FR-8.14）。</summary>
    public HotkeyService Hotkey { get; }

    public static AppServices Create(CommandLineOptions options)
        => Create(AppPathResolver.Resolve(options));

    /// <param name="launcher">替换默认的平台启动器；测试用。</param>
    public static AppServices Create(AppPaths paths, ILauncher? launcher = null)
    {
        var settings = new SettingsService(paths.SettingsFilePath);
        settings.Load();

        LocalizationService localization = LocalizationService.Instance;
        localization.ApplySetting(settings.Current.Language);

        return new AppServices(
            paths,
            settings,
            localization,
            new IndexService(paths.IndexPath),
            new RecentFiles(),
            launcher ?? LauncherFactory.Create(),
            new HotkeyService(HotkeyFactory.Create()));
    }
}
