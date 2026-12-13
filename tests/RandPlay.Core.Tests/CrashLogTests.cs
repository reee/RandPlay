using RandPlay.Core.Diagnostics;
using RandPlay.Tests;
using Xunit;

namespace RandPlay.Core.Tests;

/// <summary>崩溃日志的落盘与轮转（功能规格 DI-1）。</summary>
public sealed class CrashLogTests : IDisposable
{
    private const int MaxBytes = 1024 * 1024;

    private readonly TestDirectory _directory = TestDirectory.Create();

    public void Dispose() => _directory.Dispose();

    // DI-1：记录日志本身绝不抛异常。这里用写不了的路径（父级是普通文件、名字含空字符）触发所有异常类型。
    [Fact]
    public void Append_WhenPathCannotBeWritten_DoesNotThrow()
    {
        string blocker = _directory.CreateFile("blocker");
        Record.Exception(() => CrashLog.Append(Path.Combine(blocker, "crash.log"), new Exception("boom")));
        Record.Exception(() => CrashLog.Append(Path.Combine(_directory.Root, "a\0crash.log"), new Exception("boom")));
    }

    // 超过 1 MB 的旧日志先轮转为 crash.log.1，新日志写进新的 crash.log。
    [Fact]
    public void Append_RotatesOversizedLog_AndWritesToFreshFile()
    {
        string logPath = _directory.File("crash.log");
        File.WriteAllText(logPath, new string('x', MaxBytes + 1));

        CrashLog.Append(logPath, new Exception("boom"));

        Assert.True(File.Exists(logPath + ".1"));
        string rotated = File.ReadAllText(logPath + ".1");
        Assert.DoesNotContain("boom", rotated);
        Assert.Contains("boom", File.ReadAllText(logPath));
        Assert.True(new FileInfo(logPath).Length < MaxBytes);
    }
}
