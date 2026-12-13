using RandPlay.Core.Settings;

namespace RandPlay.Platform.Hotkeys;

/// <summary>
/// 全局快捷键的注册与触发（功能规格 §5.8.3）。实例同一时刻只持有一条热键：
/// <see cref="TryRegister"/> 会先释放旧的一条，再注册新的；未注册时 <see cref="Unregister"/> 是空操作。
/// 实现要么与创建窗口的线程绑定（Windows），要么什么都不做（其它平台，Linux 走 §5.8.4 的外部快捷键路线）。
/// </summary>
public interface IGlobalHotkeyHandler : IDisposable
{
    /// <summary>
    /// 热键被按下时触发。在实现方的监听线程上调用（Windows 上即消息线程），
    /// 订阅方负责切回自己的线程。
    /// </summary>
    event EventHandler? Triggered;

    /// <summary>注册（替换）当前热键；已禁用或按键未设置时应由调用方先排除。</summary>
    HotkeyRegisterResult TryRegister(HotkeySettings hotkey);

    /// <summary>注销当前热键（FR-8.10、FR-8.14）。</summary>
    void Unregister();
}
