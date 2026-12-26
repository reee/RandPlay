using System.Text;

namespace RandPlay.Core.IO;

/// <summary>
/// 数据文件的原子写入（功能规格 §6.4）：先在同一目录写入名称不可预测的临时文件
/// （<c>&lt;文件名&gt;.&lt;随机后缀&gt;.tmp</c>）并把内容刷新到文件，再以覆盖方式重命名。
/// 任何时刻目标文件要么是旧内容，要么是完整的新内容，不会读到写了一半的文件；
/// 但不保证目录项也已 fsync，即不承诺掉电后重命名本身一定持久。
/// </summary>
public static class AtomicFile
{
    private const string TempSuffix = ".tmp";
    private const int BufferSize = 64 * 1024;

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static void WriteAllText(string path, string contents)
    {
        Write(path, stream =>
        {
            using var writer = new StreamWriter(stream, Utf8NoBom, BufferSize, leaveOpen: true);
            writer.Write(contents);
        });
    }

    /// <summary>把内容写入 <paramref name="path"/>。写入或重命名失败时抛出异常，并清理临时文件。</summary>
    public static void Write(string path, Action<Stream> write)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // 名称必须不可预测：固定的 <文件名>.tmp 可能被预先放好的符号链接（Windows 上含悬挂链接）
        // 占位，随机后缀让攻击者无法提前猜中临时路径。
        string tempPath = $"{path}.{Guid.NewGuid():N}{TempSuffix}";

        // 先清掉旧实现的固定临时路径（上次崩溃的残留，或被替换成符号链接的占位）：
        // File.Delete 删除符号链接本身而不跟随其目标。新临时路径由 CreateNew 拒绝任何已存在的条目，
        // 即使有条目抢在创建前出现也只会让创建失败，绝不会写到链接的目标上。
        DeleteWithoutFollowingSymlinks(path + TempSuffix);

        try
        {
            using (var stream = new FileStream(
                tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.WriteThrough))
            {
                write(stream);
                stream.Flush(flushToDisk: true);
            }

            PreserveUnixFileMode(path, tempPath);
            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            DeleteWithoutFollowingSymlinks(tempPath);
        }
    }

    // Unix 上把已有目标的权限位复制到临时文件，原子重命名后权限不变。尽力而为：
    // Windows 不支持或权限位读写之间的竞态都不能让写入失败。（Core 不按操作系统分支，只兜住异常。）
    private static void PreserveUnixFileMode(string path, string tempPath)
    {
        try
        {
            // 只在目标确实是现存文件时读权限：GetUnixFileMode 会跟随符号链接，而悬挂链接的 File.Exists 为 false。
            // Core 不按操作系统分支：Windows 上这两个 API 抛 PlatformNotSupportedException，由下面的兜底吞掉，
            // 因此按 CA1416 的"异常守卫"处理（分析器识别不了 try/catch 守卫，这里按理由抑制）。
#pragma warning disable CA1416 // 平台兼容性：仅靠异常兜底，不按操作系统分支
            if (File.Exists(path))
            {
                File.SetUnixFileMode(tempPath, File.GetUnixFileMode(path));
            }
#pragma warning restore CA1416
        }
        catch (Exception exception) when (exception is PlatformNotSupportedException
            or IOException
            or UnauthorizedAccessException
            or FileNotFoundException)
        {
            // 平台不支持，或文件在这两步之间被换掉：放弃保留权限，照常完成原子写。
        }
    }

    private static void DeleteWithoutFollowingSymlinks(string path)
    {
        try
        {
            // File.Delete 删除符号链接本身，绝不会顺着链接写到目标。File / DirectoryNotFound 是
            // IOException 的子类，一并被吞掉：真正的冲突会由 CreateNew / File.Move 抛出来。
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 清理失败不掩盖原始错误：残留的 .tmp 文件不会被读取。
        }
    }
}
