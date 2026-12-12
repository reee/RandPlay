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

            RotateIfNeeded(logPath);

            string entry =
                $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}  RandPlay {AppInfo.Version}  " +
                $"{RuntimeInformation.OSDescription}  {RuntimeInformation.ProcessArchitecture}{Environment.NewLine}" +
                $"{exception}{Environment.NewLine}{Separator}{Environment.NewLine}";
            File.AppendAllText(logPath, entry, Utf8NoBom);
        }
        catch (Exception writeFailure) when (writeFailure is IOException or UnauthorizedAccessException)
        {
            // 日志写不进去时无处可报，静默放弃。
        }
    }

    private static void RotateIfNeeded(string logPath)
    {
        var logFile = new FileInfo(logPath);
        if (logFile.Exists && logFile.Length > MaxBytes)
        {
            File.Move(logPath, logPath + ".1", overwrite: true);
        }
    }
}
