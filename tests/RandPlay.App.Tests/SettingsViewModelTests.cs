using RandPlay.App.Localization;
using RandPlay.App.Services;
using RandPlay.App.ViewModels;
using RandPlay.Core.Settings;
using RandPlay.Tests;
using Xunit;

namespace RandPlay.App.Tests;

// 同样读写进程内唯一的 LocalizationService。
[Collection("Localization")]
public sealed class SettingsViewModelTests : IDisposable
{
    private readonly TestDirectory _directory = TestDirectory.Create();

    public void Dispose() => _directory.Dispose();

    // 草稿的初始值（FR-6.3）

    [Fact]
    public void Constructor_ShowsTheSavedSettingsAsDraft()
    {
        SettingsService settings = CreateSettings(new AppSettings
        {
            Directory = _directory.Root,
            FileTypeId = FileTypeId.Image,
            CustomExtensions = "mkv; MP4",
            Language = LanguageId.ChineseSimplified,
        });

        using SettingsViewModel viewModel = CreateViewModel(settings);

        Assert.Equal(_directory.Root, viewModel.FolderInput);
        Assert.Equal(FileTypeId.Image, viewModel.SelectedFileType?.Id);
        Assert.Equal("mkv; MP4", viewModel.CustomExtensionsInput);
        Assert.Equal(LanguageId.ChineseSimplified, viewModel.SelectedLanguage?.Value);
        Assert.False(viewModel.HasError);
        Assert.Equal(
            new[] { LanguageId.Auto, LanguageId.English, LanguageId.ChineseSimplified },
            viewModel.Languages.Select(option => option.Value));
        Assert.Equal(
            new[] { FileTypeId.Video, FileTypeId.Image, FileTypeId.Custom },
            viewModel.FileTypes.Select(option => option.Id));
    }

    // "更改…"只改草稿（FR-1.2）

    [Fact]
    public async Task Browse_WhenAFolderIsPicked_OnlyChangesTheDraft()
    {
        string folder = _directory.CreateFolder("videos");
        SettingsService settings = CreateSettings(new AppSettings { Directory = _directory.Root });
        using SettingsViewModel viewModel = CreateViewModel(settings, pickedFolder: folder);

        await viewModel.BrowseCommand.ExecuteAsync(null);

        Assert.Equal(folder, viewModel.FolderInput);
        Assert.Equal(_directory.Root, settings.Current.Directory);
    }

    [Fact]
    public async Task Browse_WhenCancelled_KeepsTheDraft()
    {
        SettingsService settings = CreateSettings(new AppSettings { Directory = _directory.Root });
        using SettingsViewModel viewModel = CreateViewModel(settings);

        await viewModel.BrowseCommand.ExecuteAsync(null);

        Assert.Equal(_directory.Root, viewModel.FolderInput);
        Assert.False(viewModel.HasError);
    }

