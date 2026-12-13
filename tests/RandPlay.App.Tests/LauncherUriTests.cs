using RandPlay.Platform.Launching;
using Xunit;

namespace RandPlay.App.Tests;

/// <summary>
/// FileManager1 ShowItems 需要的 file:// URI 转义（FR-10.2）：不能用 <c>new Uri(path)</c>——
/// 它把 <c>#</c>、<c>?</c> 当 fragment/query，把 <c>%</c> 当转义起点。
/// 经 InternalsVisibleTo 直接断言 <see cref="XdgOpenLauncher"/> 的转义实现。
/// </summary>
public static class LauncherUriTests
{
    // XdgOpenLauncher 只在 Linux 上使用；Windows 上 Path.GetFullPath 会把 /tmp 变成 D:\tmp，
    // 这些断言的前提不成立。
    private static void SkipOnWindows()
        => Assert.SkipWhen(OperatingSystem.IsWindows(), "XdgOpenLauncher 只在 Linux 上使用。");

    [Fact]
    public static void ToFileUri_EscapesSpaceHashQuestionPercent()
    {
        SkipOnWindows();
        string uri = XdgOpenLauncher.ToFileUri("/tmp/a b#c?d%20e.mp4");

        Assert.Equal("file:///tmp/a%20b%23c%3Fd%2520e.mp4", uri);
        // 转义后不得残留会被 URI 语法截断的裸字符。
        Assert.DoesNotContain(" ", uri);
        Assert.DoesNotContain("#", uri);
        Assert.DoesNotContain("?", uri);
    }

    [Fact]
    public static void ToFileUri_PlainPathUnchanged()
    {
        SkipOnWindows();
        Assert.Equal("file:///tmp/normal.mp4", XdgOpenLauncher.ToFileUri("/tmp/normal.mp4"));
    }

    [Fact]
    public static void ToFileUri_RelativePathIsMadeAbsolute()
    {
        SkipOnWindows();
        string uri = XdgOpenLauncher.ToFileUri("video/a b.mp4");

        Assert.StartsWith("file:///", uri);
        Assert.EndsWith("/video/a%20b.mp4", uri);
    }

    [Fact]
    public static void ToFileUri_NonAsciiIsPercentEncoded()
    {
        SkipOnWindows();
        string uri = XdgOpenLauncher.ToFileUri("/tmp/测试 视频.mp4");

        Assert.DoesNotContain(" ", uri);
        // "测试" 的 UTF-8 百分号编码：E6 B5 8B E8 AF 95。
        Assert.Contains("%E6%B5%8B%E8%AF%95", uri);
    }
}
