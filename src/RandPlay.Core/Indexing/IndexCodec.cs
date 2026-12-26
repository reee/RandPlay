using System.Text.Encodings.Web;
using System.Text.Json;

namespace RandPlay.Core.Indexing;

/// <summary>
/// <c>index.json</c> 的读写与校验（功能规格 §6.2、DR-5、DR-6）。
/// 任何内容不合法的文件都按"已损坏"处理，以 <see cref="InvalidDataException"/> 报告，不向外抛解析异常。
/// </summary>
public static class IndexCodec
{
    /// <summary>DR-6：超过这个大小的索引文件视为已损坏。</summary>
    public static readonly long MaximumFileSize = 256L * 1024 * 1024;

    private const int BufferSize = 64 * 1024;

    private static readonly char[] Separators = ['/', '\\'];

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// 读取并校验索引文件。文件不存在时返回 <c>null</c>；
    /// 文件无法解析或内容不合法时抛出 <see cref="InvalidDataException"/>。
    /// </summary>
    public static FileIndex? Read(string path) => Read(path, MaximumFileSize);

    // 允许注入大小上限：测试用小上限覆盖 DR-6，不必真写 256 MB 的文件。
    internal static FileIndex? Read(string path, long maximumFileSize)
    {
        IndexOnDisk? file;
        try
        {
            // 直接以流打开：打开与长度检查之间没有"先 Exists 再 stat"的竞态窗口，文件恰在此刻
            // 消失按"不存在"处理。共享模式与 SharedRead 一致，不阻塞并发的原子替换（Windows）。
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                BufferSize,
                FileOptions.SequentialScan);

            if (stream.Length > maximumFileSize)
            {
                throw new InvalidDataException("The index file is too large.");
            }

            // 直接从流反序列化（Utf8JsonReader 流式读取），不再整份复制成 UTF-16 字符串。
            file = JsonSerializer.Deserialize<IndexOnDisk>(stream, ReadOptions);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The index file is not valid JSON.", exception);
        }

        return Validate(file);
    }

    /// <summary>把索引写成 JSON 文本。写入磁盘见 <see cref="IndexService"/>（原子写入）。</summary>
    public static string Serialize(FileIndex index)
        => JsonSerializer.Serialize(IndexOnDisk.From(index), WriteOptions);

    private static FileIndex Validate(IndexOnDisk? file)
    {
        // DR-5：版本不对、目录不是完全限定路径、任一条路径不合法，都算已损坏。
        if (file is not
            {
                SchemaVersion: FileIndex.CurrentSchemaVersion,
                Directory: { } directory,
                Files: { } files,
            }
            || !Path.IsPathFullyQualified(directory)
            || files.Any(IsInvalidPath))
        {
            throw new InvalidDataException("The index file is not valid.");
        }

        return new FileIndex(
            directory,
            NormalizeExtensions(file.Extensions),
            AsUtc(file.BuiltAtUtc),
            files);
    }

    // 空、以分隔符开头、含 .. 段、含空字符，或按本平台路径语义已 rooted。rooted 检查在 Windows 上拒绝
    // C:\x、C:/x、C:x 与 a:b.mp4（驱动器相对路径）；在 Linux 上只拒绝前导 /，带冒号的普通文件名放行。
    // 两种分隔符都算，否则 ..\x 这类条目在 Windows 上会逃出索引的文件夹。
    private static bool IsInvalidPath(string? relativePath)
        => string.IsNullOrEmpty(relativePath)
            || relativePath[0] == '/'
            || relativePath[0] == '\\'
            || relativePath.Contains('\0')
            || Path.IsPathRooted(relativePath)
            || relativePath.Split(Separators, StringSplitOptions.None).Contains("..");

    private static IReadOnlyList<string> NormalizeExtensions(IReadOnlyList<string>? extensions)
    {
        if (extensions is null)
        {
            return [];
        }

        return extensions
            .Where(extension => extension is not null)
            .Select(extension => extension.ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(extension => extension, StringComparer.Ordinal)
            .ToArray();
    }

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

    // 与文件格式一一对应的可序列化形状。
    internal sealed record IndexOnDisk
    {
        public int SchemaVersion { get; init; }

        public string Directory { get; init; } = "";

        public IReadOnlyList<string> Extensions { get; init; } = [];

        public DateTime BuiltAtUtc { get; init; }

        public IReadOnlyList<string> Files { get; init; } = [];

        public static IndexOnDisk From(FileIndex index) => new()
        {
            SchemaVersion = FileIndex.CurrentSchemaVersion,
            Directory = index.Directory,
            Extensions = index.Extensions,
            BuiltAtUtc = index.BuiltAtUtc,
            Files = index.Files,
        };
    }
}
