using System.Globalization;
using RandPlay.Core.Settings;

namespace RandPlay.Platform.Hotkeys;

/// <summary>
/// 规范按键名称（功能规格 §6.3）与 Win32 虚拟键码、修饰键与 <c>MOD_*</c> 位之间的映射。
/// 纯函数，不触任何原生调用，任何平台都能测试。名称按不区分大小写处理（§6.3）。
/// </summary>
public static class HotkeyKeyMap
{
    // Win32 MOD_* 位（user32 RegisterHotKey）。
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;

    /// <summary>按住不放只触发一次（FR-8.11；Vista 起支持）。</summary>
    public const uint ModNoRepeat = 0x4000;

    /// <summary>修饰键集合 → <c>MOD_ALT/CONTROL/SHIFT/WIN</c> 位（不含 <c>MOD_NOREPEAT</c>）。</summary>
    public static uint ToModifierMask(HotkeyModifiers modifiers)
    {
        uint mask = 0;
        if ((modifiers & HotkeyModifiers.Control) != 0)
        {
            mask |= ModControl;
        }

        if ((modifiers & HotkeyModifiers.Shift) != 0)
        {
            mask |= ModShift;
        }

        if ((modifiers & HotkeyModifiers.Alt) != 0)
        {
            mask |= ModAlt;
        }

        if ((modifiers & HotkeyModifiers.Win) != 0)
        {
            mask |= ModWin;
        }

        return mask;
    }

    /// <summary>
    /// 按键名称 → Win32 虚拟键码。覆盖 §6.3 列出的全部规范名称：字母 <c>A</c>–<c>Z</c>、
    /// 数字 <c>D0</c>–<c>D9</c>、<c>F1</c>–<c>F24</c>、<c>Space</c>、<c>Return</c>、<c>Escape</c>、
    /// <c>Tab</c>、<c>Back</c>、<c>Delete</c>、<c>Insert</c>、<c>Home</c>、<c>End</c>、<c>PageUp</c>、
    /// <c>PageDown</c> 与四个方向键。名称不区分大小写；无法映射时返回 <c>false</c>。
    /// </summary>
    public static bool TryGetVirtualKey(string? key, out ushort virtualKey)
    {
        virtualKey = 0;
        if (string.IsNullOrEmpty(key))
        {
            return false;
        }

        // 单个字母：虚拟键码就是其大写 ASCII 码（VK_A = 0x41）。
        char first = key[0];
        if (key.Length == 1 && (first is >= 'A' and <= 'Z' or >= 'a' and <= 'z'))
        {
            virtualKey = (ushort)char.ToUpperInvariant(first);
            return true;
        }

        switch (key.ToUpperInvariant())
        {
            case "D0": virtualKey = 0x30; return true;
            case "D1": virtualKey = 0x31; return true;
            case "D2": virtualKey = 0x32; return true;
            case "D3": virtualKey = 0x33; return true;
            case "D4": virtualKey = 0x34; return true;
            case "D5": virtualKey = 0x35; return true;
            case "D6": virtualKey = 0x36; return true;
            case "D7": virtualKey = 0x37; return true;
            case "D8": virtualKey = 0x38; return true;
            case "D9": virtualKey = 0x39; return true;
            case "SPACE": virtualKey = 0x20; return true;
            case "RETURN": virtualKey = 0x0D; return true;
            case "ESCAPE": virtualKey = 0x1B; return true;
            case "TAB": virtualKey = 0x09; return true;
            case "BACK": virtualKey = 0x08; return true;
            case "DELETE": virtualKey = 0x2E; return true;
            case "INSERT": virtualKey = 0x2D; return true;
            case "HOME": virtualKey = 0x24; return true;
            case "END": virtualKey = 0x23; return true;
            case "PAGEUP": virtualKey = 0x21; return true;
            case "PAGEDOWN": virtualKey = 0x22; return true;
            case "LEFT": virtualKey = 0x25; return true;
            case "UP": virtualKey = 0x26; return true;
            case "RIGHT": virtualKey = 0x27; return true;
            case "DOWN": virtualKey = 0x28; return true;
        }

        // F1–F24：VK 0x70–0x87。只接受规范名称（§6.3）：F 后 1–2 位十进制、首位非 0，
        // F07、F007 这类非规范写法不接受。
        if ((first == 'F' || first == 'f')
            && key.Length is 2 or 3
            && key[1] != '0'
            && int.TryParse(key.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            && number is >= 1 and <= 24)
        {
            virtualKey = (ushort)(0x70 + number - 1);
            return true;
        }

        return false;
    }

    /// <summary>
    /// 注册决策：快捷键已设置（按键名称非空且可映射）且带至少一个修饰键时给出虚拟键码与完整的
    /// <c>MOD_*</c> 掩码，并自动带上 <c>MOD_NOREPEAT</c>（FR-8.11）。无修饰键的裸键一律拒绝
    /// （FR-8.1：全局热键必须带修饰键）。禁用与否不在此判断——那是调用方的状态机职责。
    /// </summary>
    public static bool TryResolve(HotkeySettings hotkey, out ushort virtualKey, out uint modifierMask)
    {
        modifierMask = 0;
        virtualKey = 0;
        // 上游录制侧已有校验，这里把契约收紧在最后一道关口：裸键不得进入注册。
        if (hotkey.Modifiers == HotkeyModifiers.None || !TryGetVirtualKey(hotkey.Key, out virtualKey))
        {
            return false;
        }

        modifierMask = ToModifierMask(hotkey.Modifiers) | ModNoRepeat;
        return true;
    }
}
