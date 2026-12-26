using RandPlay.App.Localization;
using RandPlay.App.Services;
using RandPlay.App.ViewModels;
using RandPlay.Core;
using RandPlay.Core.Settings;
using RandPlay.Platform.Hotkeys;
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
            new[] { FileTypeId.Video, FileTypeId.VideoAll, FileTypeId.Image, FileTypeId.ImageAll, FileTypeId.Custom },
            viewModel.FileTypes.Select(option => option.Id));
    }

    // 对话框底部显示版本号（§7.3）

    [Fact]
    public void VersionText_ContainsTheProjectVersion()
    {
        using SettingsViewModel viewModel = CreateViewModel(CreateSettings());

        Assert.Contains(AppInfo.Version, viewModel.VersionText);
    }

    // FR-7.4：版本号不走 XAML 的 LocExtension，切换语言后必须自己重新触发。
    [Fact]
    public void VersionText_UpdatesWhenTheLanguageChanges()
    {
        LocalizationService localization = LocalizationService.Instance;
        string original = localization.CurrentLanguage;
        try
        {
            localization.ChangeLanguage(LanguageIds.DefaultCode);
            using SettingsViewModel viewModel = CreateViewModel(CreateSettings());
            string before = viewModel.VersionText;

            localization.ChangeLanguage(LanguageId.ChineseSimplified.ToCode());

            Assert.NotEqual(before, viewModel.VersionText);
            Assert.Contains(AppInfo.Version, viewModel.VersionText);
        }
        finally
        {
            localization.ChangeLanguage(original);
        }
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
            viewModel.SelectedFileType = viewModel.FileTypes[4];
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

        viewModel.SelectedFileType = viewModel.FileTypes[4];
        Assert.True(viewModel.IsCustomType);
        Assert.True(viewModel.ShowCustomExtensionsHint);
    }

    // FR-2.2 / FR-2.3：四组预设扩展名的显示串（空格分隔、按有效集合顺序）。
    // 期望值是照抄规格的字面量：不从 ExtensionSet 推导，否则测试只是在用实现验证实现。
    private const string CommonVideoExtensions = ".3gp .avi .flv .m2ts .m4v .mkv .mov .mp4 .mpeg .mpg .mts .ogv .rmvb .ts .vob .webm .wmv";
    private const string AllVideoExtensions = ".3g2 .3gp .3gpp .3gpp2 .amv .asf .avi .avm .avs .bik .bk2 .divx .dv .dvb .f4v .fli .flv .fvt .fxm .gvi .gxf .h264 .h265 .hevc .ivf .m1v .m2p .m2t .m2ts .m2v .m4s .m4u .m4v .mj2 .mjp2 .mk3d .mkv .mov .movie .mp4 .mpe .mpeg .mpg .mpg4 .mpv .mts .mxf .mxu .nut .ogm .ogv .ogx .qt .rm .rmvb .roq .smk .smov .smpg .tod .ts .vob .webm .wmv .wtv .xvid .y4m";
    private const string CommonImageExtensions = ".avif .bmp .gif .heic .heif .ico .jfif .jpeg .jpg .png .svg .tif .tiff .webp";
    private const string AllImageExtensions = ".3fr .ai .apng .arw .avif .bmp .cr2 .cr3 .cur .dds .dib .dng .dpx .emf .eps .erf .exr .fits .gif .hdr .heic .heif .ico .j2k .jfif .jp2 .jpe .jpeg .jpg .jxl .jxr .kdc .ktx .ktx2 .mrw .nef .nrw .orf .pbm .pcx .pef .pgm .png .pnm .ppm .psd .qoi .raf .ras .raw .rw2 .sgi .srw .svg .tga .tif .tiff .wbmp .webp .wmf .x3f .xbm .xpm";

    // FR-2.3、§7.3：内置类型在"自定义扩展名"位置只读显示预设扩展名；"自定义"时该位置为空。
    [Fact]
    public void BuiltInTypes_ShowTheirPresetExtensions()
    {
        SettingsService settings = CreateSettings(new AppSettings { FileTypeId = FileTypeId.Video });
        using SettingsViewModel viewModel = CreateViewModel(settings);

        Assert.Equal(CommonVideoExtensions, viewModel.BuiltInExtensionsText);

        viewModel.SelectedFileType = viewModel.FileTypes.Single(option => option.Id == FileTypeId.VideoAll);
        Assert.Equal(AllVideoExtensions, viewModel.BuiltInExtensionsText);

        viewModel.SelectedFileType = viewModel.FileTypes.Single(option => option.Id == FileTypeId.Image);
        Assert.Equal(CommonImageExtensions, viewModel.BuiltInExtensionsText);

        viewModel.SelectedFileType = viewModel.FileTypes.Single(option => option.Id == FileTypeId.ImageAll);
        Assert.Equal(AllImageExtensions, viewModel.BuiltInExtensionsText);

        viewModel.SelectedFileType = viewModel.FileTypes.Single(option => option.Id == FileTypeId.Custom);
        Assert.Equal(string.Empty, viewModel.BuiltInExtensionsText);
    }

    // FR-2.3：输入框在自定义类型下可编辑并保留草稿；内置类型下只显示预设，忽略写入。
    [Fact]
    public void ExtensionsText_FollowsTheSelectedType()
    {
        SettingsService settings = CreateSettings(new AppSettings { FileTypeId = FileTypeId.Video });
        using SettingsViewModel viewModel = CreateViewModel(settings);

        Assert.Equal(CommonVideoExtensions, viewModel.ExtensionsText);

        viewModel.SelectedFileType = viewModel.FileTypes.Single(option => option.Id == FileTypeId.Custom);
        viewModel.ExtensionsText = "mkv; mp4";
        Assert.Equal("mkv; mp4", viewModel.CustomExtensionsInput);

        viewModel.SelectedFileType = viewModel.FileTypes.Single(option => option.Id == FileTypeId.Image);
        Assert.Equal(CommonImageExtensions, viewModel.ExtensionsText);

        viewModel.ExtensionsText = "ignored";
        Assert.Equal("mkv; mp4", viewModel.CustomExtensionsInput);
    }

    [Fact]
    public void BuiltInExtensionsText_RaisesChangeNotification_WhenTheTypeChanges()
    {
        using SettingsViewModel viewModel = CreateViewModel(CreateSettings());
        var changed = new List<string?>();
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        viewModel.SelectedFileType = viewModel.FileTypes.Single(option => option.Id == FileTypeId.Image);

        Assert.Contains(nameof(SettingsViewModel.BuiltInExtensionsText), changed);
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
        => new(
            settings,
            LocalizationService.Instance,
            new RecordingPickers(pickedFolder, pickerError),
            new HotkeyService(new FakeHotkeyHandler()));

    // 需要驱动注册结果（冲突 / 失败）时用这条：同时返回服务与假处理器。
    private (SettingsViewModel ViewModel, HotkeyService Hotkey, FakeHotkeyHandler Handler) CreateWithHotkey(
        SettingsService settings)
    {
        var handler = new FakeHotkeyHandler();
        var hotkey = new HotkeyService(handler);
        return (new SettingsViewModel(
            settings,
            LocalizationService.Instance,
            new RecordingPickers(),
            hotkey), hotkey, handler);
    }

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

    // FR-8.9：是否需要在确定时重新注册快捷键（纯判定）。
    [Theory]
    [InlineData(true, true, "R", "R", false)]   // 都没变：不重注册
    [InlineData(true, true, "R", "J", true)]    // 启用下键变化：重注册
    [InlineData(false, true, "R", "R", true)]   // 由禁用变启用：重注册
    [InlineData(true, false, "R", "R", true)]   // 由启用变禁用：需注销
    [InlineData(false, false, "R", "J", false)] // 都禁用、只是键变：没有注册要重做
    public void ShouldReapplyHotkey_MatchesTheRule(
        bool currentEnabled,
        bool draftEnabled,
        string currentKey,
        string draftKey,
        bool expected)
    {
        var current = new HotkeySettings { Enabled = currentEnabled, Key = currentKey };
        var draft = new HotkeySettings { Enabled = draftEnabled, Key = draftKey };

        Assert.Equal(expected, SettingsViewModel.ShouldReapplyHotkey(current, draft));
    }

    // FR-8.9：注册被占用时不得保存新值，对话框保持打开并提示。
    [Fact]
    public void Apply_WhenHotkeyRegistrationConflicts_KeepsTheDialogOpen_AndSavesNothing()
    {
        LocalizationService localization = LocalizationService.Instance;
        string original = localization.CurrentLanguage;
        try
        {
            localization.ChangeLanguage(LanguageIds.DefaultCode);
            string folder = _directory.CreateFolder("videos");
            SettingsService settings = CreateSettings(new AppSettings { Directory = folder });
            (SettingsViewModel viewModel, HotkeyService hotkey, FakeHotkeyHandler handler) = CreateWithHotkey(settings);
            // 先注册当前默认组合（Ctrl+Shift+R），使其处于 Active。
            hotkey.TryApply(settings.Current.Hotkey);
            handler.NextRegisterResult = HotkeyRegisterResult.Conflict;

            int applied = 0;
            viewModel.Applied += (_, _) => applied++;
            // 录到新的普通键 J（修饰键沿用默认）。
            viewModel.CompleteRecording(HotkeyModifiers.Control | HotkeyModifiers.Shift, "J");

            viewModel.ApplyCommand.Execute(null);

            Assert.Equal(0, applied);
            Assert.True(viewModel.HasError);
            Assert.Contains(
                localization[LocKeys.ErrorHotkeyConflict].Split('{')[0],
                viewModel.ErrorMessage);
            // 新值没有落盘：磁盘上仍是 R。
            Assert.Equal("R", settings.Current.Hotkey.Key);
        }
        finally
        {
            localization.ChangeLanguage(original);
        }
    }

    // FR-8.10：禁用快捷键时注销并落盘。
    [Fact]
    public void Apply_DisablingTheHotkey_UnregistersIt_AndSavesTheChange()
    {
        string folder = _directory.CreateFolder("videos");
        SettingsService settings = CreateSettings(new AppSettings { Directory = folder });
        (SettingsViewModel viewModel, HotkeyService hotkey, FakeHotkeyHandler handler) = CreateWithHotkey(settings);
        hotkey.TryApply(settings.Current.Hotkey);

        viewModel.HotkeyEnabled = false;
        viewModel.ApplyCommand.Execute(null);

        Assert.True(handler.UnregisteredCalled);
        Assert.Equal(HotkeyStatus.Disabled, hotkey.Status);
        Assert.False(settings.Current.Hotkey.Enabled);
    }

    // FR-8.9 / DR-4：注册成功但写盘失败时，注册回滚到保存前的快捷键，注册态不得与磁盘文件分叉。
    [Fact]
    public void Apply_WhenSavingFails_RollsBackTheHotkeyRegistration()
    {
        if (!DirectoryPermissions.IsSupported)
        {
            return;
        }

        string folder = _directory.CreateFolder("videos");
        SettingsService settings = CreateSettings(new AppSettings { Directory = folder });
        (SettingsViewModel viewModel, HotkeyService hotkey, FakeHotkeyHandler handler) = CreateWithHotkey(settings);
        // 启动路径那样先注册默认组合（Ctrl+Shift+R）。
        hotkey.TryApply(settings.Current.Hotkey);
        Assert.Equal("R", handler.RegisteredKey);

        // 录到新的组合 J：注册会成功，但写盘失败。
        viewModel.CompleteRecording(HotkeyModifiers.Control | HotkeyModifiers.Shift, "J");
        using IDisposable unlock = DirectoryPermissions.DenyCreatingFiles(_directory.Root);

        viewModel.ApplyCommand.Execute(null);

        Assert.True(viewModel.HasError);
        // 注册已回滚到旧组合 J→R，与磁盘上的值一致（内存值可能已被 Update 换成草稿，快照才是基准）。
        Assert.Equal("R", handler.RegisteredKey);
        Assert.Equal(HotkeyStatus.Active, hotkey.Status);

        var reloaded = new SettingsService(settings.FilePath);
        reloaded.Load();
        Assert.Equal("R", reloaded.Current.Hotkey.Key);
    }

    // AUD-02 回归：保存失败的回滚以"实际生效的注册"（HotkeyService.Applied）为基准。反复失败都回到 R；
    // 权限恢复后、快捷键草稿未动的第二次"确定"必须把草稿组合注册上去并落盘，注册态与文件保持一致。
    [Fact]
    public void Apply_AfterAFailedSave_RetriedApplyWithoutTouchingTheHotkey_RegistersAndSavesTheDraft()
    {
        if (!DirectoryPermissions.IsSupported)
        {
            Assert.Skip("当前环境无法制造无权限目录。");
        }

        string folder = _directory.CreateFolder("videos");
        SettingsService settings = CreateSettings(new AppSettings { Directory = folder });
        (SettingsViewModel viewModel, HotkeyService hotkey, FakeHotkeyHandler handler) = CreateWithHotkey(settings);
        // 启动路径那样先注册默认组合（Ctrl+Shift+R）。
        hotkey.TryApply(settings.Current.Hotkey);
        Assert.Equal("R", handler.RegisteredKey);

        // 录到新的组合 J，第一次确定：注册成功、写盘失败，回滚回 R。
        viewModel.CompleteRecording(HotkeyModifiers.Control | HotkeyModifiers.Shift, "J");
        IDisposable unlock = DirectoryPermissions.DenyCreatingFiles(_directory.Root);
        try
        {
            viewModel.ApplyCommand.Execute(null);
            Assert.True(viewModel.HasError);
            Assert.Equal("R", handler.RegisteredKey);
            Assert.Equal(HotkeyStatus.Active, hotkey.Status);

            // 再失败一次：仍回滚到同一个真实的前一次注册 R，不被上一轮的草稿污染。
            viewModel.ApplyCommand.Execute(null);
            Assert.True(viewModel.HasError);
            Assert.Equal("R", handler.RegisteredKey);
        }
        finally
        {
            unlock.Dispose();
        }

        // 权限恢复、快捷键草稿不动地重新确定：旧口径会以为"内存设置已经是 J、无需重注册"，
        // 保存成功但处理器还挂在 R 上；现在必须凭 Applied 判定并注册 J。
        // （保存成功后对话框随即关闭，"确定"成功不清错误横幅是既有语义，这里以 Applied 事件判定成功。）
        int applied = 0;
        viewModel.Applied += (_, _) => applied++;
        viewModel.ApplyCommand.Execute(null);

        Assert.Equal(1, applied);
        Assert.Equal("J", handler.RegisteredKey);
        Assert.Equal("J", settings.Current.Hotkey.Key);

        var reloaded = new SettingsService(settings.FilePath);
        reloaded.Load();
        Assert.Equal("J", reloaded.Current.Hotkey.Key);
    }

    // FR-6.3（规格对 DR-4 的澄清）：保存失败后内存暂用新值；此后取消对话框必须把文件夹、类型、
    // 扩展名、语言与快捷键全部恢复到打开对话框前的值，语言事件也要生效，磁盘上仍是旧值。
    [Fact]
    public void Cancel_AfterAFailedSave_RestoresEverySetting()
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
            string originalFolder = _directory.CreateFolder("videos");
            SettingsService settings = CreateSettings(new AppSettings
            {
                Directory = originalFolder,
                FileTypeId = FileTypeId.Custom,
                CustomExtensions = "mp4",
                Language = LanguageId.English,
            });
            (SettingsViewModel viewModel, HotkeyService hotkey, FakeHotkeyHandler handler) = CreateWithHotkey(settings);
            // 启动路径那样先注册默认组合（Ctrl+Shift+R）。
            hotkey.TryApply(settings.Current.Hotkey);
            Assert.Equal("R", handler.RegisteredKey);

            string newFolder = _directory.CreateFolder("photos");
            int applied = 0;
            viewModel.Applied += (_, _) => applied++;
            viewModel.FolderInput = newFolder;
            viewModel.SelectedFileType = viewModel.FileTypes.Single(option => option.Id == FileTypeId.Video);
            viewModel.CustomExtensionsInput = "mkv";
            viewModel.SelectedLanguage = viewModel.Languages[2];
            viewModel.CompleteRecording(HotkeyModifiers.Control | HotkeyModifiers.Shift, "J");
            using IDisposable unlock = DirectoryPermissions.DenyCreatingFiles(_directory.Root);

            viewModel.ApplyCommand.Execute(null);

            // 保存失败：对话框保持打开，内存里已是新值。
            Assert.Equal(0, applied);
            Assert.True(viewModel.HasError);
            Assert.Equal(newFolder, settings.Current.Directory);
            Assert.Equal(LanguageId.ChineseSimplified.ToCode(), localization.CurrentLanguage);

            int languageChangesDuringCancel = 0;
            localization.LanguageChanged += (_, _) => languageChangesDuringCancel++;
            viewModel.Cancel();

            // 内存与注册都恢复到打开对话框前的值，语言事件随之生效。
            Assert.Equal(originalFolder, settings.Current.Directory);
            Assert.Equal(FileTypeId.Custom, settings.Current.FileTypeId);
            Assert.Equal("mp4", settings.Current.CustomExtensions);
            Assert.Equal(LanguageId.English, settings.Current.Language);
            Assert.Equal("R", settings.Current.Hotkey.Key);
            Assert.Equal("R", handler.RegisteredKey);
            Assert.True(languageChangesDuringCancel >= 1);
            Assert.Equal(LanguageId.English.ToCode(), localization.CurrentLanguage);

            // 磁盘上一直是旧值。
            var reloaded = new SettingsService(settings.FilePath);
            reloaded.Load();
            Assert.Equal(originalFolder, reloaded.Current.Directory);
            Assert.Equal(FileTypeId.Custom, reloaded.Current.FileTypeId);
            Assert.Equal("mp4", reloaded.Current.CustomExtensions);
            Assert.Equal(LanguageId.English, reloaded.Current.Language);
        }
        finally
        {
            localization.ChangeLanguage(original);
        }
    }

    // FR-8.16：复制片段失败时不显示"已复制"，改由错误横幅给出原因（视图只在剪贴板写入失败后调用）。
    [Fact]
    public void CopySnippetFailure_ReportsTheReasonInTheErrorBanner()
    {
        using SettingsViewModel viewModel = CreateViewModel(CreateSettings());

        viewModel.ReportCopySnippetFailed("boom");

        Assert.True(viewModel.HasError);
        Assert.Equal(
            LocalizationService.Instance.Format(LocKeys.SettingsShortcutExternalCopyFailed, "boom"),
            viewModel.ErrorMessage);
        Assert.NotEqual(LocalizationService.Instance[LocKeys.CommonCopied], viewModel.CopyButtonText);
    }

    // AUD-12：成功录到一个组合要清掉残留的错误——录制中的无效输入、此前的复制失败都不该继续挂着。
    [Fact]
    public void CompleteRecording_ClearsStaleErrorMessages()
    {
        using SettingsViewModel viewModel = CreateViewModel(CreateSettings());

        viewModel.RejectRecordingInvalid();
        Assert.True(viewModel.HasError);
        Assert.Equal(LocalizationService.Instance[LocKeys.ErrorHotkeyInvalid], viewModel.ErrorMessage);

        viewModel.CompleteRecording(HotkeyModifiers.Control, "J");
        Assert.False(viewModel.HasError);

        viewModel.ReportCopySnippetFailed("boom");
        Assert.True(viewModel.HasError);

        viewModel.CompleteRecording(HotkeyModifiers.Control, "K");
        Assert.False(viewModel.HasError);
    }

    // AUD-12、FR-8.13：重新进入录制不清警告；按 Esc 取消后草稿仍含 Win，警告必须还在。
    [Fact]
    public void WinWarning_PersistsWhenRecordingIsCancelled_AfterWinCombo()
    {
        using SettingsViewModel viewModel = CreateViewModel(CreateSettings());

        viewModel.RecordCommand.Execute(null);
        viewModel.CompleteRecording(HotkeyModifiers.Win | HotkeyModifiers.Control, "J");
        Assert.True(viewModel.ShowWinWarning);

        viewModel.RecordCommand.Execute(null);
        Assert.True(viewModel.ShowWinWarning);
        viewModel.CancelRecording();

        Assert.False(viewModel.IsRecording);
        Assert.True(viewModel.ShowWinWarning);
    }

    // AUD-12：录到不含 Win 的组合，警告为假。
    [Fact]
    public void CompleteRecording_WithoutWin_HidesTheWarning()
    {
        using SettingsViewModel viewModel = CreateViewModel(CreateSettings());

        viewModel.RecordCommand.Execute(null);
        viewModel.CompleteRecording(HotkeyModifiers.Control | HotkeyModifiers.Alt, "K");

        Assert.False(viewModel.ShowWinWarning);
    }

    private sealed class RecordingPickers(string? result = null, Exception? error = null) : IFilePickers
    {
        public Task<string?> PickFolderAsync(string? startDirectory, string title)
            => error is null ? Task.FromResult(result) : Task.FromException<string?>(error);
    }

    private sealed class FakeHotkeyHandler : IGlobalHotkeyHandler
    {
        public string? RegisteredKey { get; private set; }

        public HotkeyRegisterResult? NextRegisterResult { get; set; }

        public bool UnregisteredCalled { get; private set; }

        public event EventHandler? Triggered
        {
            add { }
            remove { }
        }

        public HotkeyRegisterResult TryRegister(HotkeySettings hotkey)
        {
            RegisteredKey = null;
            HotkeyRegisterResult result = NextRegisterResult ?? HotkeyRegisterResult.Success;
            NextRegisterResult = null;
            if (result == HotkeyRegisterResult.Success)
            {
                RegisteredKey = hotkey.Key;
            }

            return result;
        }

        public void Unregister()
        {
            RegisteredKey = null;
            UnregisteredCalled = true;
        }

        public void Dispose()
        {
        }
    }
}
