using RandPlay.Platform;
using Xunit;

namespace RandPlay.App.Tests;

/// <summary>FR-4.7：Wayland 会话下后台触发不发激活请求；X11 与 Windows 保持尝试带到前台。</summary>
public sealed class ForegroundPolicyTests
{
    // Wayland 会话（含 X11 回退跑在 Wayland 上）：后台触发一律跳过激活请求。
    [Theory]
    [InlineData(TriggerSource.Hotkey)]
    [InlineData(TriggerSource.CommandForward)]
    public void WaylandSession_BackgroundTrigger_DoesNotRequestActivation(TriggerSource source)
    {
        Assert.False(ForegroundPolicy.ShouldRequestActivation(isWaylandSession: true, source));
    }

    // 纯 X11 会话（含 Windows：不存在 Wayland 会话）：后台触发照常请求激活。
    [Theory]
    [InlineData(TriggerSource.Hotkey)]
    [InlineData(TriggerSource.CommandForward)]
    public void NonWaylandSession_BackgroundTrigger_RequestsActivation(TriggerSource source)
    {
        Assert.True(ForegroundPolicy.ShouldRequestActivation(isWaylandSession: false, source));
    }

    // 界面点击：主窗口本来就在前台，任何会话下都不发激活请求。
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UiClick_NeverRequestsActivation(bool isWaylandSession)
    {
        Assert.False(ForegroundPolicy.ShouldRequestActivation(isWaylandSession, TriggerSource.UiClick));
    }

    // 会话检测：Wayland 套接字或登录会话标记任一命中即为 Wayland 会话。
    [Theory]
    [InlineData("wayland-0", null, true)]
    [InlineData("wayland-0", "x11", true)]
    [InlineData(null, "wayland", true)]
    [InlineData(null, "WAYLAND", true)]
    [InlineData("", "wayland", true)]
    [InlineData(null, "x11", false)]
    [InlineData(null, null, false)]
    [InlineData("", "", false)]
    public void DetectWaylandSession_ByEnvironmentVariables(
        string? waylandDisplay,
        string? sessionType,
        bool expected)
    {
        Assert.Equal(
            expected,
            PlatformInfo.DetectWaylandSession(name => name switch
            {
                "WAYLAND_DISPLAY" => waylandDisplay,
                "XDG_SESSION_TYPE" => sessionType,
                _ => null,
            }));
    }
}
