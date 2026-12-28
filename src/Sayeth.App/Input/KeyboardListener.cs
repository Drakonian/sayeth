using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Sayeth.Core.Config;

namespace Sayeth.App.Input;

/// <summary>
/// Reports key presses while any program is in front. Uses raw input instead
/// of a registered hotkey: games can switch hotkeys off (RIDEV_NOHOTKEYS), a
/// hotkey no longer reaches the other programs, and its virtual-key code
/// moves to another key when the input language changes.
/// </summary>
internal sealed class KeyboardListener
{
    private const int WmInput = 0x00FF;
    private const uint RidInput = 0x10000003;
    private const uint RidevInputSink = 0x00000100;
    private const ushort UsagePageGeneric = 0x01;
    private const ushort UsageKeyboard = 0x06;

    private const int KeyUp = 1;
    private const int PrefixE0 = 2;
    private const int PrefixE1 = 4;

    private const int VkShift = 0x10;
    private const int VkControl = 0x11;
    private const int VkMenu = 0x12;
    private const int VkLeftWin = 0x5B;
    private const int VkRightWin = 0x5C;
    private const int VkLeftShift = 0xA0;
    private const int VkLeftControl = 0xA2;
    private const int VkRightControl = 0xA3;
    private const int VkRightMenu = 0xA5;
    private const int VkNone = 0xFF;
    private const uint MapVkToScanCodeEx = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice
    {
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public IntPtr Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputHeader
    {
        public uint Type;
        public uint Size;
        public IntPtr Device;
        public IntPtr WParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawKeyboardInput
    {
        public RawInputHeader Header;
        public ushort MakeCode;
        public ushort Flags;
        public ushort Reserved;
        public ushort VKey;
        public uint Message;
        public uint ExtraInformation;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(RawInputDevice[] devices, int count, int size);

    [DllImport("user32.dll")]
    private static extern int GetRawInputData(IntPtr input, uint command, out RawKeyboardInput data, ref int size, int headerSize);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint code, uint mapType);

    private readonly Action<KeyStroke> _onKey;

    public KeyboardListener(HwndSource window, Action<KeyStroke> onKey)
    {
        _onKey = onKey;
        var keyboard = new RawInputDevice
        {
            UsagePage = UsagePageGeneric,
            Usage = UsageKeyboard,
            Flags = RidevInputSink,
            Target = window.Handle
        };
        if (!RegisterRawInputDevices([keyboard], 1, Marshal.SizeOf<RawInputDevice>()))
            throw new Win32Exception();
        window.AddHook(OnMessage);
    }

    private IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != WmInput) return IntPtr.Zero;

        var size = Marshal.SizeOf<RawKeyboardInput>();
        if (GetRawInputData(lParam, RidInput, out var input, ref size, Marshal.SizeOf<RawInputHeader>()) > 0
            && ToKeyStroke(input.MakeCode, input.Flags, input.VKey, HeldModifiers()) is { } stroke)
            _onKey(stroke);
        return IntPtr.Zero;
    }

    /// <summary>Null for modifiers, and for the filler codes some keys send along with their own.</summary>
    internal static KeyStroke? ToKeyStroke(int makeCode, int flags, int virtualKey, KeyModifiers modifiers)
    {
        if (virtualKey is VkNone or VkLeftWin or VkRightWin
            or (>= VkShift and <= VkMenu) or (>= VkLeftShift and <= VkRightMenu))
            return null;

        var prefix = (flags & PrefixE0) != 0 ? 0xE000 : (flags & PrefixE1) != 0 ? 0xE100 : 0;
        // Programs that press keys for the user, such as voice control, may leave the scan code out
        var scanCode = makeCode != 0
            ? prefix | makeCode
            : (int)MapVirtualKey((uint)virtualKey, MapVkToScanCodeEx);
        if (scanCode == 0) return null;

        return new KeyStroke(new KeyCombo(scanCode, modifiers), (flags & KeyUp) == 0);
    }

    private static KeyModifiers HeldModifiers()
    {
        var rightAlt = IsHeld(VkRightMenu);
        // Layouts with AltGr press the left Ctrl along with the right Alt; without this
        // the same keys would give another combination in another input language
        var ctrl = IsHeld(VkRightControl) || (IsHeld(VkLeftControl) && !rightAlt);

        return (ctrl ? KeyModifiers.Ctrl : 0)
            | (IsHeld(VkMenu) ? KeyModifiers.Alt : 0)
            | (IsHeld(VkShift) ? KeyModifiers.Shift : 0);
    }

    private static bool IsHeld(int virtualKey) => GetAsyncKeyState(virtualKey) < 0;
}
