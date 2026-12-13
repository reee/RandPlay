using RandPlay.Core.Settings;
using RandPlay.Platform.Hotkeys;
using Xunit;

namespace RandPlay.App.Tests;

/// <summary>
/// 规范按键名称（功能规格 §6.3）→ Win32 虚拟键码与修饰键 → MOD_* 位的映射表。
/// 纯函数，任何平台（含 Linux CI）都能执行。
/// </summary>
public static class HotkeyKeyMapTests
{
    [Theory]
    // 字母 A–Z；名称不区分大小写（§6.3）
    [InlineData("A", 0x41)]
    [InlineData("R", 0x52)]
    [InlineData("r", 0x52)]
    [InlineData("z", 0x5A)]
    // 数字 D0–D9
    [InlineData("D0", 0x30)]
    [InlineData("d5", 0x35)]
    [InlineData("D9", 0x39)]
    // F1–F24
    [InlineData("F1", 0x70)]
    [InlineData("f12", 0x7B)]
    [InlineData("F24", 0x87)]
    // 特殊键
    [InlineData("Space", 0x20)]
    [InlineData("Return", 0x0D)]
    [InlineData("Escape", 0x1B)]
    [InlineData("Tab", 0x09)]
    [InlineData("Back", 0x08)]
    [InlineData("Delete", 0x2E)]
    [InlineData("Insert", 0x2D)]
    [InlineData("Home", 0x24)]
    [InlineData("End", 0x23)]
    [InlineData("PageUp", 0x21)]
    [InlineData("PageDown", 0x22)]
    [InlineData("Left", 0x25)]
    [InlineData("Up", 0x26)]
    [InlineData("Right", 0x27)]
    [InlineData("Down", 0x28)]
    public static void SpecKeyNames_MapToVirtualKeyCodes(string key, ushort expected)
    {
        Assert.True(HotkeyKeyMap.TryGetVirtualKey(key, out ushort actual));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    // 数字的规范名称是 D9，而不是裸数字
    [InlineData("9")]
    [InlineData("F0")]
    [InlineData("F25")]
    [InlineData("F99")]
    // F 键只接受规范写法（§6.3）：F + 1~2 位、首位非 0
    [InlineData("F07")]
    [InlineData("F007")]
    [InlineData("F-1")]
    // 修饰键本身不能作普通键（FR-8.1）
    [InlineData("Control")]
    [InlineData("Shift")]
    [InlineData("Win")]
    [InlineData("Foo")]
    [InlineData("€")]
    public static void Names_OutsideTheSpec_AreNotMapped(string? key)
        => Assert.False(HotkeyKeyMap.TryGetVirtualKey(key, out _));

    [Theory]
    [InlineData(HotkeyModifiers.None, 0u)]
    [InlineData(HotkeyModifiers.Control, HotkeyKeyMap.ModControl)]
    [InlineData(HotkeyModifiers.Shift, HotkeyKeyMap.ModShift)]
    [InlineData(HotkeyModifiers.Alt, HotkeyKeyMap.ModAlt)]
    [InlineData(HotkeyModifiers.Win, HotkeyKeyMap.ModWin)]
    [InlineData(
        HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift | HotkeyModifiers.Win,
        HotkeyKeyMap.ModControl | HotkeyKeyMap.ModAlt | HotkeyKeyMap.ModShift | HotkeyKeyMap.ModWin)]
    public static void Modifiers_MapToWin32Bits(HotkeyModifiers modifiers, uint expected)
        => Assert.Equal(expected, HotkeyKeyMap.ToModifierMask(modifiers));

    // FR-8.11：注册掩码必须带 MOD_NOREPEAT，按住不放只触发一次。
    [Fact]
    public static void TryResolve_DefaultHotkey_MaskCarriesNoRepeat()
    {
        Assert.True(HotkeyKeyMap.TryResolve(new HotkeySettings(), out ushort virtualKey, out uint mask));
        Assert.Equal((ushort)0x52, virtualKey);
        Assert.Equal(HotkeyKeyMap.ModControl | HotkeyKeyMap.ModShift | HotkeyKeyMap.ModNoRepeat, mask);
    }

    [Fact]
    public static void TryResolve_RejectsUnsetOrUnmappableKey()
    {
        Assert.False(HotkeyKeyMap.TryResolve(new HotkeySettings { Key = "" }, out _, out _));
        Assert.False(HotkeyKeyMap.TryResolve(new HotkeySettings { Key = "Control" }, out _, out _));
    }

    // FR-8.1：全局热键必须带修饰键，空修饰键在契约层被拒绝（上游已校验，这里兜底）。
    [Theory]
    [InlineData(HotkeyModifiers.None, false)]
    [InlineData(HotkeyModifiers.Control, true)]
    [InlineData(HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift | HotkeyModifiers.Win, true)]
    public static void TryResolve_RequiresAtLeastOneModifier(HotkeyModifiers modifiers, bool expected)
        => Assert.Equal(
            expected,
            HotkeyKeyMap.TryResolve(new HotkeySettings { Key = "R", Modifiers = modifiers }, out _, out _));
}
