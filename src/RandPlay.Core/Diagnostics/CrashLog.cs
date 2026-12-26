using System.Runtime.InteropServices;
using System.Text;

namespace RandPlay.Core.Diagnostics;

/// <summary>
/// 未处理异常的落盘记录（功能规格 DI-1）。记录日志本身绝不能抛出异常。
/// </summary>
public static class CrashLog
{
    private const long MaxBytes = 1024 * 1024;

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly string Separator = new('-', 72);

    public static void Append(string logPath, Exception exception)
    {
        try
        {
            string? directory = Path.GetDirectoryName(logPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string entry =
                $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}  RandPlay {AppInfo.Version}  " +
                $"{RuntimeInformation.OSDescription}  {RuntimeInformation.ProcessArchitecture}{Environment.NewLine}" +
                $"{exception}{Environment.NewLine}{Separator}{Environment.NewLine}";

            // 传入条目的字节数：连同"追加后会超过 1 MB"的情况一起轮转，保证轮转后新文件不超限
            // （单条记录本身超限除外）。
            RotateIfNeeded(logPath, Utf8NoBom.GetByteCount(entry));

            File.AppendAllText(logPath, entry, Utf8NoBom);
        }
        catch (Exception)
        {
            // 日志写不进去时无处可报：任何异常都静默放弃，绝不让记录日志本身抛出去。
        }
    }

    private static void RotateIfNeeded(string logPath, long entryBytes)
    {
        try
        {
            var logFile = new FileInfo(logPath);
            if (logFile.Exists && (logFile.Length > MaxBytes || logFile.Length + entryBytes > MaxBytes))
            {
                File.Move(logPath, logPath + ".1", overwrite: true);
            }
        }
        catch (Exception)
        {
            // 轮转失败（crash.log.1 被占用、是删不掉的目录等）绝不能挡住本次记录的追加。
        }
    }
}
