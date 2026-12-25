using System.Runtime.InteropServices;
using System.Text;

namespace Whirlkit.Shell;

/// <summary>Puts the user back in the program they came from and presses Ctrl+V there for them.</summary>
internal static class Paster
{
    private const ushort Control = 0x11, V = 0x56;

    /// <summary>The window to paste into: the one in front, or the one behind it if that is Whirlkit or the taskbar.</summary>
    public static nint TargetFrom(nint front) => IsUsable(front) ? front : WindowBehind();

    /// <summary>
    /// Waits until the keys and buttons used to pick something are up again. Otherwise an Enter that is still
    /// held down would reach the other program, and in a chat that sends the message.
    /// </summary>
    public static async Task KeysUpAsync()
    {
        int[] watched = [0x01 /* left button */, 0x0D /* Enter */, 0x10 /* Shift */, Control, 0x12 /* Alt */, 0x5B, 0x5C /* Windows */];
        for (var waited = 0; waited < 2000 && watched.Any(key => GetAsyncKeyState(key) < 0); waited += 15) await Task.Delay(15);
    }

    /// <summary>Returns false if the window is gone or would not come to the front. Then nothing was pressed.</summary>
    public static async Task<bool> PasteIntoAsync(nint target)
    {
        if (target == 0 || !IsWindow(target)) return false;
        await KeysUpAsync();
        Native.BringToFront(target);
        for (var waited = 0; waited < 600 && Native.GetForegroundWindow() != target; waited += 15) await Task.Delay(15);

        // The program needs a moment to give the cursor back to the box it was in.
        await Task.Delay(80);
        // Never type into a window the user did not come from.
        return Native.GetForegroundWindow() == target && Press([(Control, false), (V, false), (V, true), (Control, true)]);
    }

    private static bool Press((ushort Key, bool Up)[] keys)
    {
        const uint keyboard = 1, keyUp = 2;
        var inputs = keys.Select(key => new Input { Type = keyboard, Key = key.Key, Flags = key.Up ? keyUp : 0 }).ToArray();
        return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) == inputs.Length;
    }

    private static nint WindowBehind()
    {
        nint found = 0;
        // Windows lists windows from front to back.
        EnumWindows((window, _) =>
        {
            if (!IsUsable(window)) return true;
            found = window;
            return false;
        }, 0);
        return found;
    }

    private static bool IsUsable(nint window)
    {
        const int extendedStyle = -20, toolWindow = 0x80, cloaked = 14;
        if (window == 0 || !IsWindowVisible(window) || IsIconic(window)) return false;
        GetWindowThreadProcessId(window, out var process);
        if (process == Environment.ProcessId || Native.ClassName(window) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return false;
        if ((GetWindowLongPtr(window, extendedStyle) & toolWindow) != 0) return false;
        // Store apps in the background count as visible but are "cloaked".
        return DwmGetWindowAttribute(window, cloaked, out var hidden, sizeof(int)) != 0 || hidden == 0
            ? GetWindowText(window, new StringBuilder(2), 2) > 0
            : false;
    }

    private delegate bool EnumWindowsCallback(nint window, nint parameter);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsCallback callback, nint parameter);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(nint window);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out int process);

    [DllImport("user32.dll")]
    private static extern nint GetWindowLongPtr(nint window, int index);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(nint window, StringBuilder text, int capacity);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    /// <summary>The keyboard form of Windows' INPUT. The size is that of the largest form, the mouse one.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(12)] public uint Flags;
    }
}
