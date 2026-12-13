using System.ComponentModel;
using RandPlay.Core.Scanning;
using RandPlay.Tests;
using Xunit;

namespace RandPlay.Core.Tests;

/// <summary>
/// 用真实的临时目录测试扫描规则（功能规格 FR-3.3）。
/// 需要特权的操作（创建符号链接、修改访问权限）在当前环境做不到时，对应的测试不下结论。
/// </summary>
public sealed class FileScannerTests : IDisposable
{
    private static readonly string[] Video = [".mp4", ".mkv", ".avi"];

    private readonly TestDirectory _directory = TestDirectory.Create();

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Scan_CollectsMatchingFilesRecursively_AndNothingElse()
    {
        _directory.CreateFile("top.mp4");
        _directory.CreateFile("top.txt");
        _directory.CreateFile("sub/inner.MKV");
        _directory.CreateFile("sub/notes.txt");
        _directory.CreateFile("sub/deep/clip.avi");

        ScanResult result = Scan();

        Assert.Equal(
            new[] { "sub/deep/clip.avi", "sub/inner.MKV", "top.mp4" },
            result.Files.OrderBy(file => file, StringComparer.Ordinal));
        Assert.Equal(0, result.SkippedDirectories);
    }

    // 扩展名是文件名最后一个小数点之后的部分；
    // 只有开头一个小数点的名字（.gitignore、名为 .mp4 的文件）视为无扩展名。
    [Fact]
    public void Scan_TreatsLeadingDotNamesAsHavingNoExtension()
    {
        _directory.CreateFile(".mp4");
        _directory.CreateFile(".gitignore");
        _directory.CreateFile("clip..mp4");

        Assert.Equal(new[] { "clip..mp4" }, Scan().Files);
    }

    [Fact]
    public void Scan_IncludesHiddenFiles()
    {
        // 类 Unix 系统上以点开头的名字就是隐藏文件；Windows 上再加隐藏与系统属性。
        string hidden = _directory.CreateFile(".secret.mp4");
        _directory.CreateFile("visible.mp4");
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(hidden, FileAttributes.Hidden | FileAttributes.System);
        }

