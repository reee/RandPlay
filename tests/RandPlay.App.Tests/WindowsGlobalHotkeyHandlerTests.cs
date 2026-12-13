using RandPlay.Core.Settings;
using RandPlay.Platform.Hotkeys;
using Xunit;

namespace RandPlay.App.Tests;

/// <summary>
/// Windows 专属热键实现（经 <see cref="HotkeyFactory"/> 取到）的行为覆盖：注册 → 替换 → 注销。
/// 只断言注册结果，不模拟按键触发，不依赖交互式桌面输入。真实 <c>RegisterHotKey</c> 在无桌面会话的
/// Windows CI 里可能被系统拒绝，所以再加环境变量门槛（RANDPLAY_WINDOWS_HOTKEY_TESTS=1）显式开启，
/// 默认一律跳过，保证流水线稳定。
/// </summary>
public static class WindowsGlobalHotkeyHandlerTests
{
    [Fact]
    public static void Register_ThenReplace_ThenDispose_Succeeds()
    {
        Assert.SkipWhen(!OperatingSystem.IsWindows(), "Windows 专属实现只在 Windows 上执行。");
        Assert.SkipWhen(
            Environment.GetEnvironmentVariable("RANDPLAY_WINDOWS_HOTKEY_TESTS") != "1",
            "真实热键注册需显式开启（RANDPLAY_WINDOWS_HOTKEY_TESTS=1），避免在无桌面会话的 CI 上不稳定。");

        using IGlobalHotkeyHandler handler = HotkeyFactory.Create();

        // 选一组冷门组合，降低被其它软件占用的概率。
        HotkeySettings first = new()
        {
            Enabled = true,
            Key = "F24",
            Modifiers = HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift,
        };
        HotkeyRegisterResult firstResult = handler.TryRegister(first);
        // 兜底：无交互桌面会话的 Windows（CI 服务会话）里 RegisterHotKey 会被系统拒绝而返回 Failed。
        // 非交互会话且注册失败时直接跳过；交互桌面会话则照常断言成功。
        if (firstResult == HotkeyRegisterResult.Failed && !Environment.UserInteractive)
        {
            Assert.Skip("no interactive desktop");
        }

        Assert.Equal(HotkeyRegisterResult.Success, firstResult);

        // 再注册不同组合：旧的一条先被释放，替换必须成功。
        HotkeySettings second = first with { Key = "F23" };
        Assert.Equal(HotkeyRegisterResult.Success, handler.TryRegister(second));

        // 重复注册同一组合：旧的一条已先注销，不应报 Conflict。
        Assert.Equal(HotkeyRegisterResult.Success, handler.TryRegister(second));

        handler.Unregister();
        // Dispose 在消息线程上收尾（注销、销毁窗口、退出消息循环），不得抛异常。
        handler.Dispose();
    }
}
