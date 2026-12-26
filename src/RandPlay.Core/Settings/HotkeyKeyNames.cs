namespace RandPlay.Core.Settings;

/// <summary>
/// 功能规格 §6.3 的按键名称清单：核心层唯一认可的规范拼写。
/// 名称与平台键码的映射属于 <c>RandPlay.Platform</c> / <c>RandPlay.App</c>，这里只管名称本身。
/// </summary>
public static class HotkeyKeyNames
{
    private static readonly string[] Names = BuildNames();

    // 不区分大小写的"输入 → 规范拼写"查找表；清单里没有大小写重复的名称。
    private static readonly Dictionary<string, string> Canonical = Names.ToDictionary(
        name => name,
        StringComparer.OrdinalIgnoreCase);

    /// <summary>§6.3 完整清单的规范拼写，顺序与规格一致。</summary>
    public static IReadOnlyList<string> All => Names;

    /// <summary>
    /// 把输入规范为清单中的精确拼写：去掉首尾空白；空（或全空白）表示未设置，返回 <c>true</c> 且
    /// <paramref name="normalized"/> 为空串；与清单不区分大小写地匹配时返回规范拼写；其余一律返回
    /// <c>false</c> 且 <paramref name="normalized"/> 为空串。
    /// </summary>
    public static bool TryNormalize(string? input, out string normalized)
    {
        string trimmed = (input ?? "").Trim();
        if (trimmed.Length == 0)
        {
            normalized = "";
            return true;
        }

        if (Canonical.TryGetValue(trimmed, out string? canonical))
        {
            normalized = canonical;
            return true;
        }

        normalized = "";
        return false;
    }

    private static string[] BuildNames()
    {
        var names = new List<string>();
        for (char letter = 'A'; letter <= 'Z'; letter++)
        {
            names.Add(letter.ToString());
        }

        for (int digit = 0; digit <= 9; digit++)
        {
            names.Add($"D{digit}");
        }

        for (int function = 1; function <= 24; function++)
        {
            names.Add($"F{function}");
        }

        names.AddRange(
        [
            "Space", "Return", "Escape", "Tab", "Back", "Delete", "Insert", "Home", "End",
            "PageUp", "PageDown", "Up", "Down", "Left", "Right",
        ]);

        return [.. names];
    }
}
