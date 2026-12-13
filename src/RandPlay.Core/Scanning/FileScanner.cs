using System.IO.Enumeration;

namespace RandPlay.Core.Scanning;

/// <summary>一次扫描的输入：要遍历的文件夹与有效扩展名集合。</summary>
public sealed record ScanRequest(string Directory, IReadOnlyList<string> Extensions);

/// <summary>一次扫描的结果。文件路径相对于被扫描的文件夹，统一用 <c>/</c> 分隔。</summary>
public sealed record ScanResult(IReadOnlyList<string> Files, int SkippedDirectories);

/// <summary>
/// 扫描进度。扫描线程只负责更新数字，界面线程按自己的节奏读取，
/// 所以进度刷新频率与扫描速度无关（功能规格 FR-3.4）。
/// </summary>
public sealed class ScanProgress
{
    private int _filesFound;

    /// <summary>到目前为止找到的文件数。</summary>
    public int FilesFound => Volatile.Read(ref _filesFound);

    internal void Report(int filesFound) => Volatile.Write(ref _filesFound, filesFound);
}

/// <summary>
/// 递归扫描文件夹，收集扩展名匹配的文件（功能规格 FR-3.3）。
/// 在调用方指定的线程上同步执行；放到后台线程是调用方的事。
/// </summary>
public static class FileScanner
{
    // 每检查这么多个条目看一次取消请求。
    private const int CancellationCheckInterval = 256;

    private static readonly EnumerationOptions Options = new()
    {
        RecurseSubdirectories = false,
        // 默认会跳过隐藏文件与系统文件；规格要求全部包含。
        AttributesToSkip = 0,
        // 无权限的目录不让它悄悄略过：这里要捕获异常并计数。
        IgnoreInaccessible = false,
    };

    private readonly record struct Entry(string Path, FileAttributes Attributes, bool IsMatch);

    /// <exception cref="OperationCanceledException">取消请求被响应时抛出，此时结果不可用。</exception>
    public static ScanResult Scan(ScanRequest request, ScanProgress progress, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Directory);

        var extensions = new HashSet<string>(request.Extensions, StringComparer.OrdinalIgnoreCase);
        var files = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>();
        int skippedDirectories = 0;
        pending.Push(request.Directory);

        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string directory = pending.Pop();

            try
            {
                // 一次枚举同时拿到文件与子目录（含属性），不必为每一条再访问一次文件系统。
                var entries = new FileSystemEnumerable<Entry>(
                    directory,
                    (ref FileSystemEntry entry) => new Entry(
                        entry.ToFullPath(),
                        entry.Attributes,
                        !entry.IsDirectory && extensions.Contains(ExtensionOf(entry.FileName))),
                    Options);

                int examined = 0;
                foreach (Entry entry in entries)
                {
                    if ((++examined & (CancellationCheckInterval - 1)) == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    if (entry.Attributes.HasFlag(FileAttributes.Directory))
                    {
                        // 目录符号链接、联接与其他重解析点不进入，防止在文件系统里绕环。
                        if (!entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                        {
                            pending.Push(entry.Path);
                        }

                        continue;
                    }

                    if (!entry.IsMatch)
                    {
                        continue;
                    }

                    string relativePath = Path.GetRelativePath(request.Directory, entry.Path)
                        .Replace(Path.DirectorySeparatorChar, '/');
                    if (seen.Add(relativePath))
                    {
                        files.Add(relativePath);
                        progress.Report(files.Count);
                    }
                }
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
            {
                // 扫描中途消失的目录直接忽略；其余打不开的目录跳过并计数。
                // 注意 .NET 的目录枚举 API 不支持断点续举：目录读到一半某一条出错时，该目录剩余条目一并失去，
                // 只能整目录跳过，不为单条目错误重构枚举结构。
                if (exception is not DirectoryNotFoundException)
                {
                    skippedDirectories++;
                }
            }
        }

        return new ScanResult(files, skippedDirectories);
    }

    // 文件名最后一个小数点（含）之后的部分。没有小数点，或只有开头一个小数点（如 .gitignore）时视为无扩展名。
    private static string ExtensionOf(ReadOnlySpan<char> fileName)
    {
        int dot = fileName.LastIndexOf('.');
        return dot > 0 ? fileName[dot..].ToString() : string.Empty;
    }
}
