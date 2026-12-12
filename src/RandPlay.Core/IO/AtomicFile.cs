using System.Text;

namespace RandPlay.Core.IO;

/// <summary>
/// 数据文件的原子写入（功能规格 §6.4）：先写同目录下的临时文件并落盘，再以覆盖方式重命名。
/// 任何时刻目标文件要么是旧内容，要么是完整的新内容。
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

        string tempPath = path + TempSuffix;
        try
        {
            using (var stream = new FileStream(
                tempPath, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, FileOptions.WriteThrough))
            {
                write(stream);
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            DeleteIfExists(tempPath);
        }
    }

    private static void DeleteIfExists(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 清理失败不掩盖原始错误：残留的 .tmp 文件不会被读取。
        }
    }
}
