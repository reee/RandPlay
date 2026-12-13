using RandPlay.App.Services;
using RandPlay.Core.Settings;
using RandPlay.Platform.Hotkeys;
using Xunit;

namespace RandPlay.App.Tests;

/// <summary>
/// <see cref="HotkeyService"/> 的注册状态机（功能规格 FR-8.8/8.9/8.10/8.14）。
/// 用可注入的假 <see cref="IGlobalHotkeyHandler"/>，不依赖真实 Win32，任何平台都能运行。
/// </summary>
public sealed class HotkeyServiceTests
{
    [Fact]
    public void Startup_EnabledAndSet_Registers_BecomesActive()
    {
        var handler = new FakeHandler();
        using var service = new HotkeyService(handler);

        HotkeyApplyOutcome outcome = service.TryApply(Enabled("R", HotkeyModifiers.Control | HotkeyModifiers.Shift));

        Assert.Equal(HotkeyApplyOutcome.Applied, outcome);
        Assert.Equal(HotkeyStatus.Active, service.Status);
        Assert.Equal("R", handler.RegisteredKey);
    }

    [Fact]
    public void Startup_RegistrationFailsWithoutPrevious_ReportsFailed()
    {
        // FR-8.8：启动时注册失败不弹窗，状态置为 Failed。
        var handler = new FakeHandler { NextRegisterResult = HotkeyRegisterResult.Failed };
        using var service = new HotkeyService(handler);

        HotkeyApplyOutcome outcome = service.TryApply(Enabled("R"));

        Assert.Equal(HotkeyApplyOutcome.Failed, outcome);
        Assert.Equal(HotkeyStatus.Failed, service.Status);
    }

    [Fact]
    public void Startup_Conflict_ReportsConflict()
    {
        var handler = new FakeHandler { NextRegisterResult = HotkeyRegisterResult.Conflict };
        using var service = new HotkeyService(handler);

        HotkeyApplyOutcome outcome = service.TryApply(Enabled("R"));

        Assert.Equal(HotkeyApplyOutcome.Conflict, outcome);
        Assert.Equal(HotkeyStatus.Failed, service.Status);
    }

    [Fact]
    public void Change_Conflict_DoesNotApplyNewAndRestoresPrevious()
    {
        // FR-8.9：注册失败（被占用）不得保存新值，必须恢复旧快捷键及其注册状态。
        var handler = new FakeHandler();
        using var service = new HotkeyService(handler);
        service.TryApply(Enabled("R"));
        handler.NextRegisterResult = HotkeyRegisterResult.Conflict;

        HotkeyApplyOutcome outcome = service.TryApply(Enabled("J"));

        Assert.Equal(HotkeyApplyOutcome.Conflict, outcome);
        // 旧值 R 又被注册回来（失败的注册先把旧的注销了，回滚再注册）。
        Assert.Equal("R", handler.RegisteredKey);
        Assert.Equal(HotkeyStatus.Active, service.Status);
    }

    [Fact]
    public void Change_Success_ReplacesRegistration()
    {
        var handler = new FakeHandler();
        using var service = new HotkeyService(handler);
        service.TryApply(Enabled("R"));

        HotkeyApplyOutcome outcome = service.TryApply(Enabled("J"));

        Assert.Equal(HotkeyApplyOutcome.Applied, outcome);
        Assert.Equal("J", handler.RegisteredKey);
        Assert.Equal(HotkeyStatus.Active, service.Status);
    }

    [Fact]
    public void Disable_Unregisters_AndStatusDisabled()
    {
        // FR-8.10：禁用时注销快捷键，状态栏显示已禁用。
        var handler = new FakeHandler();
        using var service = new HotkeyService(handler);
        service.TryApply(Enabled("R"));

        HotkeyApplyOutcome outcome = service.TryApply(new HotkeySettings { Enabled = false, Key = "R" });

        Assert.Equal(HotkeyApplyOutcome.Applied, outcome);
        Assert.True(handler.UnregisteredCalled);
        Assert.Null(handler.RegisteredKey);
        Assert.Equal(HotkeyStatus.Disabled, service.Status);
    }

    [Fact]
    public void EnabledButKeyUnset_LeavesNotSet()
    {
        // FR-8.8 只要求“已启用且已设置”时注册；未设置则不注册。
        var handler = new FakeHandler();
        using var service = new HotkeyService(handler);

        HotkeyApplyOutcome outcome = service.TryApply(new HotkeySettings { Enabled = true, Key = "" });

        Assert.Equal(HotkeyApplyOutcome.Applied, outcome);
        Assert.Null(handler.RegisteredKey);
        Assert.Equal(HotkeyStatus.NotSet, service.Status);
    }

    [Fact]
    public void Triggered_ForwardsToSubscribers()
    {
        // FR-8.12 链路的服务侧：平台层触发要原样转出去。
        var handler = new FakeHandler();
        using var service = new HotkeyService(handler);
        int fired = 0;
        service.Triggered += (_, _) => fired++;

        handler.RaiseTriggered();

        Assert.Equal(1, fired);
    }

    [Fact]
    public void StatusChanged_FiresWhenStatusChanges()
    {
        var handler = new FakeHandler();
        using var service = new HotkeyService(handler);
        int changes = 0;
        service.StatusChanged += (_, _) => changes++;

        service.TryApply(Enabled("R"));

        Assert.Equal(1, changes);
    }

    [Fact]
    public void Dispose_DisposesHandler()
    {
        // FR-8.14：退出时注销快捷键。
        var handler = new FakeHandler();
        new HotkeyService(handler).Dispose();
        Assert.True(handler.DisposeCalled);
    }

    private static HotkeySettings Enabled(string key, HotkeyModifiers modifiers = HotkeyModifiers.Control | HotkeyModifiers.Shift)
        => new() { Enabled = true, Key = key, Modifiers = modifiers };

    /// <summary>可注入的假处理器：记录注册 / 注销；<see cref="NextRegisterResult"/> 只影响下一次注册。</summary>
    private sealed class FakeHandler : IGlobalHotkeyHandler
    {
        public string? RegisteredKey { get; private set; }

        /// <summary>让下一次注册返回指定结果（用于模拟被占用 / 失败）；用一次后自动清空。</summary>
        public HotkeyRegisterResult? NextRegisterResult { get; set; }

        public bool UnregisteredCalled { get; private set; }

        public bool DisposeCalled { get; private set; }

        public event EventHandler? Triggered;

        public void RaiseTriggered() => Triggered?.Invoke(this, EventArgs.Empty);

        public HotkeyRegisterResult TryRegister(HotkeySettings hotkey)
        {
            // 与真实 Windows 处理器一致：注册新值前先释放旧的，失败后 RegisteredKey 变空。
            RegisteredKey = null;
            HotkeyRegisterResult result = NextRegisterResult ?? HotkeyRegisterResult.Success;
            NextRegisterResult = null;
            if (result == HotkeyRegisterResult.Success)
            {
                RegisteredKey = hotkey.Key;
            }

            return result;
        }

        public void Unregister()
        {
            RegisteredKey = null;
            UnregisteredCalled = true;
        }

        public void Dispose() => DisposeCalled = true;
    }
}