    [Fact]
    public async Task Browse_WhenThePickerFails_ShowsTheReason_AndKeepsTheDraft()
    {
        SettingsService settings = CreateSettings(new AppSettings { Directory = _directory.Root });
        using SettingsViewModel viewModel = CreateViewModel(
            settings,
            pickerError: new InvalidOperationException("boom"));

        await viewModel.BrowseCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasError);
        Assert.Equal(
            LocalizationService.Instance.Format(LocKeys.ErrorFolderPickerFailed, "boom"),
            viewModel.ErrorMessage);
        Assert.Equal(_directory.Root, settings.Current.Directory);
    }

    // 确定：一次性应用并保存（FR-6.3）

    [Fact]
    public void Apply_SavesEveryDraftFieldAtOnce()
    {
        LocalizationService localization = LocalizationService.Instance;
        string original = localization.CurrentLanguage;
        try
        {
            localization.ChangeLanguage(LanguageIds.DefaultCode);
            string folder = _directory.CreateFolder("videos");
            SettingsService settings = CreateSettings();
            using SettingsViewModel viewModel = CreateViewModel(settings);
            int applied = 0;
            viewModel.Applied += (_, _) => applied++;

            viewModel.FolderInput = folder;
            viewModel.SelectedFileType = viewModel.FileTypes[2];
            viewModel.CustomExtensionsInput = "*.mkv; mp4";
            viewModel.SelectedLanguage = viewModel.Languages[2];
            viewModel.ApplyCommand.Execute(null);

            Assert.Equal(1, applied);
            Assert.False(viewModel.HasError);
            Assert.Equal(folder, settings.Current.Directory);
            Assert.Equal(FileTypeId.Custom, settings.Current.FileTypeId);
            // FR-2.8：用户的原始输入原样保存。
            Assert.Equal("*.mkv; mp4", settings.Current.CustomExtensions);
            Assert.Equal(LanguageId.ChineseSimplified, settings.Current.Language);
            Assert.Equal(LanguageId.ChineseSimplified.ToCode(), localization.CurrentLanguage);

            var reloaded = new SettingsService(settings.FilePath);
            reloaded.Load();
            Assert.Equal(folder, reloaded.Current.Directory);
            Assert.Equal(FileTypeId.Custom, reloaded.Current.FileTypeId);
            Assert.Equal("*.mkv; mp4", reloaded.Current.CustomExtensions);
            Assert.Equal(LanguageId.ChineseSimplified, reloaded.Current.Language);
        }
        finally
        {
            localization.ChangeLanguage(original);
        }
    }

    // FR-1.3：空字符串合法，表示未选择文件夹。
    [Fact]
    public void Apply_WithAnEmptyFolder_ClearsTheFolder()
    {
        SettingsService settings = CreateSettings(new AppSettings { Directory = _directory.Root });
        using SettingsViewModel viewModel = CreateViewModel(settings);

        viewModel.FolderInput = "  ";
        viewModel.ApplyCommand.Execute(null);

        Assert.Equal(string.Empty, settings.Current.Directory);
    }

    [Fact]
    public void Apply_WithARelativeFolder_ShowsAnError_AndSavesNothing()
    {
        SettingsService settings = CreateSettings(new AppSettings { Directory = _directory.Root });
        using SettingsViewModel viewModel = CreateViewModel(settings);
        int applied = 0;
        viewModel.Applied += (_, _) => applied++;

        viewModel.FolderInput = "videos";
        viewModel.ApplyCommand.Execute(null);

        Assert.Equal(0, applied);
        Assert.Equal(LocalizationService.Instance[LocKeys.ErrorFolderNotAbsolute], viewModel.ErrorMessage);
        Assert.Equal(_directory.Root, settings.Current.Directory);
    }

    [Fact]
    public void Apply_WithAMissingFolder_ShowsAnErrorWithThePath()
    {
        SettingsService settings = CreateSettings();
        using SettingsViewModel viewModel = CreateViewModel(settings);
        string missing = Path.Combine(_directory.Root, "missing");
        int applied = 0;
        viewModel.Applied += (_, _) => applied++;

        viewModel.FolderInput = missing;
        viewModel.ApplyCommand.Execute(null);

        Assert.Equal(0, applied);
        Assert.Equal(
            LocalizationService.Instance.Format(LocKeys.ErrorFolderMissing, missing),
            viewModel.ErrorMessage);
        Assert.Equal(string.Empty, settings.Current.Directory);
    }

    // FR-7.3：选择"跟随系统"时保存的是设置值本身，具体语言到应用时再解析。
    [Fact]
    public void Apply_WithFollowSystem_SavesTheSettingValue()
    {
        LocalizationService localization = LocalizationService.Instance;
        string original = localization.CurrentLanguage;
        try
        {
            localization.ChangeLanguage(LanguageIds.DefaultCode);
            SettingsService settings = CreateSettings(new AppSettings { Language = LanguageId.English });
            using SettingsViewModel viewModel = CreateViewModel(settings);
            viewModel.SelectedLanguage = viewModel.Languages[0];

            viewModel.ApplyCommand.Execute(null);

            Assert.Equal(LanguageId.Auto, settings.Current.Language);
        }
        finally
        {
            localization.ChangeLanguage(original);
        }
    }

    // DR-4：写盘失败时内存中仍是新值，界面语言照样切换；对话框保持打开并说明原因。
    [Fact]
    public void Apply_WhenSavingFails_StillSwitchesTheLanguage_ButKeepsTheDialogOpen()
    {
        if (!DirectoryPermissions.IsSupported)
        {
            return;
        }

        LocalizationService localization = LocalizationService.Instance;
        string original = localization.CurrentLanguage;
        try
        {
            localization.ChangeLanguage(LanguageIds.DefaultCode);
            SettingsService settings = CreateSettings();
            using SettingsViewModel viewModel = CreateViewModel(settings);
            viewModel.SelectedLanguage = viewModel.Languages[2];
            int applied = 0;
            viewModel.Applied += (_, _) => applied++;
            using IDisposable unlock = DirectoryPermissions.DenyCreatingFiles(_directory.Root);

            viewModel.ApplyCommand.Execute(null);

            Assert.Equal(0, applied);
            Assert.Equal(LanguageId.ChineseSimplified, settings.Current.Language);
            Assert.Equal(LanguageId.ChineseSimplified.ToCode(), localization.CurrentLanguage);
            Assert.True(viewModel.HasError);
            Assert.StartsWith(
                localization[LocKeys.ErrorSettingsSaveFailed].Split('{')[0],
                viewModel.ErrorMessage);
        }
        finally
        {
            localization.ChangeLanguage(original);
        }
    }

    // FR-2.3、FR-2.7：只有"自定义"类型可以编辑；有效集合为空时显示提示。
    [Fact]
    public void CustomTypeWithoutUsableExtensions_ShowsTheHint_UntilOneIsTyped()
    {
        SettingsService settings = CreateSettings(new AppSettings { FileTypeId = FileTypeId.Custom });
        using SettingsViewModel viewModel = CreateViewModel(settings);

        Assert.True(viewModel.IsCustomType);
        Assert.True(viewModel.ShowCustomExtensionsHint);

        viewModel.CustomExtensionsInput = "mp4";

        Assert.False(viewModel.ShowCustomExtensionsHint);
    }

    [Fact]
    public void OtherTypes_NeverShowTheHint()
    {
        SettingsService settings = CreateSettings();
        using SettingsViewModel viewModel = CreateViewModel(settings);

        Assert.False(viewModel.IsCustomType);
        Assert.False(viewModel.ShowCustomExtensionsHint);

        viewModel.SelectedFileType = viewModel.FileTypes[2];
        Assert.True(viewModel.IsCustomType);
        Assert.True(viewModel.ShowCustomExtensionsHint);
    }

    // 用完要 Dispose，否则选项会一直挂在语言服务的通知上。
    [Fact]
    public void Dispose_StopsFollowingLanguageChanges()
    {
        LocalizationService localization = LocalizationService.Instance;
        string original = localization.CurrentLanguage;
        try
        {
            localization.ChangeLanguage(LanguageIds.DefaultCode);
            var viewModel = CreateViewModel(CreateSettings());
            Assert.Equal(localization[LocKeys.SettingsLanguageAuto], viewModel.Languages[0].Name);
            viewModel.Dispose();

            localization.ChangeLanguage(LanguageId.ChineseSimplified.ToCode());

            Assert.NotEqual(localization[LocKeys.SettingsLanguageAuto], viewModel.Languages[0].Name);
        }
        finally
        {
            localization.ChangeLanguage(original);
        }
    }

    private SettingsViewModel CreateViewModel(
        SettingsService settings,
        string? pickedFolder = null,
        Exception? pickerError = null)
        => new(settings, LocalizationService.Instance, new RecordingPickers(pickedFolder, pickerError));

    private SettingsService CreateSettings(AppSettings? initial = null)
    {
        var settings = new SettingsService(_directory.File("settings.json"));
        settings.Load();
        if (initial is not null)
        {
            settings.Update(_ => initial);
        }

        return settings;
    }

    private sealed class RecordingPickers(string? result, Exception? error) : IFilePickers
    {
        public Task<string?> PickFolderAsync(string? startDirectory, string title)
            => error is null ? Task.FromResult(result) : Task.FromException<string?>(error);
    }
}
