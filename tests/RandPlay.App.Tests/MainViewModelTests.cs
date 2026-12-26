using System.ComponentModel;
using RandPlay.App.Localization;
using RandPlay.App.Services;
using RandPlay.App.Startup;
using RandPlay.App.ViewModels;
using RandPlay.Core;
using RandPlay.Core.Indexing;
using RandPlay.Core.Settings;
using RandPlay.Platform.Launching;
using RandPlay.Tests;
using Xunit;

namespace RandPlay.App.Tests;

// 提示文字取自进程内唯一的 LocalizationService，不能与切换语言的测试并行。
[Collection("Localization")]
public sealed class MainViewModelTests : IDisposable
{
    private readonly TestDirectory _directory = TestDirectory.Create();

    public void Dispose() => _directory.Dispose();

    // 启动时的初始状态

    [Fact]
    public void Constructor_ShowsTheSavedFolder()
    {
        using MainContext context = Create(savedFolder: _directory.Root);

        Assert.Equal(_directory.Root, context.ViewModel.FolderPath);
        Assert.True(context.ViewModel.HasFolder);
    }

    [Fact]
    public void Constructor_WithoutFolder_ShowsThatNoneIsChosen()
    {
        using MainContext context = Create();

        Assert.Equal(string.Empty, context.ViewModel.FolderPath);
        Assert.False(context.ViewModel.HasFolder);
    }

    // 设置变更（FR-1.4、FR-2.6）

    // FR-1.4：文件夹一变，显示与索引状态都要跟着更新。
    [Fact]
    public async Task ApplyingSettings_UpdatesTheFolderDisplayAndMarksTheIndexStale()
    {
        string folder = _directory.CreateFolder("videos");
        using MainContext context = Create(savedFolder: folder);
        await InitializeWithIndexAsync(context, FileIndex.Create(folder, ExtensionSet.CommonVideo, ["a.mp4"]));
        Assert.Equal(MessageSeverity.Info, context.ViewModel.StatusSeverity);

        context.Services.Settings.Update(settings => settings with { Directory = _directory.Root });

        Assert.Equal(_directory.Root, context.ViewModel.FolderPath);
        Assert.True(context.ViewModel.HasFolder);
        Assert.Equal(MessageSeverity.Warning, context.ViewModel.StatusSeverity);
        Assert.Contains(LocalizationService.Instance[LocKeys.IndexStale], context.ViewModel.StatusMessage);
    }

    // FR-2.6：类型一变同样重新判定；改回去就恢复为就绪。
    [Fact]
    public async Task ChangingTheType_MarksAReadyIndexAsStale_UntilItIsChangedBack()
    {
        string folder = _directory.CreateFolder("videos");
        using MainContext context = Create(savedFolder: folder);
        await InitializeWithIndexAsync(context, FileIndex.Create(folder, ExtensionSet.CommonVideo, ["a.mp4"]));

        context.Services.Settings.Update(settings => settings with { FileTypeId = FileTypeId.Image });
        Assert.Equal(MessageSeverity.Warning, context.ViewModel.StatusSeverity);

        context.Services.Settings.Update(settings => settings with { FileTypeId = FileTypeId.Video });
        Assert.Equal(MessageSeverity.Info, context.ViewModel.StatusSeverity);
    }

    // 索引状态（FR-4.8）

    [Fact]
    public async Task Initialize_WithoutIndex_ShowsThatThereIsNone()
    {
        using MainContext context = Create(savedFolder: _directory.Root);

        await context.ViewModel.InitializeAsync();

        Assert.Contains(LocalizationService.Instance[LocKeys.IndexNone], context.ViewModel.StatusMessage);
        Assert.Equal(MessageSeverity.Info, context.ViewModel.StatusSeverity);
    }

    [Fact]
    public async Task Initialize_WithAReadyIndex_ShowsHowManyFilesItContains()
    {
        string folder = _directory.CreateFolder("videos");
        using MainContext context = Create(savedFolder: folder);
        string[] files = [.. Enumerable.Range(1, 1234).Select(number => $"{number}.mp4")];

        await InitializeWithIndexAsync(context, FileIndex.Create(folder, ExtensionSet.CommonVideo, files));

        LocalizationService localization = LocalizationService.Instance;
        Assert.Equal(MessageSeverity.Info, context.ViewModel.StatusSeverity);
        Assert.Contains(LiteralPrefix(LocKeys.IndexReady), context.ViewModel.StatusMessage);
        Assert.Contains(1234.ToString("N0", localization.Culture), context.ViewModel.StatusMessage);
    }

    [Fact]
    public async Task Initialize_WithAnIndexForAnotherFolder_ShowsThatItIsStale()
    {
        using MainContext context = Create(savedFolder: _directory.Root);

        await InitializeWithIndexAsync(
            context,
            FileIndex.Create(_directory.CreateFolder("elsewhere"), ExtensionSet.CommonVideo, ["a.mp4"]));

        Assert.Contains(LocalizationService.Instance[LocKeys.IndexStale], context.ViewModel.StatusMessage);
        Assert.Equal(MessageSeverity.Warning, context.ViewModel.StatusSeverity);
    }

    [Fact]
    public async Task Initialize_WithACorruptIndexFile_ShowsThatItIsCorrupt()
    {
        using MainContext context = Create(savedFolder: _directory.Root);
        File.WriteAllText(context.Services.Paths.IndexPath, "{ this is not json");

        await context.ViewModel.InitializeAsync();

        Assert.Contains(LocalizationService.Instance[LocKeys.IndexCorrupt], context.ViewModel.StatusMessage);
        Assert.Equal(MessageSeverity.Warning, context.ViewModel.StatusSeverity);
    }

    // 建立索引（FR-3.1 到 FR-3.8）

