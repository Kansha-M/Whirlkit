using System.Runtime.InteropServices;
using Avalonia.Threading;
using Whirlkit.Core;

namespace Whirlkit.Shell;

/// <summary>A shortcut that works in every program. This way of asking for one needs no permission from the user.</summary>
internal sealed class GlobalHotkey : IDisposable
{
    private const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";
    private static GlobalHotkey? _current;

    private nint _registered;

    private GlobalHotkey(Hotkey hotkey, nint registered) => (Hotkey, _registered) = (hotkey, registered);

    public Hotkey Hotkey { get; private set; }

    public event Action? Pressed;

    /// <summary>Takes the first shortcut that is free, or returns null.</summary>
    public static unsafe GlobalHotkey? Register(IEnumerable<Hotkey> wanted)
    {
        const uint keyboard = 0x6B657962 /* "keyb" */, hotkeyPressed = 5;
        var what = new EventKind { Class = keyboard, Kind = hotkeyPressed };
        if (InstallEventHandler(GetApplicationEventTarget(), &OnPressed, 1, ref what, 0, out _) != 0) return null;
        foreach (var hotkey in wanted)
            if (Take(hotkey) is not 0 and var registered) return _current = new GlobalHotkey(hotkey, registered);
        return null;
    }

    /// <summary>Returns false, and keeps the old shortcut, if the new one cannot be had.</summary>
    public bool TryChange(Hotkey hotkey)
    {
        var registered = Take(hotkey);
        if (registered == 0) return false;
        _ = UnregisterEventHotKey(_registered);
        (Hotkey, _registered) = (hotkey, registered);
        return true;
    }

    public void Dispose()
    {
        _ = UnregisterEventHotKey(_registered);
        _current = null;
    }

    private static nint Take(Hotkey hotkey)
    {
        const uint command = 0x100, shift = 0x200, option = 0x800, control = 0x1000;
        if (KeyCode(hotkey.VirtualKey) is not { } key) return 0;
        // Windows' bits: 1 Alt, 2 Ctrl, 4 Shift, 8 Win.
        var held = ((hotkey.Modifiers & 1) != 0 ? option : 0) | ((hotkey.Modifiers & 2) != 0 ? control : 0)
            | ((hotkey.Modifiers & 4) != 0 ? shift : 0) | ((hotkey.Modifiers & 8) != 0 ? command : 0);
        return RegisterEventHotKey(key, held, new HotkeyName { Owner = 0x5768726C /* "Whrl" */, Number = 1 }, GetApplicationEventTarget(), 0, out var registered) == 0 ? registered : 0;
    }

    /// <summary>Macs number the keys by their place on the keyboard, not by their letter.</summary>
    internal static uint? KeyCode(uint windowsKey)
    {
        // A dot stands for a key that cannot be in a shortcut.
        const string letters = "ASDFHGZXCV.BQWERYT123465.97.80.OU.IP.LJ.K....NM";
        ReadOnlySpan<uint> functions = [122, 120, 99, 118, 96, 97, 98, 100, 101, 109, 103, 111, 105, 107, 113, 106, 64, 79, 80, 90];
        if (windowsKey == 0x20) return 49;
        if (windowsKey is >= 0x70 and <= 0x83) return functions[(int)windowsKey - 0x70];
        return windowsKey != '.' && letters.IndexOf((char)windowsKey) is >= 0 and var at ? (uint)at : null;
    }

    [UnmanagedCallersOnly]
    private static int OnPressed(nint call, nint happening, nint data)
    {
        // Nothing may go wrong inside a call from the system, so do the work after it.
        Dispatcher.UIThread.Post(() => _current?.Pressed?.Invoke());
        return 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventKind
    {
        public uint Class, Kind;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HotkeyName
    {
        public uint Owner, Number;
    }

    [DllImport(Carbon)]
    private static extern nint GetApplicationEventTarget();

    [DllImport(Carbon)]
    private static extern unsafe int InstallEventHandler(nint target, delegate* unmanaged<nint, nint, nint, int> handler, nint kinds, ref EventKind kind, nint data, out nint installed);

    [DllImport(Carbon)]
    private static extern int RegisterEventHotKey(uint key, uint modifiers, HotkeyName name, nint target, uint options, out nint registered);

    [DllImport(Carbon)]
    private static extern int UnregisterEventHotKey(nint registered);
}
