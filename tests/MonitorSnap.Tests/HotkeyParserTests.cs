using System.Windows.Input;
using MonitorSnap;
using Xunit;

namespace MonitorSnap.Tests;

public class HotkeyParserTests
{
    [Fact]
    public void TryParseHotkey_DefaultAltQ_Succeeds()
    {
        bool ok = HotkeyManager.TryParseHotkey("Alt+Q", out uint mods, out uint vk, out string error);

        Assert.True(ok, error);
        Assert.Equal(0x0001u, mods);
        Assert.Equal((uint)'Q', vk);
    }

    [Fact]
    public void TryParseHotkey_MultipleModifiersWithWhitespaceAndCase_Succeeds()
    {
        bool ok = HotkeyManager.TryParseHotkey("  ctrl + shift + alt + f12 ", out uint mods, out uint vk, out string error);

        Assert.True(ok, error);
        Assert.Equal(0x0001u | 0x0002u | 0x0004u, mods);
        Assert.Equal(0x7Bu, vk);
    }

    [Theory]
    [InlineData("Win+Backtick", 0x0008u, 0xC0u)]
    [InlineData("Alt+Space", 0x0001u, 0x20u)]
    [InlineData("Ctrl+Right", 0x0002u, 0x27u)]
    [InlineData("Alt+NumPad4", 0x0001u, 0x64u)]
    [InlineData("Alt+0x51", 0x0001u, 0x51u)]
    public void TryParseHotkey_SpecialOemNumPadAndHexKeys_Succeed(string input, uint expectedMods, uint expectedVk)
    {
        bool ok = HotkeyManager.TryParseHotkey(input, out uint mods, out uint vk, out string error);

        Assert.True(ok, error);
        Assert.Equal(expectedMods, mods);
        Assert.Equal(expectedVk, vk);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Q")]
    [InlineData("Alt")]
    [InlineData("Alt+Ctrl")]
    [InlineData("Alt+UnknownKey")]
    [InlineData("Alt+Q+W")]
    public void TryParseHotkey_InvalidInputs_Fail(string input)
    {
        bool ok = HotkeyManager.TryParseHotkey(input, out _, out _, out string error);

        Assert.False(ok);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Theory]
    [InlineData(ModifierKeys.Alt, Key.Q, "Alt+Q")]
    [InlineData(ModifierKeys.Control | ModifierKeys.Shift, Key.Space, "Ctrl+Shift+Space")]
    [InlineData(ModifierKeys.Windows, Key.F1, "Win+F1")]
    [InlineData(ModifierKeys.Alt, Key.Oem3, "Alt+Backtick")]
    [InlineData(ModifierKeys.Alt, Key.NumPad1, "Alt+NumPad1")]
    public void TryFormatFromWpfKey_ValidCombinations_ReturnCanonicalText(ModifierKeys mods, Key key, string expected)
    {
        bool ok = HotkeyManager.TryFormatFromWpfKey(mods, key, out string formatted);

        Assert.True(ok);
        Assert.Equal(expected, formatted);
    }

    [Theory]
    [InlineData(ModifierKeys.Alt, Key.LeftAlt)]
    [InlineData(ModifierKeys.Control, Key.LeftCtrl)]
    [InlineData(ModifierKeys.None, Key.Q)]
    [InlineData(ModifierKeys.None, Key.None)]
    public void TryFormatFromWpfKey_BareModifierOrNoModifier_Fails(ModifierKeys mods, Key key)
    {
        bool ok = HotkeyManager.TryFormatFromWpfKey(mods, key, out string formatted);

        Assert.False(ok);
        Assert.Equal(string.Empty, formatted);
    }

    [Fact]
    public void GetKeyDisplayLabel_FormatsModifiersAndNumPad()
    {
        Assert.Equal("Ctrl", HotkeyManager.GetKeyDisplayLabel("CONTROL"));
        Assert.Equal("Win", HotkeyManager.GetKeyDisplayLabel("Windows"));
        Assert.Equal("Alt", HotkeyManager.GetKeyDisplayLabel("ALT"));
        Assert.Equal("Num 4", HotkeyManager.GetKeyDisplayLabel("NumPad4"));
        Assert.Equal("Q", HotkeyManager.GetKeyDisplayLabel("Q"));
    }
}
