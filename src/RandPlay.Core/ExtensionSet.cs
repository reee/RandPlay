using RandPlay.Core.Settings;

namespace RandPlay.Core;

/// <summary>
/// 有效扩展名集合的推导（功能规格 §5.2）。
/// 集合里的每一项都以点开头、是小写、互不重复、按序排列。
/// </summary>
public static class ExtensionSet
{
    /// <summary>常见视频文件的预设扩展名（FR-2.2）。</summary>
    public static IReadOnlyList<string> CommonVideo { get; } = [".3gp", ".avi", ".flv", ".m2ts", ".m4v", ".mkv", ".mov", ".mp4", ".mpeg", ".mpg", ".mts", ".ogv", ".rmvb", ".ts", ".vob", ".webm", ".wmv"];

    /// <summary>所有视频文件的预设扩展名（FR-2.2）。</summary>
    public static IReadOnlyList<string> AllVideo { get; } = [".3g2", ".3gp", ".3gpp", ".3gpp2", ".amv", ".asf", ".avi", ".avm", ".avs", ".bik", ".bk2", ".divx", ".dv", ".dvb", ".f4v", ".fli", ".flv", ".fvt", ".fxm", ".gvi", ".gxf", ".h264", ".h265", ".hevc", ".ivf", ".m1v", ".m2p", ".m2t", ".m2ts", ".m2v", ".m4s", ".m4u", ".m4v", ".mj2", ".mjp2", ".mk3d", ".mkv", ".mov", ".movie", ".mp4", ".mpe", ".mpeg", ".mpg", ".mpg4", ".mpv", ".mts", ".mxf", ".mxu", ".nut", ".ogm", ".ogv", ".ogx", ".qt", ".rm", ".rmvb", ".roq", ".smk", ".smov", ".smpg", ".tod", ".ts", ".vob", ".webm", ".wmv", ".wtv", ".xvid", ".y4m"];

    /// <summary>常见图像文件的预设扩展名（FR-2.2）。</summary>
    public static IReadOnlyList<string> CommonImage { get; } = [".avif", ".bmp", ".gif", ".heic", ".heif", ".ico", ".jfif", ".jpeg", ".jpg", ".png", ".svg", ".tif", ".tiff", ".webp"];

    /// <summary>所有图像文件的预设扩展名（FR-2.2）。</summary>
    public static IReadOnlyList<string> AllImage { get; } = [".3fr", ".ai", ".apng", ".arw", ".avif", ".bmp", ".cr2", ".cr3", ".cur", ".dds", ".dib", ".dng", ".dpx", ".emf", ".eps", ".erf", ".exr", ".fits", ".gif", ".hdr", ".heic", ".heif", ".ico", ".j2k", ".jfif", ".jp2", ".jpe", ".jpeg", ".jpg", ".jxl", ".jxr", ".kdc", ".ktx", ".ktx2", ".mrw", ".nef", ".nrw", ".orf", ".pbm", ".pcx", ".pef", ".pgm", ".png", ".pnm", ".ppm", ".psd", ".qoi", ".raf", ".ras", ".raw", ".rw2", ".sgi", ".srw", ".svg", ".tga", ".tif", ".tiff", ".wbmp", ".webp", ".wmf", ".x3f", ".xbm", ".xpm"];

    // FR-2.4：以分号、逗号、空白（空格、制表符、换行）切分。
    private static readonly char[] Separators = [';', ',', ' ', '\t', '\r', '\n'];

    // FR-2.4：结果不得含路径分隔符、空白或通配符。
    private static readonly char[] ForbiddenCharacters = ['/', '\\', '*', '?'];

    /// <summary>内置类型的预设扩展名；"自定义"没有预设，返回空集合（FR-2.2）。</summary>
    /// <remarks>未命名值抛异常，不静默落入某一类型；新增枚举成员时这里只是普通分支，记得同步。</remarks>
    public static IReadOnlyList<string> BuiltIn(FileTypeId typeId) => typeId switch
    {
        FileTypeId.Video => CommonVideo,
        FileTypeId.VideoAll => AllVideo,
        FileTypeId.Image => CommonImage,
        FileTypeId.ImageAll => AllImage,
        FileTypeId.Custom => [],
        _ => throw new ArgumentOutOfRangeException(nameof(typeId), typeId, "未知的文件类型。"),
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
