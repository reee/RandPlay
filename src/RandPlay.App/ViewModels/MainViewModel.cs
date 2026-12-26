using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RandPlay.App.Localization;
using RandPlay.App.Services;
using RandPlay.App.Startup;
using RandPlay.Core;
using RandPlay.Core.Indexing;
using RandPlay.Core.Scanning;
using RandPlay.Core.Settings;
using RandPlay.Platform;
using RandPlay.Platform.Launching;

namespace RandPlay.App.ViewModels;

/// <summary>提示的级别，决定它在界面上的颜色（功能规格 UI-1）。</summary>
public enum MessageSeverity
{
    Info = 0,
    Warning = 1,
    Error = 2,
}

/// <summary>
/// 主窗口的状态与命令。视图只绑定这里；文件系统与操作系统的访问都在核心层和平台层（功能规格 NFR-5）。
/// 只应在界面线程上使用。
/// </summary>
public partial class MainViewModel : ObservableObject, IDisposable
{
    // 进度轮询间隔：每秒 8 次，不超过规格 FR-3.4 规定的刷新频率。
    private static readonly TimeSpan ProgressPollInterval = TimeSpan.FromMilliseconds(125);

    private readonly AppServices _services;
    private readonly IDialogs _dialogs;
    private readonly LocalizationService _localization;

    // 存在性探测的入口；默认为核心层的后台探测（NFR-5），测试可替换以控制完成时机。
    private readonly Func<IReadOnlyList<string>, Task<Dictionary<string, bool>>> _probeExistence;

    private readonly ObservableCollection<RecentFileItem> _recentItems = [];
    private readonly ReadOnlyObservableCollection<RecentFileItem> _recentView;

    // 状态栏上的一条提示。保留键与参数，语言切换时才能重新生成文案（FR-7.4）。
    private IReadOnlyList<StatusPart> _statusParts = [];

    // 状态栏当前显示的提示是不是索引摘要。摘要里的数字与日期在构造时按当时语言格式化，
    // 语言一变必须整段重建（FR-7.5）。
    private bool _statusShowsIndexSummary;

    // 当前索引状态对应的那段文案；它不在主窗口上常驻显示，只在打开窗口与设置变化时进状态栏。
    private StatusPart _indexStatusPart = StatusPart.Info(LocKeys.IndexNone);

    private IndexState _indexState;
    private bool _indexLoaded;

    // 索引载入前到达的后台“打开随机”请求（启动时 --open-random、或转发赶在启动完成之前）：
    // 先记下来，InitializeAsync 载入索引后补执行一次（功能规格 §8.2、FR-9.5）。
    private bool _pendingBackgroundOpen;

    /// <summary>当前文件夹，只读显示（文件夹在设置对话框中修改）。</summary>
    [ObservableProperty]
    private string _folderPath = string.Empty;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private MessageSeverity _statusSeverity;

    [ObservableProperty]
    private bool _isBuilding;

    [ObservableProperty]
    private int _filesFound;

    [ObservableProperty]
    private string _buildingText = string.Empty;

    [ObservableProperty]
    private RecentFileItem? _selectedRecentFile;

    /// <summary>用户点了"建立索引"却还没有设置文件夹：视图据此打开设置对话框（FR-3.1）。</summary>
    public event EventHandler? SettingsRequested;

    public MainViewModel(
        AppServices services,
        IDialogs dialogs,
        Func<IReadOnlyList<string>, Task<Dictionary<string, bool>>>? probeExistence = null)
    {
        _services = services;
        _dialogs = dialogs;
        _localization = services.Localization;
        // 属性名 RecentFiles 与此处的类型同名，静态方法必须写全名。
        _probeExistence = probeExistence ?? RandPlay.Core.RecentFiles.ProbeExistenceAsync;

        // 一律通过生成的属性赋值，不直接写后备字段（MVVMTK0034）。
        FolderPath = services.Settings.Current.Directory;
        _recentView = new ReadOnlyObservableCollection<RecentFileItem>(_recentItems);

        _services.Settings.Changed += OnSettingsChanged;
        _localization.LanguageChanged += OnLanguageChanged;
        _services.Hotkey.StatusChanged += OnHotkeyStatusChanged;
        RefreshIndexStatus();
    }

