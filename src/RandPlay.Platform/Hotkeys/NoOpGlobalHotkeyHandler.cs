using RandPlay.Core.Settings;

namespace RandPlay.Platform.Hotkeys;

/// <summary>非 Windows 的空实现：什么都不注册，也永远不会触发（Linux 走功能规格 §5.8.4 的外部快捷键路线）。</summary>
internal sealed class NoOpGlobalHotkeyHandler : IGlobalHotkeyHandler
{
    // 永远不会触发，事件只保留空访问器。
    public event EventHandler? Triggered
    {
        add { }
        remove { }
    }

    public HotkeyRegisterResult TryRegister(HotkeySettings hotkey) => HotkeyRegisterResult.Success;

    public void Unregister()
    {
    }

    public void Dispose()
    {
    }
}
