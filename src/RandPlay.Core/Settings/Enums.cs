namespace RandPlay.Core.Settings;

/// <summary>文件类型（功能规格 FR-2.1）。顺序即设置对话框下拉列表的顺序。</summary>
public enum FileTypeId
{
    /// <summary>常见视频文件。沿用旧值 "video"：旧设置文件里的 "video" 即此类型（§6.1）。</summary>
    Video,

    /// <summary>所有视频文件。</summary>
    VideoAll,

    /// <summary>常见图像文件。沿用旧值 "image"：旧设置文件里的 "image" 即此类型（§6.1）。</summary>
    Image,

    /// <summary>所有图像文件。</summary>
    ImageAll,

    /// <summary>自定义扩展名。</summary>
    Custom,
}

/// <summary>界面语言设置。Auto 表示跟随系统。</summary>
public enum LanguageId
{
    Auto,
    English,
    ChineseSimplified,
}

/// <summary>快捷键的修饰键集合。</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Control = 1,
    Shift = 2,
    Alt = 4,
    Win = 8,
}