    [Fact]
    public async Task BuildIndex_WithoutFolder_ShowsAnError_AndAsksForTheSettingsDialog()
    {
        using MainContext context = Create();
        int settingsRequests = 0;
        context.ViewModel.SettingsRequested += (_, _) => settingsRequests++;

        await context.ViewModel.BuildIndexCommand.ExecuteAsync(null);

        Assert.Equal(1, settingsRequests);
        Assert.Equal(new[] { LocalizationService.Instance[LocKeys.ErrorNoFolder] }, context.Dialogs.Errors);
        Assert.Equal(context.Dialogs.Errors[0], context.ViewModel.StatusMessage);
        Assert.Equal(MessageSeverity.Error, context.ViewModel.StatusSeverity);
        Assert.False(context.ViewModel.IsBuilding);
    }

    [Fact]
    public async Task BuildIndex_WithMissingFolder_ShowsFolderMissing()
    {
        string missing = Path.Combine(_directory.Root, "missing");
        using MainContext context = Create(savedFolder: missing);

        await context.ViewModel.BuildIndexCommand.ExecuteAsync(null);

        Assert.Equal(
            new[] { LocalizationService.Instance.Format(LocKeys.ErrorFolderMissing, missing) },
            context.Dialogs.Errors);
        Assert.Null(context.Services.Index.Current);
    }

    [Fact]
    public async Task BuildIndex_WithoutUsableExtensions_ShowsAnError()
    {
        using MainContext context = Create(savedFolder: _directory.Root, fileType: FileTypeId.Custom);

        await context.ViewModel.BuildIndexCommand.ExecuteAsync(null);

        Assert.Equal(
            new[] { LocalizationService.Instance[LocKeys.ErrorNoExtensions] },
            context.Dialogs.Errors);
        Assert.Null(context.Services.Index.Current);
    }

    [Fact]
    public async Task BuildIndex_SavesTheMatchingFiles_AndReportsHowManyWereFound()
    {
        string folder = _directory.CreateFolder("videos");
        _directory.CreateFile("videos/top.mp4");
        _directory.CreateFile("videos/sub/clip.MKV");
        _directory.CreateFile("videos/sub/notes.txt");
        using MainContext context = Create(savedFolder: folder);

        await context.ViewModel.BuildIndexCommand.ExecuteAsync(null);

        FileIndex index = CurrentIndex(context);
        Assert.Equal(folder, index.Directory);
        Assert.Equal(ExtensionSet.CommonVideo, index.Extensions);
        Assert.Equal(
            new[] { "sub/clip.MKV", "top.mp4" },
            index.Files.OrderBy(file => file, StringComparer.Ordinal));
        Assert.Equal(
            LocalizationService.Instance.Format(
                LocKeys.IndexDone,
                2.ToString("N0", LocalizationService.Instance.Culture)),
            context.ViewModel.StatusMessage);
        Assert.Equal(MessageSeverity.Info, context.ViewModel.StatusSeverity);
        Assert.Empty(context.Dialogs.Errors);
        Assert.False(context.ViewModel.IsBuilding);
        Assert.True(File.Exists(context.Services.Paths.IndexPath));
    }

    // FR-3.6：找到 0 个文件时，在同一条状态栏消息后面追加提示。
    [Fact]
    public async Task BuildIndex_WhenNothingMatches_WarnsInOneStatusLine()
    {
        using MainContext context = Create(savedFolder: _directory.CreateFolder("videos"));

        await context.ViewModel.BuildIndexCommand.ExecuteAsync(null);

        LocalizationService localization = LocalizationService.Instance;
        Assert.Equal(
            string.Join(" ", localization.Format(LocKeys.IndexDone, "0"), localization[LocKeys.IndexEmptyResult]),
            context.ViewModel.StatusMessage);
        Assert.Equal(MessageSeverity.Warning, context.ViewModel.StatusSeverity);
        Assert.Empty(CurrentIndex(context).Files);
    }

    // FR-3.3：无权限的目录跳过并计数，扫描照常完成。
    [Fact]
    public async Task BuildIndex_WhenSomeFoldersCannotBeAccessed_Finishes_AndWarns()
    {
        if (!DirectoryPermissions.IsSupported)
        {
            return;
        }

        string folder = _directory.CreateFolder("videos");
        _directory.CreateFile("videos/a.mp4");
        _directory.CreateFolder("videos/locked");
        using IDisposable unlock = DirectoryPermissions.DenyListing(Path.Combine(folder, "locked"));
        using MainContext context = Create(savedFolder: folder);

        await context.ViewModel.BuildIndexCommand.ExecuteAsync(null);

        Assert.Equal(new[] { "a.mp4" }, CurrentIndex(context).Files);
        Assert.Equal(MessageSeverity.Warning, context.ViewModel.StatusSeverity);
        Assert.Contains(
            LocalizationService.Instance.Format(LocKeys.IndexSkipped, "1"),
            context.ViewModel.StatusMessage);
    }

    // FR-3.1：已有仍有效的索引时先确认；拒绝则什么都不动。
    [Fact]
    public async Task BuildIndex_WhenAValidIndexExists_AsksBeforeReplacingIt()
    {
        string folder = _directory.CreateFolder("videos");
        _directory.CreateFile("videos/a.mp4");
        using MainContext context = Create(savedFolder: folder);
        await InitializeWithIndexAsync(context, FileIndex.Create(folder, ExtensionSet.CommonVideo, ["a.mp4"]));
        context.Dialogs.ConfirmResult = false;

        await context.ViewModel.BuildIndexCommand.ExecuteAsync(null);

        LocalizationService localization = LocalizationService.Instance;
        Assert.Equal(new[] { localization[LocKeys.IndexConfirmRebuildTitle] }, context.Dialogs.ConfirmationTitles);
        Assert.Equal(new[] { "a.mp4" }, CurrentIndex(context).Files);
        Assert.False(context.ViewModel.IsBuilding);
    }