        Assert.Equal(
            new[] { ".secret.mp4", "visible.mp4" },
            Scan().Files.OrderBy(file => file, StringComparer.Ordinal));
    }

    [Fact]
    public void Scan_DoesNotEnterDirectorySymlinks_ButFollowsFileSymlinks()
    {
        string target = _directory.CreateFile("target/real.mp4");
        try
        {
            Directory.CreateSymbolicLink(
                Path.Combine(_directory.Root, "linked-dir"),
                Path.Combine(_directory.Root, "target"));
            File.CreateSymbolicLink(Path.Combine(_directory.Root, "alias.mp4"), target);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or Win32Exception)
        {
            // 没有创建符号链接的权限（例如未开启开发者模式的 Windows）：这两条规则在这里无法验证。
            return;
        }

        Assert.Equal(
            new[] { "alias.mp4", "target/real.mp4" },
            Scan().Files.OrderBy(file => file, StringComparer.Ordinal));
    }

    // 无权限的目录跳过并计数，不中断扫描（FR-3.3）。
    [Fact]
    public void Scan_SkipsInaccessibleDirectories_AndCountsThem()
    {
        if (!DirectoryPermissions.IsSupported)
        {
            return;
        }

        _directory.CreateFile("open/a.mp4");
        _directory.CreateFile("locked/b.mp4");
        using IDisposable unlock = DirectoryPermissions.DenyListing(Path.Combine(_directory.Root, "locked"));

        ScanResult result = Scan();

        Assert.Equal(new[] { "open/a.mp4" }, result.Files);
        Assert.Equal(1, result.SkippedDirectories);
    }

    [Fact]
    public void Scan_WithCancelledToken_Throws()
    {
        _directory.CreateFile("a.mp4");
        var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(
            () => FileScanner.Scan(Request(), new ScanProgress(), cancellation.Token));
    }

    // 扫描中途取消：确认扫描已经开始报告进度后再发出取消请求，此时还剩大量目录没弹出，
    // 取消必定在途中被响应，而不是在第一次检查时立即响应。
    [Fact]
    public async Task Scan_CancelledMidScan_Throws()
    {
        _directory.CreateFile("top.mp4");
        for (int i = 0; i < 5000; i++)
        {
            _directory.CreateFolder($"sub{i:D4}");
        }

        var progress = new ScanProgress();
        var cancellation = new CancellationTokenSource();
        Task<ScanResult> scan = Task.Run(
            () => FileScanner.Scan(Request(), progress, cancellation.Token),
            TestContext.Current.CancellationToken);

        while (progress.FilesFound == 0 && !scan.IsCompleted)
        {
            Thread.Sleep(0);
        }

        if (!scan.IsCompleted)
        {
            cancellation.Cancel();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scan);
    }

    // 扫描途中文件与目录被删除：不中断，扫描正常结束；结果里可能含也可能不含被删的条目，
    // 但只可能包含创建过的那些名字。
    [Fact]
    public async Task Scan_WhenFilesAndFoldersAreDeletedDuringScan_DoesNotThrow()
    {
        var created = new List<string>();
        for (int i = 0; i < 300; i++)
        {
            created.Add(_directory.CreateFile($"sub{i:D3}/file.mp4"));
        }

        string[] topFolders = Directory.GetDirectories(_directory.Root);
        Task<ScanResult> scan = Task.Run(
            () => FileScanner.Scan(Request(), new ScanProgress(), CancellationToken.None),
            TestContext.Current.CancellationToken);

        // 边扫边删：一部分条目在枚举前消失（走整目录跳过），一部分在枚举后、弹出前消失。
        foreach (string path in created)
        {
            File.Delete(path);
        }

        foreach (string path in topFolders)
        {
            Directory.Delete(path);
        }

        ScanResult result = await scan;

        var allowed = new HashSet<string>(
            created.Select(path => Path.GetRelativePath(_directory.Root, path).Replace(Path.DirectorySeparatorChar, '/')),
            StringComparer.Ordinal);
        Assert.All(result.Files, file => Assert.Contains(file, allowed));
    }

    // 去重与大小写：同一相对路径只出现一次。目录符号链接指向被扫描目录本身也不产生重复条目
    //（重解析点不进入）；大小写变体在敏感的系统上是两个文件，在不敏感的系统上合并为一个，都只出现一次。
    [Fact]
    public void Scan_NeverListsTheSameRelativePathTwice()
    {
        string lower = _directory.CreateFile("a.mp4");
        _directory.CreateFile("A.mp4");
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(_directory.Root, "self"), _directory.Root);
            File.CreateSymbolicLink(Path.Combine(_directory.Root, "alias.mp4"), lower);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or Win32Exception)
        {
            // 没有创建符号链接的权限：只断言大小写与去重仍然成立。
        }

        ScanResult result = Scan();

        Assert.Equal(result.Files.Count, result.Files.Distinct(StringComparer.Ordinal).Count());
        Assert.Contains(result.Files, file => file.Equals("a.mp4", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(result.Files, file => file.StartsWith("self/", StringComparison.Ordinal));
    }

    [Fact]
    public void Scan_ReportsHowManyFilesWereFound()
    {
        _directory.CreateFile("a.mp4");
        _directory.CreateFile("b.mp4");
        var progress = new ScanProgress();

        FileScanner.Scan(Request(), progress, CancellationToken.None);

        Assert.Equal(2, progress.FilesFound);
    }

    private ScanResult Scan()
        => FileScanner.Scan(Request(), new ScanProgress(), CancellationToken.None);

    private ScanRequest Request()
        => new(_directory.Root, Video);
}
