using RandPlay.App.Localization;
using RandPlay.Core.Settings;

namespace RandPlay.App.Services;

/// <summary>
/// 把快捷键的修饰键集合与规范按键名称（功能规格 §6.3）拼成用户可见的组合（FR-8.2）：
/// 修饰键按 Ctrl、Shift、Alt、Win 的固定顺序用 <c>+</c> 连接，最后是普通键。
/// 名称取自文案表 <c>Key.*</c>，随界面语言变化；字母、数字、F 键直接用规范名称本身
/// （数字 <c>D0</c>–<c>D9</c> 显示为其数字）。
/// </summary>
internal static class HotkeyDisplay
{
    public static string Format(LocalizationService localization, HotkeySettings hotkey)
        => Format(localization, hotkey.Modifiers, hotkey.Key);

    public static string Format(LocalizationService localization, HotkeyModifiers modifiers, string key)
    {
        // 防御：未设置按键的调用方各自走 NotSet 分支；兜底返回空串，不产出尾随 "+"。
        if (string.IsNullOrEmpty(key))
        {
            return string.Empty;
        }

        List<string> parts = [];
        if ((modifiers & HotkeyModifiers.Control) != 0)
        {
            parts.Add(localization[LocKeys.KeyCtrl]);
        }

        if ((modifiers & HotkeyModifiers.Shift) != 0)
        {
            parts.Add(localization[LocKeys.KeyShift]);
        }

        if ((modifiers & HotkeyModifiers.Alt) != 0)
        {
            parts.Add(localization[LocKeys.KeyAlt]);
        }

        if ((modifiers & HotkeyModifiers.Win) != 0)
        {
            parts.Add(localization[LocKeys.KeyWin]);
        }

        parts.Add(KeyName(localization, key));
        return string.Join("+", parts);
    }

    /// <summary>普通键的显示名：特殊键取 <c>Key.*</c>，其余（字母、数字、F 键）用规范名称本身。</summary>
    private static string KeyName(LocalizationService localization, string key) => key switch
    {
        "Space" => localization[LocKeys.KeySpace],
        "Return" => localization[LocKeys.KeyReturn],
        "Escape" => localization[LocKeys.KeyEscape],
        "Tab" => localization[LocKeys.KeyTab],
        "Back" => localization[LocKeys.KeyBack],
        "Delete" => localization[LocKeys.KeyDelete],
        "Insert" => localization[LocKeys.KeyInsert],
        "Home" => localization[LocKeys.KeyHome],
        "End" => localization[LocKeys.KeyEnd],
        "PageUp" => localization[LocKeys.KeyPageUp],
        "PageDown" => localization[LocKeys.KeyPageDown],
        "Up" => localization[LocKeys.KeyUp],
        "Down" => localization[LocKeys.KeyDown],
        "Left" => localization[LocKeys.KeyLeft],
        "Right" => localization[LocKeys.KeyRight],
        // 数字存储名为 D0–D9（§6.3），显示为其数字本身。
        _ when key.Length == 2 && key[0] == 'D' && key[1] is >= '0' and <= '9' => key[1].ToString(),
        _ => key,
    };
}
