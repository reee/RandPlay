namespace RandPlay.App.ViewModels;

/// <summary>最近打开列表里的一项（功能规格 FR-5.4）。</summary>
/// <param name="FullPath">完整路径。</param>
/// <param name="IsMissing">文件是否已不存在。这种条目置灰显示但不会被自动移除（FR-5.6）。</param>
public sealed record RecentFileItem(string FullPath, bool IsMissing)
{
    public string FileName => Path.GetFileName(FullPath);

    public string FolderPath => Path.GetDirectoryName(FullPath) ?? string.Empty;
}
