using System.Windows.Interop;
using Whirlkit.Core;

namespace Whirlkit.Shell;

/// <summary>One system-wide shortcut.</summary>
internal sealed class GlobalHotkey : IDisposable
{
    private const int Id = 1;
    private readonly HwndSource _window;

    private GlobalHotkey(HwndSource window, Hotkey hotkey)
    {
        _window = window;
        Hotkey = hotkey;
        _window.AddHook(OnMessage);
    }

    public Hotkey Hotkey { get; private set; }

    public event Action? Pressed;

    /// <summary>Takes the first shortcut no other program is using. Returns null if all are taken.</summary>
    public static GlobalHotkey? Register(IEnumerable<Hotkey> candidates)
    {
        const int messageOnly = -3;
        var window = new HwndSource(new HwndSourceParameters("Whirlkit shortcut") { ParentWindow = messageOnly, WindowStyle = 0 });
        foreach (var hotkey in candidates)
        {
            if (Native.RegisterHotKey(window.Handle, Id, hotkey.Modifiers | Native.ModNoRepeat, hotkey.VirtualKey))
                return new GlobalHotkey(window, hotkey);
        }

        window.Dispose();
        return null;
    }

    /// <summary>Switches to another shortcut. Keeps the old one and returns false if the new one is taken.</summary>
    public bool TryChange(Hotkey hotkey)
    {
        const int trial = Id + 1;
        if (!Native.RegisterHotKey(_window.Handle, trial, hotkey.Modifiers | Native.ModNoRepeat, hotkey.VirtualKey)) return false;
        Native.UnregisterHotKey(_window.Handle, trial);
        Native.UnregisterHotKey(_window.Handle, Id);
        Native.RegisterHotKey(_window.Handle, Id, hotkey.Modifiers | Native.ModNoRepeat, hotkey.VirtualKey);
        Hotkey = hotkey;
        return true;
    }

    public void Dispose()
    {
        Native.UnregisterHotKey(_window.Handle, Id);
        _window.Dispose();
    }

    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != Native.WmHotkey) return 0;
        handled = true;
        Pressed?.Invoke();
        return 0;
    }
}
