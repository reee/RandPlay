using System.Diagnostics;
using System.Text;
using RandPlay.Core.IO;
using RandPlay.Tests;
using Xunit;

namespace RandPlay.Core.Tests;

/// <summary>原子写入的直接测试（功能规格 §6.4）。</summary>
public sealed class AtomicFileTests : IDisposable
{
    private readonly TestDirectory _directory = TestDirectory.Create();

    public void Dispose() => _directory.Dispose();

    // DR-1：UTF-8 无 BOM；上级目录自动创建；结束后不留 .tmp。
    [Fact]
    public void WriteAllText_CreatesDirectories_WritesUtf8WithoutBom_AndLeavesNoTempFile()
    {
        string path = _directory.File("nested/deep/data.json");

        AtomicFile.WriteAllText(path, "café=1");

        byte[] bytes = File.ReadAllBytes(path);
        Assert.Equal("café=1", Encoding.UTF8.GetString(bytes));
        Assert.Equal((byte)'c', bytes[0]);
        Assert.False(File.Exists(path + ".tmp"));
        Assert.Equal(
            new[] { "data.json" },
            Directory.GetFiles(Path.GetDirectoryName(path)!).Select(Path.GetFileName));
    }

    [Fact]
    public void WriteAllText_OverwritesExistingFile_Completely()
    {
        string path = _directory.File("data.json");
        File.WriteAllText(path, "old content that is longer");

        AtomicFile.WriteAllText(path, "new");

        Assert.Equal("new", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    // 写入委托抛异常：目标文件保持旧内容，异常原样抛出，且不留 .tmp。
    [Fact]
    public void Write_WhenWriteDelegateThrows_KeepsOldFile_AndLeavesNoTempFile()
    {
        string path = _directory.File("data.json");
        File.WriteAllText(path, "old");

        Assert.Throws<InvalidOperationException>(() =>
            AtomicFile.Write(path, _ => throw new InvalidOperationException("write failed")));

        Assert.Equal("old", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"));
        Assert.Equal(
            new[] { "data.json" },
            Directory.GetFiles(Path.GetDirectoryName(path)!).Select(Path.GetFileName));
    }

    // §6.4：临时文件必须位于同一目录、名称不可预测（不是固定的 <文件名>.tmp），写完不残留。
    [Fact]
    public void Write_UsesUnpredictableTempNameInSameDirectory_AndCleansItUp()
    {
        string path = _directory.File("nested/data.json");
        string? tempDirectoryDuringWrite = null;
        string? tempNameDuringWrite = null;

        AtomicFile.Write(path, _ =>
        {
            string[] entries = Directory.GetFiles(Path.GetDirectoryName(path)!);
            Assert.Single(entries);
            tempDirectoryDuringWrite = Path.GetDirectoryName(entries[0]);
            tempNameDuringWrite = Path.GetFileName(entries[0]);
        });

        Assert.Equal(Path.GetDirectoryName(path), tempDirectoryDuringWrite);
        Assert.NotNull(tempNameDuringWrite);
        Assert.StartsWith("data.json.", tempNameDuringWrite);
        Assert.EndsWith(".tmp", tempNameDuringWrite);
        Assert.NotEqual("data.json.tmp", tempNameDuringWrite);
        Assert.Equal(
            new[] { "data.json" },
            Directory.GetFiles(Path.GetDirectoryName(path)!).Select(Path.GetFileName));
    }

    // AUD-03：上次崩溃残留的普通 .tmp 文件不会挡住下一次写入，也不会被当成目标内容。
    [Fact]
    public void WriteAllText_WhenStaleTempFileExists_StillSucceeds()
    {
        string path = _directory.File("data.json");
        File.WriteAllText(path, "old");
        File.WriteAllText(path + ".tmp", "left over from a crashed run");

        AtomicFile.WriteAllText(path, "new");

        Assert.Equal("new", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"));
        Assert.Equal(
            new[] { "data.json" },
            Directory.GetFiles(Path.GetDirectoryName(path)!).Select(Path.GetFileName));
    }

    // AUD-03：临时路径被换成指向别处文件的符号链接时，原子写删除的是链接本身，
    // 绝不透过链接写目标；写完后目标是普通文件，链接与 .tmp 都不存在。
    // .NET 没有创建符号链接的 BCL API，这里借助平台的 ln；造不出来（缺 ln、无权限）就跳过。
    [Fact]
    public void WriteAllText_WhenTempFileIsASymlink_ReplacesTheLinkWithoutTouchingItsTarget()
    {
        string path = _directory.File("data.json");
        string victim = _directory.File("victim.txt");
        string tempPath = path + ".tmp";
        File.WriteAllText(victim, "victim");
        if (!TryCreateSymlink(victim, tempPath))
        {
            Assert.Skip("当前环境无法创建符号链接（ln 不存在或没有权限）。");
        }

        AtomicFile.WriteAllText(path, "new");

        Assert.Equal("victim", File.ReadAllText(victim));
        Assert.Equal("new", File.ReadAllText(path));
        Assert.Null(new FileInfo(path).LinkTarget);
        Assert.False(File.Exists(tempPath));
    }

    // AUD-10：原子重命名保留已有目标的 Unix 权限位。
    [Fact]
    public void WriteAllText_PreservesUnixFileModeOfExistingTarget()
    {
        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS() || OperatingSystem.IsFreeBSD())
        {
            string path = _directory.File("data.json");
            File.WriteAllText(path, "old");
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);

            AtomicFile.WriteAllText(path, "new");

            Assert.Equal("new", File.ReadAllText(path));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        }
        else
        {
            Assert.Skip("Unix 权限位只在 Unix 平台上验证。");
        }
    }

    // ln -s <target> <linkPath>：返回是否创建成功。ln 不存在（如 Windows）或权限不足都算失败。
    private static bool TryCreateSymlink(string target, string linkPath)
    {
        try
        {
            var start = new ProcessStartInfo("ln") { UseShellExecute = false };
            start.ArgumentList.Add("-s");
            start.ArgumentList.Add(target);
            start.ArgumentList.Add(linkPath);
            using Process process = Process.Start(start)
                ?? throw new InvalidOperationException("无法启动 ln。");
            process.WaitForExit();
            return process.ExitCode == 0;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception
            or InvalidOperationException
            or NotSupportedException
            or IOException
            or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
