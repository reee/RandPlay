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

    // AUD-09：接近 1 MB 的旧日志 + 放不下的新记录 → 先轮转，新日志从本次记录重新开始。
    [Fact]
    public void Append_WhenAddingEntryWouldExceedLimit_RotatesFirst()
    {
        string logPath = _directory.File("crash.log");
        File.WriteAllText(logPath, new string('x', MaxBytes - 16));

        CrashLog.Append(logPath, new Exception("boom"));

        Assert.True(File.Exists(logPath + ".1"));
        Assert.Equal(MaxBytes - 16, new FileInfo(logPath + ".1").Length);
        string fresh = File.ReadAllText(logPath);
        Assert.Contains("boom", fresh);
        Assert.DoesNotContain("xxxx", fresh);
        Assert.True(new FileInfo(logPath).Length < MaxBytes);
    }

    // AUD-09：轮转失败（crash.log.1 路径被一个目录占住，改不过去）不能挡住本次记录追加进 crash.log。
    [Fact]
    public void Append_WhenRotationFails_StillAppendsEntryToLog()
    {
        string logPath = _directory.File("crash.log");
        File.WriteAllText(logPath, "old entry");
        Directory.CreateDirectory(logPath + ".1");

        Record.Exception(() => CrashLog.Append(logPath, new Exception("boom")));

        string content = File.ReadAllText(logPath);
        Assert.Contains("old entry", content);
        Assert.Contains("boom", content);
    }
}
