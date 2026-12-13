using RandPlay.Core.Settings;

namespace RandPlay.App.Services;

/// <summary>
/// 录制态下单个按键事件的判定（功能规格 FR-8.1、FR-8.4、FR-8.5）。纯函数，只处理字符串与
/// 修饰键集合，不依赖界面框架：界面层把 Avalonia 的 <c>Key</c> 与 <c>KeyModifiers</c> 换算成
/// 按键名称与 <see cref="HotkeyModifiers"/> 后调用 <see cref="Classify"/>。
/// </summary>
internal static class HotkeyRecording
{
    /// <summary>录制态下一次按键的结局。</summary>
    public enum Outcome
    {
        /// <summary>不接受，也不提示（如只按了修饰键、或按了不可注册的键）。</summary>
        Ignore,

        /// <summary>不满足 FR-8.1（有普通键但没有修饰键）：拒绝并给出提示，留在录制态。</summary>
        Invalid,

        /// <summary>满足 FR-8.1：完成录制（普通键名称见 <see cref="ToCanonicalName"/>）。</summary>
        Complete,

        /// <summary>按 Esc：取消录制，恢复录制前的值（FR-8.4）。</summary>
        Cancel,

        /// <summary>按 Backspace 或 Delete（不带修饰键）：清为“未设置”（FR-8.4）。</summary>
        Clear,
    }

    /// <param name="keyName">按下键的名称（Avalonia <c>Key.ToString()</c> 的结果）。</param>
    /// <param name="held">按下该键时已按住的修饰键。</param>
    public static Outcome Classify(string keyName, HotkeyModifiers held)
    {
        // 不带修饰键的 Esc 取消录制；带修饰键的 Esc 作为普通键参与组合（FR-8.4）。
        if (keyName == "Escape" && held == HotkeyModifiers.None)
        {
            return Outcome.Cancel;
        }

        // 单独按 Backspace / Delete 清除快捷键；带修饰键时它作为普通键参与组合。
        if (held == HotkeyModifiers.None && (keyName == "Back" || keyName == "Delete"))
        {
            return Outcome.Clear;
        }

        // 只按了修饰键本身：不构成快捷键，也不提示，继续等待普通键。
        if (IsModifierKeyName(keyName))
        {
            return Outcome.Ignore;
        }

        // 到这里是一个非修饰键的普通键。
        if (ToCanonicalName(keyName) is null)
        {
            return Outcome.Ignore;
        }

        // FR-8.1：至少要有一个修饰键；否则拒绝（P-G4）。
        return held == HotkeyModifiers.None ? Outcome.Invalid : Outcome.Complete;
    }

    /// <summary>这个键本身是不是修饰键（Avalonia 报告为 <c>LeftCtrl</c> 等）。</summary>
    public static bool IsModifierKeyName(string keyName) => keyName switch
    {
        "LeftCtrl" or "RightCtrl" or "LeftShift" or "RightShift"
            or "LeftAlt" or "RightAlt" or "LWin" or "RWin" => true,
        _ => false,
    };

    /// <summary>
    /// Avalonia 按键名称 → 功能规格 §6.3 的规范名称；不在可注册集合内时返回 <c>null</c>。
    /// 可注册集合与 <c>HotkeyKeyMap.TryGetVirtualKey</c> 一致：字母、数字、F1–F24 与列出的特殊键。
    /// </summary>
    public static string? ToCanonicalName(string keyName) => keyName switch
    {
        "Space" => "Space",
        "Return" => "Return",
        "Enter" => "Return", // 小键盘 Enter 归一到 Return
        "Escape" => "Escape",
        "Tab" => "Tab",
        "Back" => "Back",
        "Delete" => "Delete",
        "Insert" => "Insert",
        "Home" => "Home",
        "End" => "End",
        "PageUp" => "PageUp",
        "PageDown" => "PageDown",
        "Up" => "Up",
        "Down" => "Down",
        "Left" => "Left",
        "Right" => "Right",
        _ when IsLetterName(keyName) || IsDigitName(keyName) || IsFunctionName(keyName) => keyName,
        _ => null,
    };

    private static bool IsLetterName(string name) => name.Length == 1 && name[0] is >= 'A' and <= 'Z';

    private static bool IsDigitName(string name) => name.Length == 2 && name[0] == 'D' && name[1] is >= '0' and <= '9';

    private static bool IsFunctionName(string name)
        => name.Length >= 2 && name[0] == 'F' && int.TryParse(name[1..], out int number) && number is >= 1 and <= 24;
}
