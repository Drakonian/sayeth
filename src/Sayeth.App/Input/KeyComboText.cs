using System.Runtime.InteropServices;
using System.Text;
using Sayeth.Core.Config;

namespace Sayeth.App.Input;

internal static class KeyComboText
{
    private const int Pause = 0xE11D;
    private const int NumLock = 0x45;
    private const int ExtendedKey = 1 << 24;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetKeyNameText(int lParam, StringBuilder name, int size);

    /// <summary>The combination as printed on the keyboard, such as "Ctrl + F9".</summary>
    public static string Describe(KeyCombo combo)
    {
        var parts = Enum.GetValues<KeyModifiers>()
            .Where(m => m != KeyModifiers.None && combo.Modifiers.HasFlag(m))
            .Select(m => m.ToString())
            .Append(KeyName(combo.ScanCode));
        return string.Join(" + ", parts);
    }

    private static string KeyName(int scanCode)
    {
        // Window messages, which this function goes by, number these two keys differently from raw input
        var lParam = scanCode switch
        {
            Pause => NumLock << 16,
            NumLock => NumLock << 16 | ExtendedKey,
            _ => (scanCode & 0xFF) << 16 | (scanCode > 0xFF ? ExtendedKey : 0)
        };
        var name = new StringBuilder(64);
        return GetKeyNameText(lParam, name, name.Capacity) > 0 ? name.ToString() : $"Key {scanCode:X}";
    }
}
