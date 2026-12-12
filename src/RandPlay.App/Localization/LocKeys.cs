namespace RandPlay.App.Localization;

/// <summary>
/// 代码中引用的文案键（功能规格附录 B）。用常量而不是手写字符串，拼错时编译不过；
/// 测试保证每个常量在每份文案表里都存在。XAML 里引用的键另由测试扫描核对。
/// </summary>
internal static class LocKeys
{
    public const string CommonOK = "Common.OK";
    public const string CommonYes = "Common.Yes";
    public const string CommonNo = "Common.No";
    public const string CommonClose = "Common.Close";

    // 状态栏里几段之间的分隔符（§7.1）；它也是用户可见文本，所以进文案表（FR-7.1）。
    public const string MainStatusSeparator = "Main.StatusSeparator";

    public const string DialogSelectFolder = "Dialog.SelectFolder";

    public const string SettingsFileTypeVideo = "Settings.FileType.Video";
    public const string SettingsFileTypeImage = "Settings.FileType.Image";
    public const string SettingsFileTypeCustom = "Settings.FileType.Custom";

    public const string IndexNone = "Index.None";
    public const string IndexReady = "Index.Ready";
    public const string IndexStale = "Index.Stale";
    public const string IndexCorrupt = "Index.Corrupt";
    public const string IndexBuilding = "Index.Building";
    public const string IndexCancelled = "Index.Cancelled";
    public const string IndexDone = "Index.Done";
    public const string IndexEmptyResult = "Index.EmptyResult";
    public const string IndexSkipped = "Index.Skipped";
    public const string IndexBuildFailed = "Index.BuildFailed";
    public const string IndexConfirmRebuildTitle = "Index.ConfirmRebuild.Title";
    public const string IndexConfirmRebuildMessage = "Index.ConfirmRebuild.Message";

    public const string ErrorTitle = "Error.Title";
    public const string ErrorNoFolder = "Error.NoFolder";
    public const string ErrorFolderMissing = "Error.FolderMissing";
    public const string ErrorFolderNotAbsolute = "Error.FolderNotAbsolute";
    public const string ErrorFolderPickerFailed = "Error.FolderPickerFailed";
    public const string ErrorNoExtensions = "Error.NoExtensions";
    public const string ErrorNoIndex = "Error.NoIndex";
    public const string ErrorIndexStale = "Error.IndexStale";
    public const string ErrorIndexCorrupt = "Error.IndexCorrupt";
    public const string ErrorIndexEmpty = "Error.IndexEmpty";
    public const string ErrorIndexWriteFailed = "Error.IndexWriteFailed";
    public const string ErrorSettingsSaveFailed = "Error.SettingsSaveFailed";
    public const string ErrorFilesMissing = "Error.FilesMissing";
    public const string ErrorLaunchFailed = "Error.LaunchFailed";
    public const string ErrorNoAssociation = "Error.NoAssociation";
    public const string ErrorFileMissing = "Error.FileMissing";
    public const string ErrorFolderOpenFailed = "Error.FolderOpenFailed";
    public const string ErrorUnexpectedTitle = "Error.UnexpectedTitle";
    public const string ErrorUnexpectedBody = "Error.UnexpectedBody";

    public const string SettingsLanguageAuto = "Settings.Language.Auto";
    public const string SettingsLanguageEnglish = "Settings.Language.English";
    public const string SettingsLanguageChinese = "Settings.Language.Chinese";

    public const string StatusOpened = "Status.Opened";

    public const string AboutTitle = "About.Title";
    public const string AboutText = "About.Text";
    public const string AboutVersion = "About.Version";
    public const string AboutPortable = "About.Portable";
    public const string AboutThirdParty = "About.ThirdParty";
}
