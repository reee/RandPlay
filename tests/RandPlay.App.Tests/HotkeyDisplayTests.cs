using RandPlay.App.Localization;
using RandPlay.App.Services;
using RandPlay.Core.Settings;
using Xunit;

namespace RandPlay.App.Tests;

/// <summary>
/// 快捷键显示格式（功能规格 FR-8.2）：修饰键按 Ctrl、Shift、Alt、Win 的固定顺序，特殊键取 <c>Key.*</c>，
/// 数字显示为其数字本身。取进程内唯一的文案表，故与切语言的测试串行。
/// </summary>
[Collection("Localization")]
public sealed class HotkeyDisplayTests
{
    [Fact]
    public void Format_AlwaysOrdersCtrlShiftAltWin()
    {
        LocalizationService localization = LocalizationService.Instance;

        // 传入顺序打乱的修饰键，输出仍按固定顺序（FR-8.2）。
        string actual = HotkeyDisplay.Format(
            localization,
            HotkeyModifiers.Win | HotkeyModifiers.Alt | HotkeyModifiers.Shift | HotkeyModifiers.Control,
            "R");

        string expected = string.Join("+",
            localization[LocKeys.KeyCtrl],
            localization[LocKeys.KeyShift],
            localization[LocKeys.KeyAlt],
            localization[LocKeys.KeyWin],
            "R");
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Format_PutsCtrlBeforeWin()
    {
        LocalizationService localization = LocalizationService.Instance;

        string actual = HotkeyDisplay.Format(localization, HotkeyModifiers.Win | HotkeyModifiers.Control, "A");

        Assert.Equal(
            string.Join("+", localization[LocKeys.KeyCtrl], localization[LocKeys.KeyWin], "A"),
            actual);
    }

    [Fact]
    public void Format_SpecialKeyUsesTheLocalizedKeyName()
    {
        LocalizationService localization = LocalizationService.Instance;

        string actual = HotkeyDisplay.Format(localization, HotkeyModifiers.Control, "Space");

        Assert.Equal(string.Join("+", localization[LocKeys.KeyCtrl], localization[LocKeys.KeySpace]), actual);
    }

    [Fact]
    public void Format_DigitsShowAsTheirDigit()
    {
        LocalizationService localization = LocalizationService.Instance;

        Assert.Equal(
            string.Join("+", localization[LocKeys.KeyCtrl], "5"),
            HotkeyDisplay.Format(localization, HotkeyModifiers.Control, "D5"));
    }

    [Fact]
    public void Format_EmptyKey_ReturnsEmpty()
    {
        // 未设置按键时不得产出带尾随 "+" 的半成品（调用方本应走 NotSet 分支，这里是兜底）。
        LocalizationService localization = LocalizationService.Instance;

        Assert.Equal(string.Empty, HotkeyDisplay.Format(localization, HotkeyModifiers.Control, ""));
        Assert.Equal(string.Empty, HotkeyDisplay.Format(localization, HotkeyModifiers.None, ""));
    }

    [Fact]
    public void Format_LettersAndFunctionKeysUseTheCanonicalName()
    {
        LocalizationService localization = LocalizationService.Instance;
        string ctrl = localization[LocKeys.KeyCtrl];

        Assert.Equal(ctrl + "+R", HotkeyDisplay.Format(localization, HotkeyModifiers.Control, "R"));
        Assert.Equal(ctrl + "+F12", HotkeyDisplay.Format(localization, HotkeyModifiers.Control, "F12"));
    }
}
