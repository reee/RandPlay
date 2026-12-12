namespace RandPlay.Core.Settings;

/// <summary>
/// 设置中的语言与 <c>settings.json</c>、文案文件所用的语言代码之间唯一的映射。
/// 新增一门语言时只需在这里登记代码，并放入同名的文案文件（功能规格 FR-7.7）。
/// </summary>
public static class LanguageIds
{
    /// <summary>"跟随系统"的代码，不是一门具体语言。</summary>
    public const string AutoCode = "auto";

    /// <summary>找不到对应文案表或代码未知时使用的语言。</summary>
    public const string DefaultCode = "en";

    public static string ToCode(this LanguageId language) => language switch
    {
        LanguageId.English => DefaultCode,
        LanguageId.ChineseSimplified => "zh-CN",
        _ => AutoCode,
    };

    /// <summary>语言代码对应的设置值。代码不是一门具体语言（auto 或未登记的代码）时返回 <c>null</c>。</summary>
    public static LanguageId? FromCode(string? code)
    {
        foreach (LanguageId language in Enum.GetValues<LanguageId>())
        {
            if (language != LanguageId.Auto && string.Equals(language.ToCode(), code, StringComparison.OrdinalIgnoreCase))
            {
                return language;
            }
        }

        return null;
    }
}
