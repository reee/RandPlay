namespace RandPlay.Platform;

/// <summary>操作的触发来源（功能规格 FR-4.1 的三种触发方式）。</summary>
public enum TriggerSource
{
    /// <summary>界面点击：主窗口本来就在前台，不需要也不应发激活请求。</summary>
    UiClick,

    /// <summary>全局快捷键触发（FR-8.12，仅 Windows 存在此来源）。</summary>
    Hotkey,

    /// <summary>第二实例命令行转发：<c>--open-random</c> 或无参激活（FR-9.2）。</summary>
    CommandForward,
}

/// <summary>
/// FR-4.7：某个触发来源在当前会话下是否应请求把主窗口带到前台。
/// Wayland 会话（含 X11 后端回退跑在 Wayland 上时）下后台触发不发激活请求：
/// 合成器接受激活意味着"聚焦 + 切到窗口所在工作区"，会把用户从当前工作区切走，
/// 之后打开的查看器窗口随之落到 RandPlay 的工作区（调研：docs/research/workspace-placement.md）。
/// Windows 与纯 X11 桌面保持尝试带到前台。
/// </summary>
public static class ForegroundPolicy
{
    public static bool ShouldRequestActivation(bool isWaylandSession, TriggerSource source)
        => (source is TriggerSource.Hotkey or TriggerSource.CommandForward) && !isWaylandSession;
}
