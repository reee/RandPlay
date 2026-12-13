namespace RandPlay.Platform.Hotkeys;

/// <summary>
/// 一次热键注册的结果。功能规格 FR-8.9 要求区分“已被占用”（<c>Conflict</c>，提示换键）
/// 与无法确定原因的失败（<c>Failed</c>）。
/// </summary>
public enum HotkeyRegisterResult
{
    /// <summary>注册成功。</summary>
    Success,

    /// <summary>这组按键已被其它程序注册（Windows 的 <c>ERROR_HOTKEY_ALREADY_REGISTERED</c>）。</summary>
    Conflict,

    /// <summary>注册失败，原因无法确定（按键无法映射、系统拒绝等）。</summary>
    Failed,
}
