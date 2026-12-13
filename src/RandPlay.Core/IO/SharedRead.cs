using System.Text;

namespace RandPlay.Core.IO;

/// <summary>
/// 以允许并发原子替换的方式读取整个文本文件（配合 <see cref="AtomicFile"/>）。
/// <c>File.ReadAllText</c> 默认以 <c>FileShare.Read</c> 打开，句柄不允许删除；Windows 上
/// <c>AtomicFile</c> 的 <c>File.Move(temp, target, overwrite)</c> 需要替换（删除）目标文件，
/// 会被这样的读句柄卡成 <see cref="UnauthorizedAccessException"/>。
/// </summary>
public static class SharedRead
{
    /// <summary>读全部文本：UTF-8、检测 BOM，语义与 <c>File.ReadAllText</c> 一致。</summary>
    public static string ReadAllText(string path)
    {
        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }
}
