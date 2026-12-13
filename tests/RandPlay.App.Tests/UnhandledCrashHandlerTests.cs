using RandPlay.App.Localization;
using RandPlay.App.Startup;
using RandPlay.Core;
using RandPlay.Tests;
using Xunit;

namespace RandPlay.App.Tests;

// DI-1：未处理异常写 crash.log、只上报一次、正文与标题来自 Error.Unexpected* 文案键。
// 会读取进程内的 LocalizationService，与切换它的测试放在同一集合里串行执行。
[Collection("Localization")]
public sealed class UnhandledCrashHandlerTests : IDisposable
{
    private readonly TestDirectory _directory = TestDirectory.Create();

    public UnhandledCrashHandlerTests() => UnhandledCrashHandler.FirstReport = 0;

    public void Dispose()
    {
        UnhandledCrashHandler.FirstReport = 0;
        _directory.Dispose();
    }

    private CommandLineOptions Options() => new() { DataDirectory = _directory.Root };

    [Fact]
    public void Decide_FirstReport_WritesCrashLogToDataDirectory()
    {
        var failure = new InvalidOperationException("crash-test-marker");

        UnhandledCrashHandler.Decision decision = UnhandledCrashHandler.Decide(failure, Options());

        Assert.True(decision.Report);
        Assert.Equal(Path.Combine(_directory.Root, AppPaths.CrashLogFileName), decision.CrashLogPath);

        // 日志内容含版本与被吞掉的异常堆栈（CrashLog.Append 的格式，DI-1）。
        string log = File.ReadAllText(decision.CrashLogPath);
        Assert.Contains("crash-test-marker", log);
        Assert.Contains(AppInfo.Version, log);
    }

    [Fact]
    public void Decide_SecondReport_IsSuppressedAndWritesNothing()
    {
        var first = new InvalidOperationException("first-crash-marker");
        var second = new InvalidOperationException("second-crash-marker");

        Assert.True(UnhandledCrashHandler.Decide(first, Options()).Report);

        // 第二个钩子入口对同一次崩溃再进一次：标志挡住，不再写日志。
        UnhandledCrashHandler.Decision repeated = UnhandledCrashHandler.Decide(second, Options());
        Assert.False(repeated.Report);

        string log = File.ReadAllText(Path.Combine(_directory.Root, AppPaths.CrashLogFileName));
        Assert.Contains("first-crash-marker", log);
        Assert.DoesNotContain("second-crash-marker", log);
    }

    [Fact]
    public void Decide_UsesUnexpectedTitleAndBodyKeys()
    {
        var failure = new InvalidOperationException("locale-key-marker");

        UnhandledCrashHandler.Decision decision = UnhandledCrashHandler.Decide(failure, Options());

        Assert.Equal(LocalizationService.Instance[LocKeys.ErrorUnexpectedTitle], decision.Title);

        // 正文以 Error.UnexpectedBody（填充日志位置）开头，并带上异常摘要；与文案表当前语言一致。
        string expectedBody = LocalizationService.Instance.Format(LocKeys.ErrorUnexpectedBody, decision.CrashLogPath);
        Assert.StartsWith(expectedBody, decision.Body, StringComparison.Ordinal);
        Assert.Contains("locale-key-marker", decision.Body);
    }

    [Fact]
    public void Decide_RoutesByHookEntryAndExitCodeIsOne()
    {
        // 报告路径由进入的钩子决定（界面线程钩子走崩溃窗口，AppDomain 兜底钩子同步报告），
        // 决策本身只给出报告文案；两个钩子共用退出码，均为 1（DI-1）。
        Assert.Equal(1, UnhandledCrashHandler.ExitCode);

        UnhandledCrashHandler.Decision first = UnhandledCrashHandler.Decide(new Exception("ui"), Options());
        Assert.True(first.Report);

        UnhandledCrashHandler.FirstReport = 0;
        UnhandledCrashHandler.Decision second = UnhandledCrashHandler.Decide(new Exception("no-ui"), Options());
        Assert.True(second.Report);
    }
}
