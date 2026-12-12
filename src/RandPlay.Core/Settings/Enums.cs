namespace RandPlay.Core.Settings;

/// <summary>文件类型（功能规格 FR-2.1）。</summary>
public enum FileTypeId
{
    Video,
    Image,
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
