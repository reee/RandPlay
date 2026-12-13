using RandPlay.Core.Settings;

namespace RandPlay.Platform.Hotkeys;

/// <summary>
/// 非 Windows 的空实现：什么都不注册，也永远不会触发（Linux 走功能规格 §5.8.4 的外部快捷键路线）。
/// 注册一律报告失败——它没有注册任何东西，谎报成功会让状态机显示“已生效”。界面层按平台选取文案
/// （<c>MainViewModel.HotkeyStatusKey</c> 在非 Windows 一律显示外部快捷键说明），Failed 状态不外露。
/// </summary>
internal sealed class NoOpGlobalHotkeyHandler : IGlobalHotkeyHandler
{
    // 永远不会触发，事件只保留空访问器。
    public event EventHandler? Triggered
    {
        add { }
        remove { }
    }

    public HotkeyRegisterResult TryRegister(HotkeySettings hotkey) => HotkeyRegisterResult.Failed;

    public void Unregister()
    {
    }

    public void Dispose()
    {
    }
}
