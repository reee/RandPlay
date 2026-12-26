using RandPlay.Core.Settings;
using Xunit;

namespace RandPlay.Core.Tests;

/// <summary>§6.3 按键名称清单与规范化：核心层只认这份清单，读写都规范为精确拼写。</summary>
public sealed class HotkeyKeyNamesTests
{
    // 清单规模：26 个字母 + 10 个数字键 + 24 个功能键 + 15 个特殊键，内容与规格逐项对应。
    [Fact]
    public void All_ContainsExactlyTheSpecInventory()
    {
        Assert.Equal(75, HotkeyKeyNames.All.Count);
        Assert.All(HotkeyKeyNames.All, name => Assert.Equal(name.Trim(), name));
        Assert.Equal(HotkeyKeyNames.All.Distinct(StringComparer.OrdinalIgnoreCase).Count(), HotkeyKeyNames.All.Count);

        string[] sample =
        [
            "A", "M", "Z", "D0", "D5", "D9", "F1", "F12", "F24",
            "Space", "Return", "Escape", "Tab", "Back", "Delete", "Insert",
            "Home", "End", "PageUp", "PageDown", "Up", "Down", "Left", "Right",
        ];
        Assert.All(sample, name => Assert.Contains(name, HotkeyKeyNames.All));

        string[] absent = ["D10", "F0", "F25", "A0", "CapsLock", "Ctrl", "Shift", "backspace", " ", ""];
        Assert.All(absent, name => Assert.DoesNotContain(name, HotkeyKeyNames.All));
    }

    // 不区分大小写地匹配清单，并返回规范拼写；空 / 全空白表示未设置，同样算成功。
    [Theory]
    [InlineData("a", "A")]
    [InlineData(" Z ", "Z")]
    [InlineData("d0", "D0")]
    [InlineData("D9", "D9")]
    [InlineData("f12", "F12")]
    [InlineData("F24", "F24")]
    [InlineData("pageup", "PageUp")]
    [InlineData(" pagedown ", "PageDown")]
    [InlineData("RIGHT", "Right")]
    [InlineData("space", "Space")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData(null, "")]
    public void TryNormalize_KnownNames_ReturnsCanonicalSpelling(string? input, string expected)
    {
        Assert.True(HotkeyKeyNames.TryNormalize(input, out string normalized));
        Assert.Equal(expected, normalized);
    }

    // 清单外的一切取值都失败，且 normalized 为空串。
    [Theory]
    [InlineData("Bogus")]
    [InlineData("D10")]
    [InlineData("F0")]
    [InlineData("F25")]
    [InlineData("A1")]
    [InlineData("CapsLock")]
    [InlineData("Backspace")]
    [InlineData("Ctrl")]
    [InlineData("page up")]
    [InlineData("1")]
    public void TryNormalize_UnknownNames_FailWithEmptyNormalized(string input)
    {
        Assert.False(HotkeyKeyNames.TryNormalize(input, out string normalized));
        Assert.Equal("", normalized);
    }
}
