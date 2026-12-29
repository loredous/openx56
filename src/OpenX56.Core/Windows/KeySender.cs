using System.ComponentModel;
using System.Runtime.InteropServices;
using OpenX56.Core.Mapping;

namespace OpenX56.Core.Windows;

/// <summary>Presses keys and mouse buttons as if they'd been used on a keyboard or mouse.</summary>
public static class KeySender
{
    private const uint MouseInput = 0, KeyboardInput = 1;
    private const uint Extended = 0x1, KeyUp = 0x2, ByScanCode = 0x8;

    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public Data Data; }

    [StructLayout(LayoutKind.Explicit)]
    private struct Data
    {
        [FieldOffset(0)] public Mouse Mouse;
        [FieldOffset(0)] public Keyboard Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Mouse { public int X, Y; public uint MouseData, Flags, Time; public nuint ExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Keyboard { public ushort VirtualKey, ScanCode; public uint Flags, Time; public nuint ExtraInfo; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, in Input input, int size);
    [DllImport("user32.dll")] private static extern uint MapVirtualKeyW(uint code, uint type);
    [DllImport("user32.dll")] private static extern bool SystemParametersInfoW(uint action, uint parameter, out uint value, uint update);

    /// <summary>The repeat delay and rate from the user's Windows keyboard settings.</summary>
    public static KeyRepeat GetRepeat()
    {
        if (!SystemParametersInfoW(0x16, 0, out var delay, 0) || delay > 3) delay = 1;
        if (!SystemParametersInfoW(0x0A, 0, out var speed, 0) || speed > 31) speed = 31;
        // Windows describes these as 250 ms to 1 second, and about 2.5 to 30 times a second.
        return new(TimeSpan.FromMilliseconds(250 * (delay + 1)), TimeSpan.FromSeconds(1 / (2.5 + speed * 27.5 / 31)));
    }

    /// <returns>A problem, or null. Windows doesn't say when it ignores a key because the game runs as administrator.</returns>
    public static string? Send(OutputKey key, bool isDown)
    {
        var input = key.Mouse is { } button ? ForMouse(button, isDown) : new Input
        {
            Type = KeyboardInput,
            Data = { Keyboard = new() { ScanCode = (ushort)key.ScanCode, Flags = ByScanCode | (key.IsExtended ? Extended : 0) | (isDown ? 0 : KeyUp) } },
        };
        return SendInput(1, input, Marshal.SizeOf<Input>()) == 1 ? null : $"Windows didn't accept {key.Name}. {new Win32Exception().Message}";
    }

    /// <summary>The key for a Windows virtual key code, or null if it can't be mapped.</summary>
    public static OutputKey? FromVirtualKey(int virtualKey)
    {
        if (virtualKey == 0x2C) return OutputKey.Find("Print Screen"); // Windows gives the code it has with Alt held.
        if (virtualKey == 0x90) return OutputKey.Find("Num Lock"); // Shares its code with Pause.
        var code = MapVirtualKeyW((uint)virtualKey, 4); // To a scan code, with 0xE0 above it for the extended keys.
        // Windows gives the number pad's code for the arrows and the keys above them (Page Up to Down, Insert and Delete).
        if (virtualKey is (>= 0x21 and <= 0x28) or 0x2D or 0x2E) return OutputKey.Find((int)code & 0xFF, true);
        return (code >> 8) switch
        {
            0 => OutputKey.Find((int)code, false),
            0xE0 => OutputKey.Find((int)code & 0xFF, true),
            _ => null,
        };
    }

    private static Input ForMouse(MouseButton button, bool isDown)
    {
        var (down, data) = button switch
        {
            MouseButton.Left => (0x0002u, 0u),
            MouseButton.Right => (0x0008u, 0u),
            MouseButton.Middle => (0x0020u, 0u),
            MouseButton.Back => (0x0080u, 1u),
            _ => (0x0080u, 2u),
        };
        return new() { Type = MouseInput, Data = { Mouse = new() { Flags = isDown ? down : down << 1, MouseData = data } } };
    }
}
