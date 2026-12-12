using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RandPlay.App.Localization;
using RandPlay.App.Services;
using RandPlay.Core;
using RandPlay.Core.Settings;

namespace RandPlay.App.ViewModels;

/// <summary>
/// 设置对话框的状态与命令（功能规格 §5.6）。所有修改只作用于草稿，"确定"时一次性应用并保存；
/// 关闭对话框等于放弃草稿。全局快捷键（功能规格 §5.8）尚未实现。
/// 只应在界面线程上使用。
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject, IDisposable
{
    private readonly SettingsService _settings;
    private readonly LocalizationService _localization;
    private readonly IFilePickers _pickers;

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

    public SettingsViewModel(SettingsService settings, LocalizationService localization, IFilePickers pickers)
    {
        _settings = settings;
        _localization = localization;
        _pickers = pickers;

        FileTypes =
        [
            new FileTypeOption(FileTypeId.Video, FileTypeKey(FileTypeId.Video), localization),
            new FileTypeOption(FileTypeId.Image, FileTypeKey(FileTypeId.Image), localization),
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
        FolderInput = current.Directory;
        SelectedFileType = FileTypes.FirstOrDefault(option => option.Id == current.FileTypeId) ?? FileTypes[0];
        CustomExtensionsInput = current.CustomExtensions;
        SelectedLanguage = Languages.FirstOrDefault(option => option.Value == current.Language) ?? Languages[0];

        // 版本号是代码里的文案，不走 {loc:LocExtension}，必须自己跟随语言切换（FR-7.4）。
        _localization.LanguageChanged += OnLanguageChanged;
    }

    /// <summary>文件类型对应的文案键（功能规格附录 B 的 `Settings.FileType.*`）。</summary>
    internal static string FileTypeKey(FileTypeId id) => id switch
    {
        FileTypeId.Image => LocKeys.SettingsFileTypeImage,
        FileTypeId.Custom => LocKeys.SettingsFileTypeCustom,
        _ => LocKeys.SettingsFileTypeVideo,
    };

    /// <summary>文件类型的三个选项（FR-2.1）。</summary>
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
    /// 内置类型（视频 / 图像）的预设扩展名，在"自定义扩展名"位置只读显示，便于用户确认（功能规格 §7.3）。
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

    private void OnLanguageChanged(object? sender, EventArgs e)
        => OnPropertyChanged(nameof(VersionText));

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

    /// <summary>"确定"：校验草稿并一次性应用、保存（FR-1.3、FR-6.3）。</summary>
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

        AppSettings current = _settings.Current;
        AppSettings draft = current with
        {
            Directory = folder.Folder,
            FileTypeId = SelectedFileType?.Id ?? current.FileTypeId,
            CustomExtensions = CustomExtensionsInput,
            Language = SelectedLanguage?.Value ?? current.Language,
        };

        Exception? saveError = _settings.Update(_ => draft);

        // DR-4：写盘失败时内存中的设置仍是新值，界面语言照样切换；对话框保持打开并说明原因。
        _localization.ApplySetting(_settings.Current.Language);
        if (saveError is not null)
        {
            ErrorMessage = _localization.Format(LocKeys.ErrorSettingsSaveFailed, saveError.Message);
            return;
        }

        Applied?.Invoke(this, EventArgs.Empty);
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
