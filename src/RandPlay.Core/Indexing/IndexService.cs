using RandPlay.Core.IO;

namespace RandPlay.Core.Indexing;

/// <summary>启动时读取索引文件的结果。</summary>
public enum IndexLoadResult
{
    /// <summary>数据目录中没有索引文件。</summary>
    Missing,

    /// <summary>索引文件存在，但读不出来（已损坏或无法读取）。</summary>
    Corrupt,

    /// <summary>索引已读入内存。</summary>
    Loaded,
}

/// <summary>
/// 索引在内存中的代表：启动时载入、建立后更新，并按当前设置判定状态（功能规格 §4.1、FR-4.8）。
/// 打开随机文件时只使用内存中的副本，不重新读取文件。
/// </summary>
public sealed class IndexService
{
    private readonly string _filePath;
    private FileIndex? _current;
    private bool _corruptOnDisk;

    public IndexService(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = filePath;
    }

    /// <summary>内存中的索引。没有索引或索引已损坏时为 <c>null</c>。</summary>
    public FileIndex? Current => _current;

    /// <summary>
    /// 把数据目录里的索引读入内存。文件读不出来时不算失败：索引为空、状态为"已损坏"。
    /// </summary>
    public IndexLoadResult Load()
    {
        try
        {
            _current = IndexCodec.Read(_filePath);
            _corruptOnDisk = false;
            return _current is null ? IndexLoadResult.Missing : IndexLoadResult.Loaded;
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            _current = null;
            _corruptOnDisk = true;
            return IndexLoadResult.Corrupt;
        }
    }

    /// <summary>
    /// 按文件夹与有效扩展名集合判定索引状态。过期与否只比较这两项（§4.1）：
    /// 文件夹先去掉末尾的目录分隔符再按序精确比较，扩展名集合逐项比较。
    /// </summary>
    public IndexState GetState(string directory, IReadOnlyList<string> extensions)
    {
        if (_current is null)
        {
            return _corruptOnDisk ? IndexState.Corrupt : IndexState.None;
        }

        // 索引文件被删掉以后，内存里的副本不再代表数据目录的状态。
        if (!File.Exists(_filePath))
        {
            _current = null;
            return IndexState.None;
        }

        bool sameDirectory = string.Equals(
            Path.TrimEndingDirectorySeparator(_current.Directory),
            Path.TrimEndingDirectorySeparator(directory),
            StringComparison.Ordinal);

        return sameDirectory && _current.Extensions.SequenceEqual(extensions)
            ? IndexState.Ready
            : IndexState.Stale;
    }

    /// <summary>
    /// 原子写入磁盘，成功后更新内存中的索引（DR-7）。
    /// 写入失败时抛出异常，内存与磁盘上的索引都保持原样。
    /// </summary>
    public void Save(FileIndex index)
    {
        AtomicFile.WriteAllText(_filePath, IndexCodec.Serialize(index));
        _current = index;
        _corruptOnDisk = false;
    }

    /// <summary>
    /// 从索引中等概率抽取一个仍然存在的文件，返回它的完整路径；
    /// 索引不可用、没有文件、或抽了若干次都不存在时返回 <c>null</c>（FR-4.4）。
    /// </summary>
    public string? PickExistingFile()
    {
        FileIndex? index = _current;
        if (index is null)
        {
            return null;
        }

        string? relativePath = RandomPicker.Pick(index.Files, path => File.Exists(index.GetFullPath(path)));
        return relativePath is null ? null : index.GetFullPath(relativePath);
    }
}
