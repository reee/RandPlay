using RandPlay.App.Services;
using RandPlay.Core.Settings;
using Xunit;

namespace RandPlay.App.Tests;

/// <summary>
/// 录制态按键的纯判定（功能规格 FR-8.1、FR-8.4、FR-8.5）。参数是 Avalonia 按键名与已按住的修饰键，
/// 不依赖界面框架。
/// </summary>
public sealed class HotkeyRecordingTests
{
    [Fact]
    public void EscapeAlone_CancelsRecording()
        => Assert.Equal(HotkeyRecording.Outcome.Cancel, HotkeyRecording.Classify("Escape", HotkeyModifiers.None));

    // 带修饰键的 Esc 作为普通键参与组合，规范键名为 Escape（FR-8.4）。
    [Theory]
    [InlineData(HotkeyModifiers.Control)]
    [InlineData(HotkeyModifiers.Control | HotkeyModifiers.Shift)]
    public void EscapeWithAModifier_IsAComboNotACancel(HotkeyModifiers held)
        => Assert.Equal(HotkeyRecording.Outcome.Complete, HotkeyRecording.Classify("Escape", held));

    [Theory]
    [InlineData("Back")]
    [InlineData("Delete")]
    public void BackOrDelete_AloneClears(string keyName)
        => Assert.Equal(HotkeyRecording.Outcome.Clear, HotkeyRecording.Classify(keyName, HotkeyModifiers.None));

    [Fact]
    public void BackWithAModifier_IsAComboNotAClear()
        => Assert.Equal(HotkeyRecording.Outcome.Complete, HotkeyRecording.Classify("Back", HotkeyModifiers.Control));

    [Theory]
    [InlineData("LeftCtrl", HotkeyModifiers.None)]
    [InlineData("LeftCtrl", HotkeyModifiers.Control)]
    [InlineData("LWin", HotkeyModifiers.Control)]
    [InlineData("LeftShift", HotkeyModifiers.Shift)]
    public void ModifierKeyAlone_IsIgnored(string keyName, HotkeyModifiers held)
        => Assert.Equal(HotkeyRecording.Outcome.Ignore, HotkeyRecording.Classify(keyName, held));

    [Theory]
    [InlineData("R")]
    [InlineData("Space")]
    [InlineData("D5")]
    public void NormalKeyWithoutModifier_IsRejected(string keyName)
        => Assert.Equal(HotkeyRecording.Outcome.Invalid, HotkeyRecording.Classify(keyName, HotkeyModifiers.None));

    [Theory]
    [InlineData("R", HotkeyModifiers.Control)]
    [InlineData("R", HotkeyModifiers.Control | HotkeyModifiers.Shift)]
    [InlineData("F5", HotkeyModifiers.Alt)]
    [InlineData("D1", HotkeyModifiers.Win)]
    public void NormalKeyWithAtLeastOneModifier_Completes(string keyName, HotkeyModifiers held)
        => Assert.Equal(HotkeyRecording.Outcome.Complete, HotkeyRecording.Classify(keyName, held));

    [Theory]
    [InlineData("OemQuestion", HotkeyModifiers.None)]
    [InlineData("OemQuestion", HotkeyModifiers.Control)]
    public void UnmappableKey_IsIgnored(string keyName, HotkeyModifiers held)
        => Assert.Equal(HotkeyRecording.Outcome.Ignore, HotkeyRecording.Classify(keyName, held));

    [Theory]
    [InlineData("Enter", "Return")]
    [InlineData("Return", "Return")]
    [InlineData("Escape", "Escape")]
    [InlineData("Space", "Space")]
    [InlineData("PageUp", "PageUp")]
    [InlineData("A", "A")]
    [InlineData("D5", "D5")]
    [InlineData("F24", "F24")]
    [InlineData("LeftCtrl", null)]
    [InlineData("OemQuestion", null)]
    public void ToCanonicalName_MapsToSpecNames(string keyName, string? expected)
        => Assert.Equal(expected, HotkeyRecording.ToCanonicalName(keyName));

    [Theory]
    [InlineData("LeftCtrl")]
    [InlineData("RightAlt")]
    [InlineData("LWin")]
    [InlineData("RWin")]
    public void IsModifierKeyName_RecognisesTheEightModifiers(string keyName)
        => Assert.True(HotkeyRecording.IsModifierKeyName(keyName));
}
