namespace Sayeth.Core.Config;

[Flags]
public enum KeyModifiers
{
    None = 0,
    Ctrl = 1,
    Alt = 2,
    Shift = 4
}

/// <summary>
/// A key, with the modifiers held down with it. The key is identified by its
/// place on the keyboard, not by its letter or virtual-key code: those change
/// with the input language.
/// </summary>
/// <param name="ScanCode">Scan code, with the 0xE0 or 0xE1 prefix in the high byte where the key has one.</param>
public sealed record KeyCombo(int ScanCode, KeyModifiers Modifiers = KeyModifiers.None)
{
    public static readonly KeyCombo ScrollLock = new(0x46);
}