    /// <summary>设置对话框确定后文件夹可能变了：更新显示并重新判定索引状态（FR-1.4、FR-2.6）。</summary>
    private void OnSettingsChanged(object? sender, AppSettings settings)
    {
        FolderPath = settings.Directory;
        RefreshIndexState();

        // 主窗口上不再有常驻的索引状态行，设置一变就把新的状态放进状态栏。
        ShowIndexStatusInStatusBar();

        // 快捷键可能已被改到另一个仍处生效状态的组合：HotkeyService 状态没变就不会发事件，
        // 这里凭新设置刷新状态栏快捷键区的组合显示。
        OnPropertyChanged(nameof(HotkeyStatusText));
        OnPropertyChanged(nameof(HasHotkeyStatus));
    }

    public bool HasFolder => FolderPath.Length > 0;

    /// <summary>全局快捷键的注册状态（功能规格 §5.8.3）。状态栏的快捷键区据此选取文案。</summary>
    public HotkeyStatus HotkeyStatus => _services.Hotkey.Status;

    private void OnHotkeyStatusChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(HotkeyStatus));
        OnPropertyChanged(nameof(HotkeyStatusText));
        OnPropertyChanged(nameof(HasHotkeyStatus));
    }

    // 状态栏的快捷键区（功能规格 §7.1、§5.8、FR-8.18）

    /// <summary>运行平台是否在 Windows 上（决定快捷键区显示哪套文案，§5.8）。</summary>
    private bool IsWindowsPlatform { get; } = PlatformInfo.IsWindows;

    /// <summary>
    /// 状态栏快捷键区的文案：Windows 上按注册状态显示生效 / 失败 / 已禁用，
    /// 其它平台一律显示“由桌面配置触发”（FR-8.18）。随界面语言变化（FR-7.4）。
    /// </summary>
    public string HotkeyStatusText
    {
        get
        {
            string? key = HotkeyStatusKey(HotkeyStatus, IsWindowsPlatform);
            if (key is null)
            {
                return string.Empty;
            }

            return key == LocKeys.StatusHotkeyActive
                ? _localization.Format(key, HotkeyDisplay.Format(_localization, _services.Settings.Current.Hotkey))
                : _localization[key];
        }
    }

    public bool HasHotkeyStatus => HotkeyStatusText.Length > 0;

    /// <summary>按平台与注册状态选取快捷键区的文案键；不需要显示时为 <c>null</c>（纯逻辑，可测）。</summary>
    internal static string? HotkeyStatusKey(HotkeyStatus status, bool isWindows)
    {
        if (isWindows)
        {
            return status switch
            {
                HotkeyStatus.Active => LocKeys.StatusHotkeyActive,
                HotkeyStatus.Failed => LocKeys.StatusHotkeyFailed,
                HotkeyStatus.Disabled => LocKeys.StatusHotkeyDisabled,
                _ => null, // 已启用但未设置快捷键：无对应用户文案，不显示
            };
        }

        return LocKeys.StatusExternalShortcut;
    }

    partial void OnFolderPathChanged(string value)
        => OnPropertyChanged(nameof(HasFolder));

    /// <summary>建立索引期间不能修改设置（FR-3.2）：设置入口（齿轮按钮）据此禁用。</summary>
    public bool CanEditSettings => !IsBuilding;

    /// <summary>
    /// 是否已有索引文件（就绪、过期或已损坏都算）。有索引时按钮显示"重建索引"，
    /// 没有时显示"建立索引"（功能规格 §7.1）。
    /// </summary>
    public bool HasIndex => _indexState != IndexState.None;

    /// <summary>"建立索引"按钮的显示条件；建立中这两个按钮都让位给"取消"。</summary>
    public bool ShowBuildIndex => !IsBuilding && !HasIndex;

    /// <summary>"重建索引"按钮的显示条件。</summary>
    public bool ShowRebuildIndex => !IsBuilding && HasIndex;

    /// <summary>最近打开的文件，最新在前。</summary>
    public IReadOnlyList<RecentFileItem> RecentFiles => _recentView;

    public bool HasRecentFiles => _recentItems.Count > 0;

    /// <summary>
    /// 启动序列的第 6 步：把索引载入内存并判定状态（功能规格 §8.2、FR-4.8）。
    /// 读取在后台线程进行；完成之前不能打开随机文件。
    /// </summary>
    public async Task InitializeAsync()
    {
        await Task.Run(_services.Index.Load);
        _indexLoaded = true;
        RefreshIndexState();

        // 索引状态（文件数与建立时间，或"过期/已损坏"）属于打开时看一次的信息，
        // 主窗口上不常驻显示，这里放进状态栏（功能规格 §7.1）。
        ShowIndexStatusInStatusBar();

        // 启动完成前排队的后台打开请求（--open-random 启动、或命令行转发抢在索引载入之前到达）：
        // 在这里补执行，只执行一次（功能规格 §8.2、FR-9.5）。后台触发，失败只进状态栏（FR-4.6）。
        if (_pendingBackgroundOpen)
        {
            _pendingBackgroundOpen = false;
            await OpenRandomCoreAsync(background: true);
        }
    }

    /// <summary>
    /// 排队一次“打开随机文件”的后台请求，由 <c>InitializeAsync</c> 在索引载入后补执行。
    /// 用于启动序列第 8 步的 <c>--open-random</c>（功能规格 FR-9.5）。
    /// </summary>
    public void QueueBackgroundOpen() => _pendingBackgroundOpen = true;

    /// <summary>重新检查最近文件是否仍然存在。窗口被激活时调用，失效的条目会及时置灰（FR-5.6）。</summary>
    public void RefreshRecentFiles()
    {
        _services.RecentFiles.RefreshExistence();
        RebuildRecentItems();
    }

    // 是否有一次异步存在性检查正在进行。只在界面线程上读写（进入时同步检查、await 续体回界面线程），
    // 用于丢弃重叠的刷新，不做跨线程同步。
    private bool _recentRefreshInFlight;

    /// <summary>
    /// 异步版的存在性检查（FR-5.6）：界面线程只取路径快照，存在性探测交给核心层在后台线程完成
    /// （NFR-5，不在这里直接访问文件系统），结果回到界面线程后按快照更新标记并重建列表。
    /// 快照之后新增的条目不在快照里，一律按"存在"处理，不因快照滞后而误置灰。
    /// 已有检查在进行时直接返回，不并发叠加。
    /// </summary>
    public async Task RefreshRecentFilesAsync()
    {
        if (_recentRefreshInFlight)
        {
            return;
        }

        // 界面线程上的路径快照；空列表没有可检查的东西。
        string[] paths = [.. _services.RecentFiles.Items.Select(item => item.Path)];
        if (paths.Length == 0)
        {
            return;
        }

        _recentRefreshInFlight = true;
        try
        {
            Dictionary<string, bool> existsByPath = await _probeExistence(paths);

            _services.RecentFiles.RefreshExistence(path => !existsByPath.TryGetValue(path, out bool exists) || exists);
            RebuildRecentItems();
        }
        finally
        {
            _recentRefreshInFlight = false;
        }
    }

    public void Dispose()
    {
        _services.Settings.Changed -= OnSettingsChanged;
        _localization.LanguageChanged -= OnLanguageChanged;
        _services.Hotkey.StatusChanged -= OnHotkeyStatusChanged;
    }

    // 建立索引与打开随机文件共用的检查

    /// <summary>
    /// 建立索引与打开随机文件的前三条前置检查（FR-3.1、FR-4.2），顺序固定，命中即提示并返回 <c>false</c>：
    /// 没有设置文件夹、文件夹不存在、有效扩展名集合为空。
    /// </summary>
    /// <param name="openSettings">没有文件夹时是否接着打开设置对话框。只有"建立索引"这么做（FR-3.1）。</param>
    /// <param name="background">后台触发：失败只进状态栏，不弹模态框（FR-4.6）。</param>
    private async Task<bool> CheckRequestAsync(bool openSettings, bool background)
    {
        string folder = _services.Settings.Current.Directory;
        if (folder.Length == 0)
        {
            await ReportErrorAsync(background, LocKeys.ErrorNoFolder);
            if (openSettings)
            {
                SettingsRequested?.Invoke(this, EventArgs.Empty);
            }

            return false;
        }

        // FR-3.1 / FR-4.2 前置检查第 2 条：保存的文件夹只要校验不过（不存在或非绝对路径）就按同一条
        // 前置失败报告 FolderMissing——两种情况都无法扫描、无法打开。"路径不是绝对路径"的专门文案
        // （Error.FolderNotAbsolute）只属于设置对话框的输入框（FR-1.3）。
        if (!FolderInputValidator.Validate(folder).IsValid)
        {
            await ReportErrorAsync(background, LocKeys.ErrorFolderMissing, folder);
            return false;
        }

        if (GetCurrentExtensions().Count == 0)
        {
            await ReportErrorAsync(background, LocKeys.ErrorNoExtensions);
            return false;
        }

        return true;
    }

    // 建立索引

    /// <summary>建立索引（功能规格 §5.3）。建立期间由 <c>BuildIndexCancelCommand</c> 取消。</summary>
    [RelayCommand(IncludeCancelCommand = true)]
    private async Task BuildIndexAsync(CancellationToken cancellationToken)
    {
        // 索引文件可能被外部改动过，动手之前先重新判定一次状态。
        RefreshIndexState();

        if (!await CheckRequestAsync(openSettings: true, background: false))
        {
            return;
        }

        string folder = _services.Settings.Current.Directory;
        IReadOnlyList<string> extensions = GetCurrentExtensions();

        // 已有仍有效的索引时才需要确认是否覆盖（FR-3.1）。
        if (_indexState == IndexState.Ready && _services.Index.Current is { } readyIndex)
        {
            bool rebuild = await _dialogs.ConfirmAsync(
                _localization[LocKeys.IndexConfirmRebuildTitle],
                _localization.Format(LocKeys.IndexConfirmRebuildMessage, FormatCount(readyIndex.Files.Count)));
            if (!rebuild)
            {
                return;
            }
        }

        await BuildAsync(folder, extensions, cancellationToken);
    }

    private async Task BuildAsync(string folder, IReadOnlyList<string> extensions, CancellationToken cancellationToken)
    {
        IsBuilding = true;
        try
        {
            var progress = new ScanProgress();
            var request = new ScanRequest(folder, extensions);
            Task<ScanResult> scan = Task.Run(() => FileScanner.Scan(request, progress, cancellationToken), cancellationToken);

            // 轮询进度，而不是让扫描线程回调：刷新频率由这里控制，与扫描速度无关（FR-3.4）。
            while (!scan.IsCompleted)
            {
                FilesFound = progress.FilesFound;
                BuildingText = _localization.Format(LocKeys.IndexBuilding, FormatCount(FilesFound));
                await Task.WhenAny(scan, Task.Delay(ProgressPollInterval, CancellationToken.None));
            }

            ScanResult result = await scan;

            // 取消：丢弃扫描结果，不写入索引，原有索引保持不变（FR-3.5）。
            if (cancellationToken.IsCancellationRequested)
            {
                OnBuildCancelled();
                return;
            }

            if (!await TrySaveIndexAsync(FileIndex.Create(folder, extensions, result.Files)))
            {
                return;
            }

            // FR-3.8：写入后立即重新判定状态。
            RefreshIndexState();
            ReportBuildFinished(result);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            OnBuildCancelled();
        }
        catch (Exception exception)
        {
            await ReportBuildFailureAsync(exception.Message);
        }
        finally
        {
            IsBuilding = false;
        }
    }

    private async Task<bool> TrySaveIndexAsync(FileIndex index)
    {
        try
        {
            await Task.Run(() => _services.Index.Save(index));
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // FR-3.7：失败原因取 Error.IndexWriteFailed 的内容；原子写入保证原有索引文件没有变。
            await ReportBuildFailureAsync(_localization.Format(LocKeys.ErrorIndexWriteFailed, exception.Message));
            return false;
        }
    }

    private void OnBuildCancelled()
    {
        // 取消后界面恢复到取消前的索引状态。
        RefreshIndexState();
        SetStatus(MessageSeverity.Info, LocKeys.IndexCancelled);
    }

    private async Task ReportBuildFailureAsync(string reason)
    {
        SetStatus(MessageSeverity.Error, LocKeys.IndexBuildFailed, reason);
        await _dialogs.ShowErrorAsync(_localization.Format(LocKeys.IndexBuildFailed, reason));
    }

    // FR-3.6：找到 0 个文件、或有目录被跳过时，把对应的提示追加在同一条状态栏消息后面。
    private void ReportBuildFinished(ScanResult result)
    {
        List<StatusPart> parts = [StatusPart.Info(LocKeys.IndexDone, FormatCount(result.Files.Count))];
        if (result.Files.Count == 0)
        {
            parts.Add(StatusPart.Warning(LocKeys.IndexEmptyResult));
        }

        if (result.SkippedDirectories > 0)
        {
            parts.Add(StatusPart.Warning(LocKeys.IndexSkipped, FormatCount(result.SkippedDirectories)));
        }

        SetStatus(parts);
    }

    // 打开随机文件

    private bool CanOpenRandom()
        => _indexLoaded && !IsBuilding;

    /// <summary>"随机打开"按钮：界面点击触发，失败时弹错误对话框（功能规格 §5.4、FR-4.6）。</summary>
    [RelayCommand(CanExecute = nameof(CanOpenRandom))]
    private Task OpenRandomAsync()
        => OpenRandomCoreAsync(background: false);

    /// <summary>
    /// 快捷键、命令行转发等后台触发（功能规格 FR-8.12、FR-4.6）。正在建立索引时忽略（FR-4.2 第 8 条）；
    /// 失败只显示在状态栏，绝不弹模态框——后台触发时窗口未必在前台，模态框会滞留在看不见的地方。
    /// 索引还没载入（冷启动时转发抢在启动完成之前到达）时不丢弃：记下来，
    /// <c>InitializeAsync</c> 载入索引后补执行一次（§8.2）。
    /// </summary>
    public Task OpenRandomFromBackgroundAsync()
    {
        if (!_indexLoaded)
        {
            QueueBackgroundOpen();
            return Task.CompletedTask;
        }

        return CanOpenRandom() ? OpenRandomCoreAsync(background: true) : Task.CompletedTask;
    }

    private async Task OpenRandomCoreAsync(bool background)
    {
        RefreshIndexState();

        if (!await CheckRequestAsync(openSettings: false, background))
        {
            return;
        }

        // FR-4.2 第 4–7 条：只有"就绪"且非空的索引才能用于抽取，命中即停。
        // 状态为"就绪"时索引必然在内存里；万一不在，按已损坏处理。
        FileIndex? index = _services.Index.Current;
        string? error = _indexState switch
        {
            IndexState.Stale => LocKeys.ErrorIndexStale,
            IndexState.None => LocKeys.ErrorNoIndex,
            IndexState.Corrupt => LocKeys.ErrorIndexCorrupt,
            _ when index is null => LocKeys.ErrorIndexCorrupt,
            _ when index is { Files.Count: 0 } => LocKeys.ErrorIndexEmpty,
            _ => null,
        };
        if (error is not null)
        {
            await ReportErrorAsync(background, error);
            return;
        }

        string? path = await Task.Run(_services.Index.PickExistingFile);
        if (path is null)
        {
            await ReportErrorAsync(background, LocKeys.ErrorFilesMissing);
            return;
        }

        await OpenFileAsync(path, background);
    }

    // 最近文件

    // FR-3.2 只要求建立索引期间禁用随机打开与设置入口；最近列表照常可用。
    private bool CanOpenRecentFile(RecentFileItem? item)
        => item is not null;

    /// <summary>打开最近文件里的一项（FR-5.5）。文件已不存在的条目会以 Error.FileMissing 拒绝（FR-5.6）。</summary>
    [RelayCommand(CanExecute = nameof(CanOpenRecentFile))]
    private async Task OpenRecentFileAsync(RecentFileItem? item)
    {
        if (item is null)
        {
            return;
        }

        await OpenFileAsync(item.FullPath, background: false);
    }

    private bool CanRemoveRecentFile(RecentFileItem? item)
        => item is not null;

    /// <summary>在文件管理器中显示这一项（功能规格 §5.5、§5.10）。只读操作，不影响最近文件列表。</summary>
    [RelayCommand(CanExecute = nameof(CanOpenContainingFolder))]
    private async Task OpenContainingFolderAsync(RecentFileItem? item)
    {
        if (item is null)
        {
            return;
        }

        LaunchResult result;
        try
        {
            result = await Task.Run(() => _services.Launcher.OpenContainingFolder(item.FullPath));
        }
        catch (Exception exception)
        {
            await ShowErrorAsync(LocKeys.ErrorFolderOpenFailed, exception.Message);
            return;
        }

        if (result.Success || result.Failure == LaunchFailure.Cancelled)
        {
            return;
        }

        if (result.Failure == LaunchFailure.TargetMissing)
        {
            await ShowErrorAsync(LocKeys.ErrorFileMissing);
        }
        else
        {
            await ShowErrorAsync(LocKeys.ErrorFolderOpenFailed, result.Error ?? item.FullPath);
        }
    }

    private bool CanOpenContainingFolder(RecentFileItem? item)
        => item is not null;

    /// <summary>把一项移出列表，不删除文件（FR-5.5）。</summary>
    [RelayCommand(CanExecute = nameof(CanRemoveRecentFile))]
    private void RemoveRecentFile(RecentFileItem? item)
    {
        if (item is null)
        {
            return;
        }

        _services.RecentFiles.Remove(item.FullPath);
        RebuildRecentItems();
    }

    partial void OnIsBuildingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanEditSettings));
        OnPropertyChanged(nameof(ShowBuildIndex));
        OnPropertyChanged(nameof(ShowRebuildIndex));
        OpenRandomCommand.NotifyCanExecuteChanged();
        OpenRecentFileCommand.NotifyCanExecuteChanged();
        OpenContainingFolderCommand.NotifyCanExecuteChanged();
    }

    /// <summary>用默认程序打开一个文件；成功后记入最近文件（功能规格 FR-4.5、FR-5.1）。</summary>
    private async Task OpenFileAsync(string path, bool background)
    {
        LaunchResult result;
        try
        {
            result = await Task.Run(() => _services.Launcher.OpenFile(path));
        }
        catch (Exception exception)
        {
            await ReportErrorAsync(background, LocKeys.ErrorLaunchFailed, exception.Message);
            return;
        }

        if (result.Success)
        {
            // 打开过的文件由最近列表体现；状态栏保留应用 / 索引状态，不在这里重复（功能规格 §7.1）。
            _services.RecentFiles.Add(path);
            RebuildRecentItems();
        }
        else if (result.Failure != LaunchFailure.Cancelled)
        {
            // FR-4.5：失败的文件不加入最近文件。没有关联程序时给出更具体的原因。
            await ReportErrorAsync(background, GetLaunchErrorKey(result), GetLaunchErrorArguments(result, path));
        }
    }

    private static string GetLaunchErrorKey(LaunchResult result) => result.Failure switch
    {
        LaunchFailure.TargetMissing => LocKeys.ErrorFileMissing,
        LaunchFailure.NoAssociation => LocKeys.ErrorNoAssociation,
        _ => LocKeys.ErrorLaunchFailed,
    };

    private static object?[] GetLaunchErrorArguments(LaunchResult result, string path)
        => result.Failure switch
        {
            LaunchFailure.NoAssociation => new object?[] { Path.GetExtension(path).TrimStart('.') },
            LaunchFailure.TargetMissing => Array.Empty<object?>(),
            _ => new object?[] { result.Error ?? path },
        };

    private void RebuildRecentItems()
    {
        // 重建列表会清掉选中项，所以先记下选的是哪一条，重建后再选回去。
        string? selectedPath = SelectedRecentFile?.FullPath;

        _recentItems.Clear();
        foreach (RecentFile file in _services.RecentFiles.Items)
        {
            _recentItems.Add(new RecentFileItem(file.Path, file.IsMissing));
        }

        SelectedRecentFile = _recentItems.FirstOrDefault(
            item => string.Equals(item.FullPath, selectedPath, StringComparison.Ordinal));
        OnPropertyChanged(nameof(HasRecentFiles));
    }

    // 索引状态与状态栏

    private IReadOnlyList<string> GetCurrentExtensions()
        => ExtensionSet.Resolve(_services.Settings.Current.FileTypeId, _services.Settings.Current.CustomExtensions);

    /// <summary>按当前设置重新判定索引状态。设置变化、建立结束、打开随机文件之前都要调用。</summary>
    private void RefreshIndexState()
    {
        _indexState = _services.Index.GetState(_services.Settings.Current.Directory, GetCurrentExtensions());
        RefreshIndexStatus();

        // 按钮文案跟着"有没有索引文件"变化（建立索引 / 重建索引）。
        OnPropertyChanged(nameof(HasIndex));
        OnPropertyChanged(nameof(ShowBuildIndex));
        OnPropertyChanged(nameof(ShowRebuildIndex));
        OpenRandomCommand.NotifyCanExecuteChanged();
    }

    private void RefreshIndexStatus()
    {
        FileIndex? index = _services.Index.Current;
        _indexStatusPart = _indexState switch
        {
            // FR-7.5：数字与日期按界面语言对应的文化显示。
            IndexState.Ready when index is not null => StatusPart.Info(
                LocKeys.IndexReady,
                FormatCount(index.Files.Count),
                index.BuiltAtUtc.ToLocalTime().ToString("g", _localization.Culture)),
            // 过期与已损坏用警告色；其余（没有索引）用默认色。
            IndexState.Stale => StatusPart.Warning(LocKeys.IndexStale),
            IndexState.Corrupt => StatusPart.Warning(LocKeys.IndexCorrupt),
            _ => StatusPart.Info(LocKeys.IndexNone),
        };
    }

    /// <summary>把打开窗口时看的摘要放进状态栏：类型 · 索引状态（文件数与时间，或过期 / 已损坏）。</summary>
    private void ShowIndexStatusInStatusBar()
    {
        SetStatus([
            StatusPart.Info(SettingsViewModel.FileTypeKey(_services.Settings.Current.FileTypeId)),
            StatusPart.Separator(),
            _indexStatusPart,
        ]);
        _statusShowsIndexSummary = true;
    }

    /// <summary>弹错误对话框，同时把这条提示留在状态栏（功能规格 FR-4.6）。</summary>
    private async Task ShowErrorAsync(string key, params object?[] arguments)
    {
        SetStatus(MessageSeverity.Error, key, arguments);
        await _dialogs.ShowErrorAsync(_localization.Format(key, arguments));
    }

    /// <summary>
    /// 报告一条失败：界面点击触发时弹模态框并写状态栏；快捷键 / 命令行等后台触发时只写状态栏（FR-4.6）。
    /// </summary>
    private async Task ReportErrorAsync(bool background, string key, params object?[] arguments)
    {
        SetStatus(MessageSeverity.Error, key, arguments);
        if (!background)
        {
            await _dialogs.ShowErrorAsync(_localization.Format(key, arguments));
        }
    }

    private void SetStatus(MessageSeverity severity, string key, params object?[] arguments)
        => SetStatus([StatusPart.Create(severity, key, arguments)]);

    private void SetStatus(IReadOnlyList<StatusPart> parts)
    {
        _statusParts = parts;
        _statusShowsIndexSummary = false;

        // 一条提示由几段组成时，整条按其中最严重的级别显示。
        StatusSeverity = parts.Select(part => part.Severity).DefaultIfEmpty(MessageSeverity.Info).Max();
        StatusMessage = FormatStatus(parts);
    }

    private string FormatStatus(IReadOnlyList<StatusPart> parts)
        => string.Join(" ", parts.Select(part => _localization.Format(part.Key, part.Arguments)));

    private string FormatCount(int count)
        => count.ToString("N0", _localization.Culture);

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        // 文案是在代码里拼出来的，界面语言一变要跟着重新生成（FR-7.4）。
        RefreshIndexStatus();
        if (_statusShowsIndexSummary)
        {
            // 摘要里的数字与日期是按旧语言格式化好的字符串，必须用新语言重新构造（FR-7.5）。
            ShowIndexStatusInStatusBar();
        }
        else
        {
            StatusMessage = FormatStatus(_statusParts);
        }

        if (IsBuilding)
        {
            BuildingText = _localization.Format(LocKeys.IndexBuilding, FormatCount(FilesFound));
        }

        // 快捷键区的文案（含组合里的按键名）是代码里拼出来的，语言一变要重新生成（FR-7.4）。
        OnPropertyChanged(nameof(HotkeyStatusText));
        OnPropertyChanged(nameof(HasHotkeyStatus));
    }

    /// <summary>状态栏提示里的一段：一条文案及其参数。</summary>
    private readonly record struct StatusPart(MessageSeverity Severity, string Key, object?[] Arguments)
    {
        public static StatusPart Create(MessageSeverity severity, string key, params object?[] arguments)
            => new(severity, key, arguments);

        public static StatusPart Info(string key, params object?[] arguments)
            => new(MessageSeverity.Info, key, arguments);

        public static StatusPart Warning(string key, params object?[] arguments)
            => new(MessageSeverity.Warning, key, arguments);

        /// <summary>几段之间的分隔符。</summary>
        public static StatusPart Separator() => Info(LocKeys.MainStatusSeparator);
    }
}
