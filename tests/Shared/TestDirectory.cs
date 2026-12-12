namespace RandPlay.Tests;

/// <summary>每个测试独占的临时目录，结束时递归删除。由各测试工程以链接方式共用。</summary>
internal sealed class TestDirectory : IDisposable
{
    private TestDirectory(string root)
    {
        Root = root;
    }

    public string Root { get; }

    public static TestDirectory Create()
    {
        string root = Path.Combine(Path.GetTempPath(), "RandPlayTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return new TestDirectory(root);
    }

    public string File(string name) => Path.Combine(Root, name);

    /// <summary>在临时目录下建一个空文件，上级目录不存在时一并创建。返回它的完整路径。</summary>
    public string CreateFile(string relativePath)
    {
        string path = Path.GetFullPath(Path.Combine(Root, relativePath));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, string.Empty);
        return path;
    }

    /// <summary>在临时目录下建一个子目录，已存在也无妨。返回它的完整路径。</summary>
    public string CreateFolder(string relativePath)
    {
        string path = Path.Combine(Root, relativePath);
        Directory.CreateDirectory(path);
        return path;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // 临时目录清理失败不影响测试结论。
        }
        catch (UnauthorizedAccessException)
        {
            // 同上。
        }
    }
}
