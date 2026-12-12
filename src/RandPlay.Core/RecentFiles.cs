using System.Collections.ObjectModel;

namespace RandPlay.Core;

/// <summary>最近打开的一个文件。<see cref="IsMissing"/> 表示它现在已不在磁盘上（功能规格 FR-5.6）。</summary>
public sealed class RecentFile
{
    internal RecentFile(string path)
    {
        Path = path;
    }

    /// <summary>完整路径。</summary>
    public string Path { get; }

    /// <summary>文件是否已不存在。只在 <see cref="RecentFiles.RefreshExistence"/> 与重新打开成功时更新。</summary>
    public bool IsMissing { get; internal set; }
}

/// <summary>
/// 本次运行期间打开过的文件，只存在于内存（功能规格 §5.5）。
/// 最新在前；同一路径只保留一项；上限 <see cref="MaximumCount"/> 项。
/// </summary>
public sealed class RecentFiles
{
    /// <summary>FR-5.2：最多保留的条目数。</summary>
    public const int MaximumCount = 100;

    // 最新的在最前面。
    private readonly List<RecentFile> _items = [];
    private readonly ReadOnlyCollection<RecentFile> _view;

    public RecentFiles()
    {
        _view = _items.AsReadOnly();
    }

    /// <summary>当前的条目，最新在前。</summary>
    public IReadOnlyList<RecentFile> Items => _view;

    /// <summary>
    /// 记录一次成功的打开。路径已在列表里时把它移到最前面（FR-5.2）。
    /// </summary>
    public void Add(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        RecentFile? existing = Find(path);
        if (existing is not null)
        {
            _items.Remove(existing);
        }

        var file = new RecentFile(path);
        _items.Insert(0, file);
        if (_items.Count > MaximumCount)
        {
            _items.RemoveRange(MaximumCount, _items.Count - MaximumCount);
        }
    }

    /// <summary>从列表移除。返回是否确有此项。</summary>
    public bool Remove(string path)
    {
        RecentFile? existing = Find(path);
        return existing is not null && _items.Remove(existing);
    }

    /// <summary>重新检查每个文件是否仍然存在（FR-5.6）。已不存在的条目保留在列表里，只是标记为失效。</summary>
    public void RefreshExistence()
    {
        foreach (RecentFile file in _items)
        {
            file.IsMissing = !File.Exists(file.Path);
        }
    }

    // "同一"指完整路径按序精确相等，不忽略大小写。
    private RecentFile? Find(string path)
        => _items.FirstOrDefault(item => string.Equals(item.Path, path, StringComparison.Ordinal));
}
