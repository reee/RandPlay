namespace RandPlay.Core.Indexing;

/// <summary>
/// 一次扫描的结果，与 <c>index.json</c> 的内容一一对应（功能规格 §6.2）。
/// </summary>
/// <param name="Directory">扫描时的文件夹（完全限定路径）。</param>
/// <param name="Extensions">扫描时的有效扩展名集合（小写、去重、排序）。</param>
/// <param name="BuiltAtUtc">扫描完成时间（UTC）。</param>
/// <param name="Files">匹配的文件，路径相对于 <paramref name="Directory"/>，统一用 <c>/</c> 分隔。</param>
public sealed record FileIndex(
    string Directory,
    IReadOnlyList<string> Extensions,
    DateTime BuiltAtUtc,
    IReadOnlyList<string> Files)
{
    public const int CurrentSchemaVersion = 1;

    /// <summary>为一次刚完成的扫描创建索引，建立时间取当前 UTC 时间。</summary>
    public static FileIndex Create(string directory, IReadOnlyList<string> extensions, IReadOnlyList<string> files)
        => new(directory, extensions, DateTime.UtcNow, files);

    /// <summary>索引里的一条相对路径对应的完整路径。</summary>
    public string GetFullPath(string relativePath)
        => Path.Combine(Directory, relativePath.Replace('/', Path.DirectorySeparatorChar));
}
