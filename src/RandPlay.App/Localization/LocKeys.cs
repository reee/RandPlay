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
    public const string CommonCopied = "Common.Copied";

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
    public const string ErrorHotkeyInvalid = "Error.HotkeyInvalid";
    public const string ErrorHotkeyConflict = "Error.HotkeyConflict";
    public const string ErrorHotkeyFailed = "Error.HotkeyFailed";
    public const string ErrorInstanceUnresponsive = "Error.InstanceUnresponsive";
    public const string ErrorUnexpectedTitle = "Error.UnexpectedTitle";
    public const string ErrorUnexpectedBody = "Error.UnexpectedBody";

    public const string SettingsLanguageAuto = "Settings.Language.Auto";
    public const string SettingsLanguageEnglish = "Settings.Language.English";
    public const string SettingsLanguageChinese = "Settings.Language.Chinese";

    public const string SettingsVersion = "Settings.Version";

    // 快捷键录制：代码里拼出或按需切换的文案（XAML 里直接引用的键由 XamlLocalizationKeyTests 核对）。
    public const string SettingsHotkeyRecording = "Settings.Hotkey.Recording";
    public const string SettingsHotkeyNotSet = "Settings.Hotkey.NotSet";
    public const string SettingsShortcutExternalCopy = "Settings.Shortcut.External.Copy";
    public const string SettingsShortcutExternalConfigMissing = "Settings.Shortcut.External.ConfigMissing";
    public const string SettingsShortcutExternalCopyFailed = "Settings.Shortcut.External.CopyFailed";

    // 状态栏的快捷键区（§7.1、FR-8.18）：按平台与注册状态选取。
    public const string StatusHotkeyActive = "Status.HotkeyActive";
    public const string StatusHotkeyDisabled = "Status.HotkeyDisabled";
    public const string StatusHotkeyFailed = "Status.HotkeyFailed";
    public const string StatusExternalShortcut = "Status.ExternalShortcut";

    // 快捷键显示名的键（FR-8.2、§6.3）。
    public const string KeyCtrl = "Key.Ctrl";
    public const string KeyShift = "Key.Shift";
    public const string KeyAlt = "Key.Alt";
    public const string KeyWin = "Key.Win";
    public const string KeySpace = "Key.Space";
    public const string KeyReturn = "Key.Return";
    public const string KeyEscape = "Key.Escape";
    public const string KeyTab = "Key.Tab";
    public const string KeyBack = "Key.Back";
    public const string KeyDelete = "Key.Delete";
    public const string KeyInsert = "Key.Insert";
    public const string KeyHome = "Key.Home";
    public const string KeyEnd = "Key.End";
    public const string KeyPageUp = "Key.PageUp";
    public const string KeyPageDown = "Key.PageDown";
    public const string KeyUp = "Key.Up";
    public const string KeyDown = "Key.Down";
    public const string KeyLeft = "Key.Left";
    public const string KeyRight = "Key.Right";
}
