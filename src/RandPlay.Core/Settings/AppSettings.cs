namespace RandPlay.Core.Settings;

/// <summary>全局快捷键设置（功能规格 §5.8）。</summary>
public sealed record HotkeySettings
{
    public const string DefaultKey = "R";

    public static HotkeyModifiers DefaultModifiers => HotkeyModifiers.Control | HotkeyModifiers.Shift;

    public bool Enabled { get; init; } = true;

    public HotkeyModifiers Modifiers { get; init; } = DefaultModifiers;

    /// <summary>按键名称（功能规格 §6.3）。空串表示未设置。</summary>
    public string Key { get; init; } = DefaultKey;
}

/// <summary>用户的全部设置。这是不可变对象：修改时用 <c>with</c> 生成新实例。</summary>
public sealed record AppSettings
{
    /// <summary>设置文件的格式版本（功能规格 DR-3）。只写不读，所以内存中的设置不需要带版本号。</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>要索引的文件夹（完全限定的路径）。空串表示尚未选择。</summary>
    public string Directory { get; init; } = "";

    public FileTypeId FileTypeId { get; init; } = FileTypeId.Video;

    /// <summary>用户的原始自定义输入，原样保存（功能规格 FR-2.8）。</summary>
    public string CustomExtensions { get; init; } = "";

    public LanguageId Language { get; init; } = LanguageId.Auto;

    public HotkeySettings Hotkey { get; init; } = new();

    public static AppSettings CreateDefault() => new();
}
