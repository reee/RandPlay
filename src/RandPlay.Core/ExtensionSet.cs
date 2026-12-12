using RandPlay.Core.Settings;

namespace RandPlay.Core;

/// <summary>
/// 有效扩展名集合的推导（功能规格 §5.2）。
/// 集合里的每一项都以点开头、是小写、互不重复、按序排列。
/// </summary>
public static class ExtensionSet
{
    /// <summary>视频文件的预设扩展名（FR-2.2）。</summary>
    public static IReadOnlyList<string> Video { get; } = [".avi", ".mkv", ".mov", ".mp4", ".wmv"];

    /// <summary>图像文件的预设扩展名（FR-2.2）。</summary>
    public static IReadOnlyList<string> Image { get; } = [".bmp", ".gif", ".jpeg", ".jpg", ".png"];

    // FR-2.4：以分号、逗号、空白（空格、制表符、换行）切分。
    private static readonly char[] Separators = [';', ',', ' ', '\t', '\r', '\n'];

    // FR-2.4：结果不得含路径分隔符、空白或通配符。
    private static readonly char[] ForbiddenCharacters = ['/', '\\', '*', '?'];

    /// <summary>内置类型的预设扩展名；"自定义"与未知类型没有预设，返回空集合（FR-2.2）。</summary>
    public static IReadOnlyList<string> BuiltIn(FileTypeId typeId) => typeId switch
    {
        FileTypeId.Video => Video,
        FileTypeId.Image => Image,
        _ => [],
    };

    /// <summary>由文件类型与用户的自定义输入得到有效扩展名集合（FR-2.5）。</summary>
    public static IReadOnlyList<string> Resolve(FileTypeId typeId, string? customInput)
        => typeId == FileTypeId.Custom ? ParseCustom(customInput) : BuiltIn(typeId);

    /// <summary>
    /// 解析用户的自定义输入（FR-2.4）：去掉前导 <c>*</c>，补上缺少的点；不合法的标记被丢弃。
    /// 空输入得到空集合。
    /// </summary>
    public static IReadOnlyList<string> ParseCustom(string? input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return [];
        }

        var extensions = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string token in input.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = token.TrimStart('*');
            if (candidate.Length == 0)
            {
                continue;
            }

            if (candidate[0] != '.')
            {
                candidate = "." + candidate;
            }

            if (IsWellFormed(candidate))
            {
                extensions.Add(candidate.ToLowerInvariant());
            }
        }

        return extensions.ToArray();
    }

    // “.”后跟 1 个以上字符，且不含路径分隔符、空白或通配符。
    private static bool IsWellFormed(string extension)
    {
        if (extension.Length < 2 || extension.IndexOfAny(ForbiddenCharacters) >= 0)
        {
            return false;
        }

        foreach (char character in extension)
        {
            if (char.IsWhiteSpace(character))
            {
                return false;
            }
        }

        return true;
    }
}