    [Fact]
    public async Task BuildIndex_WhenThereIsNoValidIndex_DoesNotAsk()
    {
        using MainContext context = Create(savedFolder: _directory.CreateFolder("videos"));

        await context.ViewModel.BuildIndexCommand.ExecuteAsync(null);

        Assert.Empty(context.Dialogs.ConfirmationTitles);
    }

    // FR-3.5：取消后不写入索引，原有索引保持不变。
    // 在"正在建立"变为真的那一刻取消（早于扫描开始），结论不依赖扫描耗时。
    [Fact]
    public async Task BuildIndex_CancelledAsSoonAsItStarts_KeepsTheExistingIndex()
    {
        string folder = _directory.CreateFolder("videos");
        _directory.CreateFile("videos/a.mp4");
        _directory.CreateFile("videos/b.mkv");
        using MainContext context = Create(savedFolder: folder);
        await InitializeWithIndexAsync(context, FileIndex.Create(folder, ExtensionSet.CommonVideo, ["a.mp4"]));
        context.ViewModel.PropertyChanged += CancelWhenTheBuildStarts;

        await context.ViewModel.BuildIndexCommand.ExecuteAsync(null);

        Assert.Equal(LocalizationService.Instance[LocKeys.IndexCancelled], context.ViewModel.StatusMessage);
        Assert.Equal(new[] { "a.mp4" }, CurrentIndex(context).Files);
        Assert.Equal(MessageSeverity.Info, context.ViewModel.StatusSeverity);
        Assert.False(context.ViewModel.IsBuilding);

        void CancelWhenTheBuildStarts(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(MainViewModel.IsBuilding) && sender is MainViewModel { IsBuilding: true })
            {
                context.ViewModel.BuildIndexCancelCommand.Execute(null);
            }
        }
    }

    // FR-3.2：建立期间不能修改设置，也不能打开随机文件；建立结束后恢复。
    // 最近列表不在禁用范围里（FR-3.2 只约束随机打开与设置入口）。
    [Fact]
    public async Task WhileBuilding_SettingsAndOpenRandomAreUnavailable_UntilTheBuildEnds()
    {
        string folder = _directory.CreateFolder("videos");
        _directory.CreateFile("videos/a.mp4");
        using MainContext context = Create(savedFolder: folder);
        await InitializeWithIndexAsync(context, FileIndex.Create(folder, ExtensionSet.CommonVideo, ["a.mp4"]));
        await context.ViewModel.OpenRandomCommand.ExecuteAsync(null);
        RecentFileItem recent = Assert.Single(context.ViewModel.RecentFiles);
        bool? settingsAllowedWhileBuilding = null;
        bool? openRandomAllowedWhileBuilding = null;
        bool? recentOpenAllowedWhileBuilding = null;
        bool? containingFolderAllowedWhileBuilding = null;
        context.ViewModel.PropertyChanged += SnapshotWhenTheBuildStarts;

        await context.ViewModel.BuildIndexCommand.ExecuteAsync(null);

        Assert.False(settingsAllowedWhileBuilding);
        Assert.False(openRandomAllowedWhileBuilding);
        Assert.True(recentOpenAllowedWhileBuilding);
        Assert.True(containingFolderAllowedWhileBuilding);
        Assert.True(context.ViewModel.CanEditSettings);
        Assert.True(context.ViewModel.OpenRandomCommand.CanExecute(null));

        void SnapshotWhenTheBuildStarts(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(MainViewModel.IsBuilding) && sender is MainViewModel { IsBuilding: true })
            {
                settingsAllowedWhileBuilding = context.ViewModel.CanEditSettings;
                openRandomAllowedWhileBuilding = context.ViewModel.OpenRandomCommand.CanExecute(null);
                recentOpenAllowedWhileBuilding = context.ViewModel.OpenRecentFileCommand.CanExecute(recent);
                containingFolderAllowedWhileBuilding = context.ViewModel.OpenContainingFolderCommand.CanExecute(recent);
            }
        }
    }

    // FR-3.7：写入失败时说明原因；原子写入保证没有留下半截索引。
    [Fact]
    public async Task BuildIndex_WhenTheIndexCannotBeWritten_ReportsTheReason_AndKeepsNoIndex()
    {
        if (!DirectoryPermissions.IsSupported)
        {
            return;
        }

        string folder = _directory.CreateFolder("videos");
        _directory.CreateFile("videos/a.mp4");
        using MainContext context = Create(savedFolder: folder);
        using IDisposable lockIndex = DirectoryPermissions.DenyCreatingFiles(_directory.Root);

        await context.ViewModel.BuildIndexCommand.ExecuteAsync(null);

        Assert.Equal(MessageSeverity.Error, context.ViewModel.StatusSeverity);
        Assert.StartsWith(LiteralPrefix(LocKeys.IndexBuildFailed), context.ViewModel.StatusMessage);
        string shown = Assert.Single(context.Dialogs.Errors);
        Assert.Equal(context.ViewModel.StatusMessage, shown);
        Assert.Null(context.Services.Index.Current);
    }

    // 打开随机文件（FR-4.2、FR-4.4、FR-4.5、FR-5.1）

    [Fact]
    public async Task OpenRandom_IsUnavailable_UntilTheIndexIsLoaded()
    {
        string folder = _directory.CreateFolder("videos");
        using MainContext context = Create(savedFolder: folder);
        context.Services.Index.Save(FileIndex.Create(folder, ExtensionSet.CommonVideo, ["a.mp4"]));
        Assert.False(context.ViewModel.OpenRandomCommand.CanExecute(null));

        await context.ViewModel.InitializeAsync();

        Assert.True(context.ViewModel.OpenRandomCommand.CanExecute(null));
    }

    [Fact]
    public async Task OpenRandom_WithoutFolder_ShowsAnError()
    {
        using MainContext context = Create();
        await context.ViewModel.InitializeAsync();

        await context.ViewModel.OpenRandomCommand.ExecuteAsync(null);

        Assert.Equal(new[] { LocalizationService.Instance[LocKeys.ErrorNoFolder] }, context.Dialogs.Errors);
        Assert.Empty(context.Launcher.OpenedFiles);
    }

    [Fact]
    public async Task OpenRandom_WithAMissingFolder_ShowsFolderMissing()
    {
        string missing = Path.Combine(_directory.Root, "missing");
        using MainContext context = Create(savedFolder: missing);
        await context.ViewModel.InitializeAsync();

        await context.ViewModel.OpenRandomCommand.ExecuteAsync(null);

        Assert.Equal(
            new[] { LocalizationService.Instance.Format(LocKeys.ErrorFolderMissing, missing) },
            context.Dialogs.Errors);
    }

    // AUD-04：设置里存着非绝对路径的文件夹（界面走不进这种状态，但外部程序能直接改文件）：
    // "建立索引"与"打开随机"的前置检查都按"文件夹不存在"同一条拦下，报 Error.FolderMissing，
    // 既不扫描也不打开。"路径不是绝对路径"的专门文案只属于设置对话框的输入框（FR-1.3）。
    [Fact]
    public async Task BuildIndexAndOpenRandom_WithARelativeSavedFolder_ShowFolderMissing()
    {
        using MainContext context = Create();
        // 组装服务之后再污染：内存里的当前文件夹直接写相对路径（codec 只在"读文件"时校验，
        // 模拟的是旧版本或外部程序留下的、还没经过任何一次重载的状态）。
        context.Services.Settings.Update(current => current with { Directory = "relative/path" });

        await context.ViewModel.BuildIndexCommand.ExecuteAsync(null);

        Assert.Null(context.Services.Index.Current);
        Assert.False(context.ViewModel.IsBuilding);

        await context.ViewModel.InitializeAsync();
        await context.ViewModel.OpenRandomCommand.ExecuteAsync(null);

        Assert.Equal(
            new[]
            {
                LocalizationService.Instance.Format(LocKeys.ErrorFolderMissing, "relative/path"),
                LocalizationService.Instance.Format(LocKeys.ErrorFolderMissing, "relative/path"),
            },
            context.Dialogs.Errors);
        Assert.Empty(context.Launcher.OpenedFiles);
    }

    [Fact]
    public async Task OpenRandom_WithoutIndex_ShowsAnError()
    {
        using MainContext context = Create(savedFolder: _directory.Root);
        await context.ViewModel.InitializeAsync();

        await context.ViewModel.OpenRandomCommand.ExecuteAsync(null);

        Assert.Equal(new[] { LocalizationService.Instance[LocKeys.ErrorNoIndex] }, context.Dialogs.Errors);
        Assert.Empty(context.Launcher.OpenedFiles);
    }

    [Fact]
    public async Task OpenRandom_WhenTheIndexIsStale_ShowsAnError()
    {
        using MainContext context = Create(savedFolder: _directory.Root);
        await InitializeWithIndexAsync(
            context,
            FileIndex.Create(_directory.CreateFolder("elsewhere"), ExtensionSet.CommonVideo, ["a.mp4"]));

        await context.ViewModel.OpenRandomCommand.ExecuteAsync(null);

        Assert.Equal(new[] { LocalizationService.Instance[LocKeys.ErrorIndexStale] }, context.Dialogs.Errors);
        Assert.Empty(context.Launcher.OpenedFiles);
    }

    [Fact]
    public async Task OpenRandom_WhenTheIndexIsEmpty_ShowsAnError()
    {
        string folder = _directory.CreateFolder("videos");
        using MainContext context = Create(savedFolder: folder);
        await InitializeWithIndexAsync(context, FileIndex.Create(folder, ExtensionSet.CommonVideo, []));

        await context.ViewModel.OpenRandomCommand.ExecuteAsync(null);

        Assert.Equal(new[] { LocalizationService.Instance[LocKeys.ErrorIndexEmpty] }, context.Dialogs.Errors);
    }

    [Fact]
    public async Task OpenRandom_OpensAnIndexedFile_AndPutsItOnTopOfTheRecentList()
    {
        string folder = _directory.CreateFolder("videos");
        string file = _directory.CreateFile("videos/a.mp4");
        _directory.CreateFile("videos/not-indexed.mp4");
        using MainContext context = Create(savedFolder: folder);
        await InitializeWithIndexAsync(context, FileIndex.Create(folder, ExtensionSet.CommonVideo, ["a.mp4"]));

        // 打开成功只更新最近列表；状态栏保留打开窗口时写入的索引摘要（功能规格 FR-4.5、§7.1）。
        string statusBefore = context.ViewModel.StatusMessage;
        Assert.Contains(LiteralPrefix(LocKeys.IndexReady), statusBefore);
        await context.ViewModel.OpenRandomCommand.ExecuteAsync(null);

        Assert.Equal(new[] { file }, context.Launcher.OpenedFiles);
        Assert.Equal(statusBefore, context.ViewModel.StatusMessage);
        Assert.Equal(MessageSeverity.Info, context.ViewModel.StatusSeverity);
        Assert.Empty(context.Dialogs.Errors);

        RecentFileItem item = Assert.Single(context.ViewModel.RecentFiles);
        Assert.Equal(file, item.FullPath);
        Assert.Equal("a.mp4", item.FileName);
        Assert.Equal(folder, item.FolderPath);
        Assert.False(item.IsMissing);
        Assert.True(context.ViewModel.HasRecentFiles);
    }

    // FR-4.4：索引里的文件都已不存在时明确提示。
    [Fact]
    public async Task OpenRandom_WhenNoIndexedFileExistsAnymore_ShowsAnError()
    {
        string folder = _directory.CreateFolder("videos");
        using MainContext context = Create(savedFolder: folder);
        await InitializeWithIndexAsync(context, FileIndex.Create(folder, ExtensionSet.CommonVideo, ["gone.mp4"]));

        await context.ViewModel.OpenRandomCommand.ExecuteAsync(null);

        Assert.Equal(new[] { LocalizationService.Instance[LocKeys.ErrorFilesMissing] }, context.Dialogs.Errors);
        Assert.Empty(context.Launcher.OpenedFiles);
        Assert.Empty(context.ViewModel.RecentFiles);
    }

    // FR-4.5：没有关联程序时说明是哪种扩展名。
    [Fact]
    public async Task OpenRandom_WithoutAssociatedApp_ReportsTheExtension_AndKeepsItOutOfTheRecentList()
    {
        string folder = _directory.CreateFolder("videos");
        string file = _directory.CreateFile("videos/a.mp4");
        using MainContext context = Create(
            savedFolder: folder,
            launch: _ => LaunchResult.Fail(LaunchFailure.NoAssociation));
        await InitializeWithIndexAsync(context, FileIndex.Create(folder, ExtensionSet.CommonVideo, ["a.mp4"]));

        await context.ViewModel.OpenRandomCommand.ExecuteAsync(null);

        Assert.Equal(new[] { file }, context.Launcher.OpenedFiles);
        Assert.Equal(
            new[] { LocalizationService.Instance.Format(LocKeys.ErrorNoAssociation, "mp4") },
            context.Dialogs.Errors);
        Assert.Equal(MessageSeverity.Error, context.ViewModel.StatusSeverity);
        Assert.Empty(context.ViewModel.RecentFiles);
    }

    [Fact]
    public async Task OpenRandom_WhenLaunchingThrows_ReportsTheReason()
    {
        string folder = _directory.CreateFolder("videos");
        _directory.CreateFile("videos/a.mp4");
        using MainContext context = Create(
            savedFolder: folder,
            launch: _ => throw new InvalidOperationException("boom"));
        await InitializeWithIndexAsync(context, FileIndex.Create(folder, ExtensionSet.CommonVideo, ["a.mp4"]));

        await context.ViewModel.OpenRandomCommand.ExecuteAsync(null);

        Assert.Equal(
            new[] { LocalizationService.Instance.Format(LocKeys.ErrorLaunchFailed, "boom") },
            context.Dialogs.Errors);
        Assert.Empty(context.ViewModel.RecentFiles);
    }

    // 系统取消了这次打开（例如"打开方式"对话框被关掉）：什么也不提示。
    [Fact]
    public async Task OpenRandom_WhenTheSystemCancels_ShowsNothing()
    {
        string folder = _directory.CreateFolder("videos");
        _directory.CreateFile("videos/a.mp4");
        using MainContext context = Create(
            savedFolder: folder,
            launch: _ => LaunchResult.Fail(LaunchFailure.Cancelled));
        await InitializeWithIndexAsync(context, FileIndex.Create(folder, ExtensionSet.CommonVideo, ["a.mp4"]));

        // 状态栏这时是打开窗口时写入的索引状态，取消打开不应改变它。
        string statusBefore = context.ViewModel.StatusMessage;
        await context.ViewModel.OpenRandomCommand.ExecuteAsync(null);

        Assert.Empty(context.Dialogs.Errors);
        Assert.Equal(statusBefore, context.ViewModel.StatusMessage);
        Assert.Empty(context.ViewModel.RecentFiles);
    }

    // FR-4.6：后台触发（快捷键 / 命令行）失败时只显示状态栏，不弹模态框。
    [Fact]
    public async Task OpenRandomFromBackground_WithoutFolder_SetsTheStatusBar_AndShowsNoDialog()
    {
        using MainContext context = Create();
        await context.ViewModel.InitializeAsync();

        await context.ViewModel.OpenRandomFromBackgroundAsync();

        Assert.Empty(context.Dialogs.Errors);
        Assert.Equal(MessageSeverity.Error, context.ViewModel.StatusSeverity);
        Assert.Equal(LocalizationService.Instance[LocKeys.ErrorNoFolder], context.ViewModel.StatusMessage);
    }

    // 冷启动：索引还没载入时到达的后台触发（命令行转发抢在启动完成之前）既不打开也不丢弃，
    // InitializeAsync 载入索引后补执行一次（§8.2、FR-9.5）。
    [Fact]
    public async Task OpenRandomFromBackground_BeforeTheIndexIsLoaded_IsRemembered_AndOpensAfterInitialize()
    {
        string folder = _directory.CreateFolder("videos");
        string file = _directory.CreateFile("videos/a.mp4");
        using MainContext context = Create(savedFolder: folder);
        context.Services.Index.Save(FileIndex.Create(folder, ExtensionSet.CommonVideo, ["a.mp4"]));

        Task early = context.ViewModel.OpenRandomFromBackgroundAsync();

        Assert.True(early.IsCompleted);
        Assert.Empty(context.Launcher.OpenedFiles);

        await context.ViewModel.InitializeAsync();

        Assert.Equal(new[] { file }, context.Launcher.OpenedFiles);
        Assert.Empty(context.Dialogs.Errors);
    }

    // --open-random（排队）与转发（OpenRandomFromBackground）同时抢在索引载入前到达：
    // 两者合并为一个请求，InitializeAsync 只补执行一次。
    [Fact]
    public async Task BackgroundOpenRequests_QueuedBeforeInitialize_RunExactlyOnceAfterIt()
    {
        string folder = _directory.CreateFolder("videos");
        string file = _directory.CreateFile("videos/a.mp4");
        using MainContext context = Create(savedFolder: folder);
        context.Services.Index.Save(FileIndex.Create(folder, ExtensionSet.CommonVideo, ["a.mp4"]));

        context.ViewModel.QueueBackgroundOpen();
        await context.ViewModel.OpenRandomFromBackgroundAsync();
        await context.ViewModel.InitializeAsync();

        Assert.Equal(new[] { file }, context.Launcher.OpenedFiles);
    }

    // §7.1、FR-8.18：状态栏快捷键区按平台与注册状态选取文案键（纯判定）。
    [Theory]
    [InlineData(HotkeyStatus.Active, true, LocKeys.StatusHotkeyActive)]
    [InlineData(HotkeyStatus.Failed, true, LocKeys.StatusHotkeyFailed)]
    [InlineData(HotkeyStatus.Disabled, true, LocKeys.StatusHotkeyDisabled)]
    [InlineData(HotkeyStatus.NotSet, true, null)]
    [InlineData(HotkeyStatus.Active, false, LocKeys.StatusExternalShortcut)]
    [InlineData(HotkeyStatus.NotSet, false, LocKeys.StatusExternalShortcut)]
    public void HotkeyStatusKey_PicksTheRightTextPerPlatform(
        HotkeyStatus status,
        bool isWindows,
        string? expectedKey)
        => Assert.Equal(expectedKey, MainViewModel.HotkeyStatusKey(status, isWindows));

    // 最近文件（FR-5.2、FR-5.5、FR-5.6）

    [Fact]
    public async Task OpeningTheSameFileAgain_KeepsASingleEntry()
    {
        string folder = _directory.CreateFolder("videos");
        string file = _directory.CreateFile("videos/a.mp4");
        using MainContext context = Create(savedFolder: folder);
        await InitializeWithIndexAsync(context, FileIndex.Create(folder, ExtensionSet.CommonVideo, ["a.mp4"]));

        await context.ViewModel.OpenRandomCommand.ExecuteAsync(null);
        await context.ViewModel.OpenRandomCommand.ExecuteAsync(null);

        Assert.Equal(new[] { file, file }, context.Launcher.OpenedFiles);
        RecentFileItem item = Assert.Single(context.ViewModel.RecentFiles);
        Assert.Equal(file, item.FullPath);
    }

    [Fact]
    public async Task OpenRecentFile_OpensTheChosenFile()
    {
        string folder = _directory.CreateFolder("videos");
        string file = _directory.CreateFile("videos/a.mp4");
        using MainContext context = Create(savedFolder: folder);
        await InitializeWithIndexAsync(context, FileIndex.Create(folder, ExtensionSet.CommonVideo, ["a.mp4"]));
        await context.ViewModel.OpenRandomCommand.ExecuteAsync(null);
        RecentFileItem item = Assert.Single(context.ViewModel.RecentFiles);

        await context.ViewModel.OpenRecentFileCommand.ExecuteAsync(item);

        Assert.Equal(new[] { file, file }, context.Launcher.OpenedFiles);
    }

    // §5.10：最近列表里"打开所在文件夹"只交给平台层，不改变列表与选中项。
    [Fact]
    public async Task OpenContainingFolder_AsksTheLauncher_AndLeavesTheListAlone()
    {
        string folder = _directory.CreateFolder("videos");
        string file = _directory.CreateFile("videos/a.mp4");
        using MainContext context = Create(savedFolder: folder);
        await InitializeWithIndexAsync(context, FileIndex.Create(folder, ExtensionSet.CommonVideo, ["a.mp4"]));
        await context.ViewModel.OpenRandomCommand.ExecuteAsync(null);
        RecentFileItem item = Assert.Single(context.ViewModel.RecentFiles);

        await context.ViewModel.OpenContainingFolderCommand.ExecuteAsync(item);

        Assert.Equal(new[] { file }, context.Launcher.OpenedFolders);
        Assert.Single(context.ViewModel.RecentFiles);
        Assert.Empty(context.Dialogs.Errors);
    }

    // §5.10：文件已不存在时给出 Error.FileMissing，而不是"无法打开文件夹"。
    [Fact]
    public async Task OpenContainingFolder_WhenTheFileIsGone_ReportsIt()
    {
        string folder = _directory.CreateFolder("videos");
        string file = _directory.CreateFile("videos/a.mp4");
        using MainContext context = Create(savedFolder: folder);
        await InitializeWithIndexAsync(context, FileIndex.Create(folder, ExtensionSet.CommonVideo, ["a.mp4"]));
        await context.ViewModel.OpenRandomCommand.ExecuteAsync(null);
        RecentFileItem item = Assert.Single(context.ViewModel.RecentFiles);
        File.Delete(file);

        await context.ViewModel.OpenContainingFolderCommand.ExecuteAsync(item);

        Assert.Equal(new[] { LocalizationService.Instance[LocKeys.ErrorFileMissing] }, context.Dialogs.Errors);
    }

    // FR-5.5：移除只影响列表，不删除文件。
    [Fact]
    public async Task RemoveRecentFile_TakesItOutOfTheList_ButLeavesTheFileAlone()
    {
        string folder = _directory.CreateFolder("videos");
        string file = _directory.CreateFile("videos/a.mp4");
        using MainContext context = Create(savedFolder: folder);
        await InitializeWithIndexAsync(context, FileIndex.Create(folder, ExtensionSet.CommonVideo, ["a.mp4"]));
        await context.ViewModel.OpenRandomCommand.ExecuteAsync(null);
        RecentFileItem item = Assert.Single(context.ViewModel.RecentFiles);

        context.ViewModel.RemoveRecentFileCommand.Execute(item);

        Assert.Empty(context.ViewModel.RecentFiles);
        Assert.False(context.ViewModel.HasRecentFiles);
        Assert.Empty(context.Services.RecentFiles.Items);
        Assert.True(File.Exists(file));
    }

    // FR-5.6：已不存在的文件标记为失效但仍留在列表里；打开它时说明原因。
    [Fact]
    public async Task RefreshRecentFiles_MarksAFileThatWasDeleted_AndOpeningItReportsTheProblem()
    {
        string folder = _directory.CreateFolder("videos");
        string file = _directory.CreateFile("videos/a.mp4");
        bool fileStillExists = true;
        using MainContext context = Create(
            savedFolder: folder,
            launch: _ => fileStillExists
                ? LaunchResult.Ok
                : LaunchResult.Fail(LaunchFailure.TargetMissing));
        await InitializeWithIndexAsync(context, FileIndex.Create(folder, ExtensionSet.CommonVideo, ["a.mp4"]));
        await context.ViewModel.OpenRandomCommand.ExecuteAsync(null);
        RecentFileItem item = Assert.Single(context.ViewModel.RecentFiles);
        Assert.False(item.IsMissing);

        fileStillExists = false;
        File.Delete(file);
        context.ViewModel.RefreshRecentFiles();
        RecentFileItem missing = Assert.Single(context.ViewModel.RecentFiles);
        Assert.True(missing.IsMissing);

        await context.ViewModel.OpenRecentFileCommand.ExecuteAsync(item);

        Assert.Equal(new[] { file, file }, context.Launcher.OpenedFiles);
        Assert.Equal(new[] { LocalizationService.Instance[LocKeys.ErrorFileMissing] }, context.Dialogs.Errors);
    }

    // AUD-18：异步版检查与同步版效果一致——只更新缺失标记、保留列表与顺序；快照里没有的条目不背误锅。
    [Fact]
    public async Task RefreshRecentFilesAsync_MarksTheDeletedFile_AndPreservesTheList()
    {
        string folder = _directory.CreateFolder("videos");
        string fileA = _directory.CreateFile("videos/a.mp4");
        string fileB = _directory.CreateFile("videos/b.mp4");
        using MainContext context = Create(savedFolder: folder);
        // 直接写入最近列表（b 先进、a 后进＝a 在最前），再用同步刷新把界面列表建出来。
        context.Services.RecentFiles.Add(fileB);
        context.Services.RecentFiles.Add(fileA);
        context.ViewModel.RefreshRecentFiles();
        Assert.Equal(new[] { fileA, fileB }, context.ViewModel.RecentFiles.Select(item => item.FullPath));

        File.Delete(fileA);
        await context.ViewModel.RefreshRecentFilesAsync();

        Assert.Equal(new[] { fileA, fileB }, context.ViewModel.RecentFiles.Select(item => item.FullPath));
        Assert.True(context.ViewModel.RecentFiles.Single(item => item.FullPath == fileA).IsMissing);
        Assert.False(context.ViewModel.RecentFiles.Single(item => item.FullPath == fileB).IsMissing);
    }

    // FR-5.6：已有检查在进行时不再启动第二次探测，等它完成后照常更新列表。
    [Fact]
    public async Task RefreshRecentFilesAsync_WhileAProbeIsInFlight_DoesNotProbeAgainAndUpdatesOnCompletion()
    {
        string folder = _directory.CreateFolder("videos");
        string file = _directory.CreateFile("videos/a.mp4");
        var gate = new TaskCompletionSource<Dictionary<string, bool>>(TaskCreationOptions.RunContinuationsAsynchronously);
        int probeCalls = 0;
        using MainContext context = Create(
            savedFolder: folder,
            probeExistence: _ =>
            {
                probeCalls++;
                return gate.Task;
            });
        context.Services.RecentFiles.Add(file);
        context.ViewModel.RefreshRecentFiles();

        Task first = context.ViewModel.RefreshRecentFilesAsync();
        await context.ViewModel.RefreshRecentFilesAsync();

        Assert.Equal(1, probeCalls);
        Assert.False(first.IsCompleted);

        gate.SetResult(new Dictionary<string, bool>(StringComparer.Ordinal) { [file] = false });
        await first;

        RecentFileItem item = Assert.Single(context.ViewModel.RecentFiles);
        Assert.True(item.IsMissing);
    }

    // FR-5.6：探测进行期间新增的条目不在路径快照里，不得被这次快照结果误置灰。
    [Fact]
    public async Task RefreshRecentFilesAsync_AnEntryAddedAfterTheSnapshot_StaysPresent()
    {
        string folder = _directory.CreateFolder("videos");
        string oldFile = _directory.CreateFile("videos/a.mp4");
        string newFile = _directory.CreateFile("videos/b.mp4");
        var gate = new TaskCompletionSource<Dictionary<string, bool>>(TaskCreationOptions.RunContinuationsAsynchronously);
        string[] probedPaths = [];
        using MainContext context = Create(
            savedFolder: folder,
            probeExistence: paths =>
            {
                probedPaths = [.. paths];
                return gate.Task;
            });
        context.Services.RecentFiles.Add(oldFile);
        context.ViewModel.RefreshRecentFiles();

        Task first = context.ViewModel.RefreshRecentFilesAsync();
        Assert.Equal(new[] { oldFile }, probedPaths);

        // 探测尚未完成时新增一条最近文件（模拟快照之后的打开操作）。
        context.Services.RecentFiles.Add(newFile);
        context.ViewModel.RefreshRecentFiles();
        gate.SetResult(new Dictionary<string, bool>(StringComparer.Ordinal) { [oldFile] = false });
        await first;

        Assert.Equal(new[] { newFile, oldFile }, context.ViewModel.RecentFiles.Select(item => item.FullPath));
        Assert.False(context.ViewModel.RecentFiles.Single(item => item.FullPath == newFile).IsMissing);
        Assert.True(context.ViewModel.RecentFiles.Single(item => item.FullPath == oldFile).IsMissing);
    }

    // FR-7.4：界面语言一变，代码里拼出来的文案跟着重新生成。
    [Fact]
    public async Task ChangingTheLanguage_RegeneratesStatusTexts()
    {
        LocalizationService localization = LocalizationService.Instance;
        string original = localization.CurrentLanguage;
        try
        {
            using MainContext context = Create(savedFolder: _directory.CreateFolder("videos"));
            _directory.CreateFile("videos/a.mp4");

            // 组装服务时语言会被重设为"跟随系统"的结果，所以在这之后再切到英文。
            localization.ChangeLanguage(LanguageIds.DefaultCode);
            await context.ViewModel.BuildIndexCommand.ExecuteAsync(null);
            string englishStatus = context.ViewModel.StatusMessage;
            Assert.Equal(localization.Format(LocKeys.IndexDone, "1"), englishStatus);

            localization.ChangeLanguage(LanguageId.ChineseSimplified.ToCode());

            Assert.Equal(localization.Format(LocKeys.IndexDone, "1"), context.ViewModel.StatusMessage);
            Assert.NotEqual(englishStatus, context.ViewModel.StatusMessage);
        }
        finally
        {
            localization.ChangeLanguage(original);
        }
    }

    // FR-7.4、FR-7.5：状态栏里的索引摘要随语言整段重建，数字与日期用新语言的文化。
    [Fact]
    public async Task ChangingTheLanguage_RegeneratesTheIndexSummaryInTheStatusBar()
    {
        LocalizationService localization = LocalizationService.Instance;
        string original = localization.CurrentLanguage;
        try
        {
            string folder = _directory.CreateFolder("videos");
            using MainContext context = Create(savedFolder: folder);
            await InitializeWithIndexAsync(context, FileIndex.Create(folder, ExtensionSet.CommonVideo, ["a.mp4"]));

            localization.ChangeLanguage(LanguageIds.DefaultCode);
            string englishStatus = context.ViewModel.StatusMessage;
            Assert.Contains(LiteralPrefix(LocKeys.IndexReady), englishStatus);

            localization.ChangeLanguage(LanguageId.ChineseSimplified.ToCode());

            Assert.NotEqual(englishStatus, context.ViewModel.StatusMessage);
            Assert.Contains(LiteralPrefix(LocKeys.IndexReady), context.ViewModel.StatusMessage);
        }
        finally
        {
            localization.ChangeLanguage(original);
        }
    }

    private MainContext Create(
        string? savedFolder = null,
        FileTypeId fileType = FileTypeId.Video,
        string? customExtensions = null,
        Func<string, LaunchResult>? launch = null,
        Func<IReadOnlyList<string>, Task<Dictionary<string, bool>>>? probeExistence = null)
    {
        // 先写好设置文件，再像应用启动时那样把服务组装起来。
        var settings = new SettingsService(Path.Combine(_directory.Root, AppPaths.SettingsFileName));
        settings.Load();
        settings.Update(current => current with
        {
            Directory = savedFolder ?? string.Empty,
            FileTypeId = fileType,
            CustomExtensions = customExtensions ?? string.Empty,
        });

        var launcher = new RecordingLauncher(launch ?? (_ => LaunchResult.Ok));
        var dialogs = new RecordingDialogs();
        AppServices services = AppServices.Create(AppPaths.Resolve("randplay-tests", _directory.Root), launcher);
        return new MainContext(
            new MainViewModel(services, dialogs, probeExistence),
            services,
            launcher,
            dialogs);
    }

    // 预先在磁盘上放一份索引，再像启动时那样载入。
    private static async Task InitializeWithIndexAsync(MainContext context, FileIndex index)
    {
        context.Services.Index.Save(index);
        await context.ViewModel.InitializeAsync();
    }

    private static FileIndex CurrentIndex(MainContext context)
        => context.Services.Index.Current
            ?? throw new InvalidOperationException("There is no index in memory.");

    // 文案模板里第一个占位符之前的文字。
    private static string LiteralPrefix(string key) => LocalizationService.Instance[key].Split('{')[0];

    private sealed record MainContext(
        MainViewModel ViewModel,
        AppServices Services,
        RecordingLauncher Launcher,
        RecordingDialogs Dialogs) : IDisposable
    {
        public void Dispose() => ViewModel.Dispose();
    }

    private sealed class RecordingLauncher(Func<string, LaunchResult> openFile) : ILauncher
    {
        public List<string> OpenedFiles { get; } = [];

        public List<string> OpenedFolders { get; } = [];

        public LaunchResult OpenFile(string path)
        {
            OpenedFiles.Add(path);
            return openFile(path);
        }

        // 打开所在文件夹先不区分细节，测试只关心"被请求过"与失败提示。
        public LaunchResult OpenContainingFolder(string path)
        {
            OpenedFolders.Add(path);
            return File.Exists(path)
                ? LaunchResult.Ok
                : LaunchResult.Fail(LaunchFailure.TargetMissing, path);
        }
    }

    private sealed class RecordingDialogs : IDialogs
    {
        public List<string> Errors { get; } = [];

        public List<string> ConfirmationTitles { get; } = [];

        /// <summary>确认框的回答；默认同意。</summary>
        public bool ConfirmResult { get; set; } = true;

        public Task ShowErrorAsync(string message)
        {
            Errors.Add(message);
            return Task.CompletedTask;
        }

        public Task<bool> ConfirmAsync(string title, string message)
        {
            ConfirmationTitles.Add(title);
            return Task.FromResult(ConfirmResult);
        }
    }
}
