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
    }
}
