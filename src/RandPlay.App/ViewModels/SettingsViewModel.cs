using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RandPlay.App.Localization;
using RandPlay.App.Services;
using RandPlay.Core;
using RandPlay.Core.Settings;
using RandPlay.Platform;

namespace RandPlay.App.ViewModels;

/// <summary>
/// 设置对话框的状态与命令（功能规格 §5.6）。所有修改只作用于草稿，"确定"时一次性应用并保存；
/// 关闭对话框等于放弃草稿。全局快捷键（功能规格 §5.8）：Windows 上是可录制的草稿组，
/// 其它平台是外部快捷键说明面板（§5.8.4）。
/// 只应在界面线程上使用。
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject, IDisposable
{
    private readonly SettingsService _settings;
    private readonly LocalizationService _localization;
    private readonly IFilePickers _pickers;
    private readonly HotkeyService _hotkey;

    // 打开对话框时的设置快照（不可变记录）。确定时保存失败会让内存暂用新值（DR-4），
    // 此后取消/关闭对话框要恢复这份快照（FR-6.3，规格对 DR-4 的澄清）。
    private readonly AppSettings _originalSettings;

    // 最近一次“确定”是否以保存失败结束：为真时 Cancel() 需要回滚。
    private bool _needsRollback;

    // 快捷键草稿：只在 Windows 上编辑；其它平台保持与已保存值一致，确定时不会触发重注册。
    private HotkeyModifiers _draftModifiers;
    private string _draftKey;

    // 复制片段成功后，按钮短暂显示"已复制"（FR-8.16）。翻转由视图的定时器完成。
    private bool _copyDone;

    [ObservableProperty]
    private string _folderInput = string.Empty;

    [ObservableProperty]
    private FileTypeOption? _selectedFileType;

    [ObservableProperty]
    private string _customExtensionsInput = string.Empty;

    [ObservableProperty]
    private LanguageOption? _selectedLanguage;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    private bool _hotkeyEnabled;

    [ObservableProperty]
    private bool _isRecording;

    [ObservableProperty]
    private bool _showWinWarning;

    public SettingsViewModel(
        SettingsService settings,
        LocalizationService localization,
        IFilePickers pickers,
        HotkeyService hotkey)
    {
        _settings = settings;
        _localization = localization;
        _pickers = pickers;
        _hotkey = hotkey;

        FileTypes =
        [
            new FileTypeOption(FileTypeId.Video, FileTypeKey(FileTypeId.Video), localization),
            new FileTypeOption(FileTypeId.VideoAll, FileTypeKey(FileTypeId.VideoAll), localization),
            new FileTypeOption(FileTypeId.Image, FileTypeKey(FileTypeId.Image), localization),
            new FileTypeOption(FileTypeId.ImageAll, FileTypeKey(FileTypeId.ImageAll), localization),
            new FileTypeOption(FileTypeId.Custom, FileTypeKey(FileTypeId.Custom), localization),
        ];
        Languages =
        [
            new LanguageOption(LanguageId.Auto, LocKeys.SettingsLanguageAuto, localization),
            new LanguageOption(LanguageId.English, LocKeys.SettingsLanguageEnglish, localization),
            new LanguageOption(LanguageId.ChineseSimplified, LocKeys.SettingsLanguageChinese, localization),
        ];

        // 一律通过生成的属性赋值，不直接写后备字段（MVVMTK0034）。
        AppSettings current = settings.Current;
        _originalSettings = current;
        FolderInput = current.Directory;
        SelectedFileType = FileTypes.FirstOrDefault(option => option.Id == current.FileTypeId) ?? FileTypes[0];
        CustomExtensionsInput = current.CustomExtensions;
        SelectedLanguage = Languages.FirstOrDefault(option => option.Value == current.Language) ?? Languages[0];
        HotkeyEnabled = current.Hotkey.Enabled;
        _draftModifiers = current.Hotkey.Modifiers;
        _draftKey = current.Hotkey.Key;

        // 版本号是代码里拼出的文案，不走 {loc:LocExtension}，必须自己跟随语言切换（FR-7.4）。
        _localization.LanguageChanged += OnLanguageChanged;
    }

    /// <summary>文件类型对应的文案键（功能规格附录 B 的 `Settings.FileType.*`）。</summary>
    /// <remarks>未命名值抛异常，不静默落入某一类型；新增枚举成员时这里只是普通分支，记得同步。</remarks>
    internal static string FileTypeKey(FileTypeId id) => id switch
    {
        FileTypeId.Video => LocKeys.SettingsFileTypeVideo,
        FileTypeId.VideoAll => LocKeys.SettingsFileTypeVideoAll,
        FileTypeId.Image => LocKeys.SettingsFileTypeImage,
        FileTypeId.ImageAll => LocKeys.SettingsFileTypeImageAll,
        FileTypeId.Custom => LocKeys.SettingsFileTypeCustom,
        _ => throw new ArgumentOutOfRangeException(nameof(id), id, "未知的文件类型。"),
    };

    /// <summary>文件类型的五个选项（FR-2.1）。</summary>
    public IReadOnlyList<FileTypeOption> FileTypes { get; }

    /// <summary>语言的三个选项（FR-7.2）。</summary>
    public IReadOnlyList<LanguageOption> Languages { get; }

    /// <summary>对话框底部左侧的版本号（§7.3），参数来自工程版本号的唯一来源（FR-12.1）。</summary>
    public string VersionText => _localization.Format(LocKeys.SettingsVersion, AppInfo.Version);

    /// <summary>设置已应用并保存；视图据此关闭对话框。</summary>
    public event EventHandler? Applied;

    public bool HasError => ErrorMessage.Length > 0;

    public bool IsCustomType => SelectedFileType?.Id == FileTypeId.Custom;

    /// <summary>
    /// 内置类型（常见 / 所有的视频与图像）的预设扩展名，在"自定义扩展名"位置只读显示，便于用户确认（功能规格 §7.3）。
    /// 类型为"自定义"时为空——那里显示用户的输入。
    /// </summary>
    public string BuiltInExtensionsText => SelectedFileType is { Id: not FileTypeId.Custom } type
        ? string.Join(' ', ExtensionSet.BuiltIn(type.Id))
        : string.Empty;

    /// <summary>
    /// "自定义扩展名"输入框的实际内容：自定义类型下是用户的草稿输入，其他类型下是该类型的预设扩展名。
    /// 只有自定义类型才接受写入，切走类型时用户的输入原样保留（FR-2.3）。
    /// </summary>
    public string ExtensionsText
    {
        get => IsCustomType ? CustomExtensionsInput : BuiltInExtensionsText;
        set
        {
            if (IsCustomType)
            {
                CustomExtensionsInput = value;
            }
        }
    }

    /// <summary>类型为"自定义"而有效扩展名集合为空时，输入框下方要给出提示（FR-2.7）。按草稿里的实时文本计算。</summary>
    public bool ShowCustomExtensionsHint
        => IsCustomType && ExtensionSet.ParseCustom(CustomExtensionsInput).Count == 0;

    partial void OnErrorMessageChanged(string value)
        => OnPropertyChanged(nameof(HasError));

    partial void OnSelectedFileTypeChanged(FileTypeOption? value)
    {
        OnPropertyChanged(nameof(IsCustomType));
        OnPropertyChanged(nameof(BuiltInExtensionsText));
        OnPropertyChanged(nameof(ExtensionsText));
        OnPropertyChanged(nameof(ShowCustomExtensionsHint));
    }

    partial void OnCustomExtensionsInputChanged(string value)
    {
        OnPropertyChanged(nameof(ExtensionsText));
        OnPropertyChanged(nameof(ShowCustomExtensionsHint));
    }

    /// <summary>"更改…"：用系统选择器选文件夹，只改草稿（FR-1.2）。</summary>
    [RelayCommand]
    private async Task BrowseAsync()
    {
        try
        {
            string? folder = await _pickers.PickFolderAsync(
                FolderInput,
                _localization[LocKeys.DialogSelectFolder]);
            if (folder is not null)
            {
                FolderInput = folder;
            }
        }
        catch (Exception exception)
        {
            ErrorMessage = _localization.Format(LocKeys.ErrorFolderPickerFailed, exception.Message);
        }
    }

    /// <summary>"确定"：校验草稿，按需要重新注册快捷键，最后一次性应用、保存（FR-1.3、FR-6.3、FR-8.9/8.10）。</summary>
    [RelayCommand]
    private void Apply()
    {
        FolderInputResult folder = FolderInputValidator.Validate(FolderInput);
        if (!folder.IsValid)
        {
            ErrorMessage = folder.Error == FolderInputError.NotAbsolute
                ? _localization[LocKeys.ErrorFolderNotAbsolute]
                : _localization.Format(LocKeys.ErrorFolderMissing, folder.Folder);
            return;
        }

        // FR-8.9：只有快捷键变化、或由禁用变启用（以及由启用变禁用需要注销）时才重新注册。
        // 注册失败不得保存新值，对话框保持打开并说明原因；服务已把旧的注册恢复回去。
        // registeredBefore 是重注册之前处理器上实际生效的注册：判定是否重注册、以及保存失败时回滚
        // 都拿它当基准（Update 失败后内存值可能已换成草稿，不能回读；启动注册失败过时 Applied 为 null，
        // 此时没有"实际生效的旧注册"可对照，退回用已保存的设置比较）。
        HotkeySettings currentHotkey = _settings.Current.Hotkey;
        HotkeySettings? registeredBefore = _hotkey.Applied;
        HotkeySettings draftHotkey = new()
        {
            Enabled = HotkeyEnabled,
            Modifiers = _draftModifiers,
            Key = _draftKey,
        };
        bool hotkeyReapplied = ShouldReapplyHotkey(registeredBefore ?? currentHotkey, draftHotkey);
        if (hotkeyReapplied)
        {
            HotkeyApplyOutcome outcome = _hotkey.TryApply(draftHotkey);
            if (outcome != HotkeyApplyOutcome.Applied)
            {
                string display = HotkeyDisplay.Format(_localization, draftHotkey);
                ErrorMessage = outcome == HotkeyApplyOutcome.Conflict
                    ? _localization.Format(LocKeys.ErrorHotkeyConflict, display)
                    : _localization.Format(LocKeys.ErrorHotkeyFailed, display);
                return;
            }
        }

        AppSettings current = _settings.Current;
        AppSettings draft = current with
        {
            Directory = folder.Folder,
            FileTypeId = SelectedFileType?.Id ?? current.FileTypeId,
            CustomExtensions = CustomExtensionsInput,
            Language = SelectedLanguage?.Value ?? current.Language,
            Hotkey = draftHotkey,
        };

        Exception? saveError = _settings.Update(_ => draft);

        // DR-4：写盘失败时内存中的设置仍是新值，界面语言照样切换；对话框保持打开并说明原因。
        _localization.ApplySetting(_settings.Current.Language);
        if (saveError is not null)
        {
            // 此后取消/关闭对话框要恢复打开前的设置（FR-6.3，规格对 DR-4 的澄清）。
            _needsRollback = true;

            // 文件里仍是旧值：把已成功的注册回滚到重注册之前实际生效的快捷键，避免注册态与持久化分叉。
            // 回滚基准用注册前的快照（没有则退回注册前的内存设置）：连续多次失败的反复重试，
            // 每次都能恢复到同一个真实的前一次注册，而不会被上一轮的草稿污染。
            if (hotkeyReapplied)
            {
                _hotkey.TryApply(registeredBefore ?? currentHotkey);
            }

            ErrorMessage = _localization.Format(LocKeys.ErrorSettingsSaveFailed, saveError.Message);
            return;
        }

        // 已保存：内存与磁盘一致，关闭对话框不再回滚。
        _needsRollback = false;
        Applied?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 取消 / 关闭对话框（FR-6.3）：若此前“确定”以保存失败结束——内存已暂用新值而磁盘仍是旧值（DR-4）——
    /// 把内存设置、界面语言与快捷键注册恢复到打开对话框前：回滚内存值并尽力写回；
    /// 写回失败时磁盘仍是打开前的旧值，忽略即可。“确定”成功后的关闭不回滚（标志已清零）。
    /// </summary>
    public void Cancel()
    {
        if (!_needsRollback)
        {
            return;
        }

        _needsRollback = false;

        // 回滚内存值并尽力写回；写回失败时磁盘仍是打开前的旧值，返回值忽略即可。
        _settings.Update(_ => _originalSettings);
        _hotkey.TryApply(_originalSettings.Hotkey);
        _localization.ApplySetting(_originalSettings.Language);
    }

    // 全局快捷键草稿（功能规格 §5.8）

    /// <summary>Windows 上渲染可录制的快捷键组；其它平台渲染外部快捷键说明面板（§5.8.4）。</summary>
    public bool IsWindows => PlatformInfo.IsWindows;

    partial void OnIsRecordingChanged(bool value)
        => OnPropertyChanged(nameof(HotkeyDisplayText));

    /// <summary>
    /// 快捷键显示区的内容：录制态显示提示，未设置显示 <c>Settings.Hotkey.NotSet</c>，
    /// 否则按 FR-8.2 的格式拼出组合。随界面语言变化（FR-7.4）。
    /// </summary>
    public string HotkeyDisplayText
    {
        get
        {
            if (IsRecording)
            {
                return _localization[LocKeys.SettingsHotkeyRecording];
            }

            if (_draftKey.Length == 0)
            {
                return _localization[LocKeys.SettingsHotkeyNotSet];
            }

            return HotkeyDisplay.Format(_localization, _draftModifiers, _draftKey);
        }
    }

    /// <summary>"录制快捷键…"：进入录制态（FR-8.3）。</summary>
    [RelayCommand]
    private void Record()
    {
        // Win 警告不在此清除：重新进入录制后按 Esc 取消，草稿里仍是含 Win 的组合，警告必须保留（FR-8.13）。
        ErrorMessage = string.Empty;
        IsRecording = true;
    }

    /// <summary>录制完成（FR-8.4）：写入草稿组合；含 Win 键时给出警告（FR-8.13）。</summary>
    public void CompleteRecording(HotkeyModifiers modifiers, string key)
    {
        _draftModifiers = modifiers;
        _draftKey = key;
        IsRecording = false;
        // 成功录到一个组合：清掉残留的旧错误（录制中的无效输入、复制片段失败都不该继续挂着）。
        ErrorMessage = string.Empty;
        ShowWinWarning = (modifiers & HotkeyModifiers.Win) != 0;
        OnPropertyChanged(nameof(HotkeyDisplayText));
    }

    /// <summary>按 Esc 取消录制（FR-8.4）：草稿保持录制前的值，只是退出录制态。</summary>
    public void CancelRecording()
    {
        IsRecording = false;
        OnPropertyChanged(nameof(HotkeyDisplayText));
    }

    /// <summary>按 Backspace / Delete 把快捷键清为"未设置"（FR-8.4）。</summary>
    public void ClearRecording()
    {
        _draftModifiers = HotkeyModifiers.None;
        _draftKey = string.Empty;
        IsRecording = false;
        ShowWinWarning = false;
        OnPropertyChanged(nameof(HotkeyDisplayText));
    }

    /// <summary>录到不满足 FR-8.1 的输入：给出提示，留在录制态（FR-8.5、P-G4）。</summary>
    public void RejectRecordingInvalid()
        => ErrorMessage = _localization[LocKeys.ErrorHotkeyInvalid];

    // 外部快捷键说明面板（功能规格 §5.8.4，Linux）

    /// <summary>面板里可复制的配置片段（FR-8.16）；不是界面文案，不随语言变化。</summary>
    public string ExternalSnippet => "randplay --open-random";

    /// <summary>复制按钮的文字：正常是"复制配置片段"，成功后短暂显示"已复制"（FR-8.16）。</summary>
    public string CopyButtonText => _copyDone
        ? _localization[LocKeys.CommonCopied]
        : _localization[LocKeys.SettingsShortcutExternalCopy];

    /// <summary>视图完成剪贴板写入后调用，让按钮短暂显示"已复制"。</summary>
    public void BeginCopyFeedback()
    {
        _copyDone = true;
        OnPropertyChanged(nameof(CopyButtonText));
    }

    /// <summary>"已复制"显示到期后由视图调用，恢复按钮文字。</summary>
    public void EndCopyFeedback()
    {
        _copyDone = false;
        OnPropertyChanged(nameof(CopyButtonText));
    }

    /// <summary>复制片段失败（FR-8.16）：不显示"已复制"，在对话框底部的错误横幅说明原因。</summary>
    public void ReportCopySnippetFailed(string reason)
        => ErrorMessage = _localization.Format(LocKeys.SettingsShortcutExternalCopyFailed, reason);

    /// <summary>
    /// 是否需要在"确定"时调用 <c>TryApply</c>（FR-8.9、FR-8.10）：启用状态一变（含禁用需要注销），
    /// 或在启用状态下快捷键变化时为真；两端都禁用而只是键变了则为假（没有注册需要重做）。
    /// </summary>
    internal static bool ShouldReapplyHotkey(HotkeySettings current, HotkeySettings draft)
    {
        if (current.Enabled != draft.Enabled)
        {
            return true;
        }

        return draft.Enabled && (current.Key != draft.Key || current.Modifiers != draft.Modifiers);
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(VersionText));
        OnPropertyChanged(nameof(HotkeyDisplayText));
        OnPropertyChanged(nameof(CopyButtonText));
    }

    public void Dispose()
    {
        _localization.LanguageChanged -= OnLanguageChanged;

        foreach (FileTypeOption option in FileTypes)
        {
            option.Dispose();
        }

        foreach (LanguageOption option in Languages)
        {
            option.Dispose();
        }
    }
}
