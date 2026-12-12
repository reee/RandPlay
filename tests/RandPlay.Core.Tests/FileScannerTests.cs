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
