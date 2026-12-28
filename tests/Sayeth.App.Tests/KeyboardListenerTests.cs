using Sayeth.App.Input;
using Sayeth.Core.Config;

namespace Sayeth.App.Tests;

public class KeyboardListenerTests
{
    private const int Up = 1;
    private const int E0 = 2;
    private const int E1 = 4;

    private static KeyStroke? Translate(int makeCode, int flags, int virtualKey, KeyModifiers modifiers = KeyModifiers.None) =>
        KeyboardListener.ToKeyStroke(makeCode, flags, virtualKey, modifiers);

    [Fact]
    public void ScrollLock_IsTheDefaultSkipKey()
    {
        Assert.Equal(new KeyStroke(new SayethConfig().SkipKey, IsDown: true), Translate(0x46, 0, 0x91));
        Assert.Equal(new KeyStroke(new SayethConfig().SkipKey, IsDown: false), Translate(0x46, Up, 0x91));
    }

    [Fact]
    public void SameKey_InAnotherLanguage_GivesTheSameCombo()
    {
        const int qOnQwerty = 0x51, aOnAzerty = 0x41;

        Assert.Equal(
            Translate(0x10, 0, qOnQwerty, KeyModifiers.Ctrl),
            Translate(0x10, 0, aOnAzerty, KeyModifiers.Ctrl));
    }

    [Fact]
    public void PrefixedKeys_DifferFromTheirNumpadTwins()
    {
        var end = Translate(0x4F, E0, 0x23);
        var numpad1 = Translate(0x4F, 0, 0x23);

        Assert.Equal(0xE04F, end?.Key.ScanCode);
        Assert.Equal(0x4F, numpad1?.Key.ScanCode);
    }

    [Fact]
    public void Pause_GivesOneStroke_ThoughItSendsTwoCodes()
    {
        Assert.Equal(0xE11D, Translate(0x1D, E1, 0x13)?.Key.ScanCode);
        Assert.Null(Translate(0x45, 0, 0xFF));
    }

    [Theory]
    [InlineData(0x2A, 0, 0x10)]
    [InlineData(0x1D, E0, 0x11)]
    [InlineData(0x38, 0, 0x12)]
    [InlineData(0x5B, E0, 0x5B)]
    [InlineData(0x36, 0, 0xA1)]
    public void Modifiers_AreNotKeysOfTheirOwn(int makeCode, int flags, int virtualKey) =>
        Assert.Null(Translate(makeCode, flags, virtualKey));

    [Fact]
    public void KeyWithoutScanCode_IsFoundByItsVirtualKey() =>
        Assert.Equal(0x46, Translate(0, 0, 0x91)?.Key.ScanCode);

    [Fact]
    public void Describe_NamesModifiersAndKey()
    {
        const int f9 = 0x43;

        Assert.Equal("F9", KeyComboText.Describe(new KeyCombo(f9)));
        Assert.Equal("Ctrl + Alt + Shift + F9", KeyComboText.Describe(
            new KeyCombo(f9, KeyModifiers.Shift | KeyModifiers.Alt | KeyModifiers.Ctrl)));
    }

    [Fact]
    public void Describe_TellsPauseFromNumLock()
    {
        var pause = KeyComboText.Describe(new KeyCombo(0xE11D));
        var numLock = KeyComboText.Describe(new KeyCombo(0x45));

        Assert.NotEqual(pause, numLock);
        Assert.Contains("num", numLock, StringComparison.OrdinalIgnoreCase);
    }
}
