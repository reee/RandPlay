using RandPlay.Platform;
using Xunit;

namespace RandPlay.App.Tests;

/// <summary>niri 桌面检测（功能规格 FR-8.15）：<c>XDG_CURRENT_DESKTOP</c> 不区分大小写地等于 niri。</summary>
public sealed class PlatformInfoTests
{
    [Theory]
    [InlineData("niri", true)]
    [InlineData("Niri", true)]
    [InlineData("NIRI", true)]
    [InlineData("GNOME", false)]
    [InlineData("niri:GNOME", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsNiri_MatchesTheValueExactlyIgnoringCase(string? xdgCurrentDesktop, bool expected)
        => Assert.Equal(expected, PlatformInfo.IsNiri(xdgCurrentDesktop));
}
