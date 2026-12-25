using System.Runtime.InteropServices;
using System.Windows.Interop;
using Whirlkit.Shell;

namespace Whirlkit.Ui;

/// <summary>
/// The icon near the clock, and its menu. Talks to Windows directly: the ready-made one is in Windows Forms,
/// which would add 9 MB to the program for this alone.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private const int Callback = 0x8000 + 1;
    private const uint Add = 0, Change = 1, Delete = 2, SetVersion = 4;

    private readonly HwndSource _window;
    private readonly Action _click;
    private readonly IReadOnlyList<(string Label, Action? Run, Func<bool>? Enabled)> _menu;
    private readonly uint _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private readonly nint _icon;
    private string _tip = "Whirlkit";

    public TrayIcon(Action chooseFiles, Action history, Action settings, Action help, Func<bool> canUndo, Action undo, Action exit)
    {
        _click = chooseFiles;
        _menu =
        [
            ("Choose files…", chooseFiles, null),
            ("Undo last change", undo, canUndo),
            ("", null, null),
            ("Clipboard", history, null),
            ("Settings", settings, null),
            ("Help", help, null),
            ("", null, null),
            ("Exit Whirlkit", exit, null),
        ];

        // A real window, though never shown: Windows does not tell message-only ones that the taskbar restarted.
        _window = new HwndSource(new HwndSourceParameters("Whirlkit tray icon") { WindowStyle = 0 });
        _window.AddHook(OnMessage);

        // The program's own icon has this number in the file.
        const int programIcon = 32512, image = 1, smallWidth = 49, smallHeight = 50;
        _icon = LoadImage(GetModuleHandle(null), programIcon, image, GetSystemMetrics(smallWidth), GetSystemMetrics(smallHeight), 0);
        Show();
    }

    /// <summary>Shown when the mouse rests on the icon.</summary>
    public string Shortcut
    {
        set
        {
            _tip = $"Whirlkit: {value}";
            var data = Describe();
            Shell_NotifyIcon(Change, ref data);
        }
    }

    /// <summary>Whether Windows really shows it. For tests.</summary>
    internal bool IsShown
    {
        get
        {
            var which = new IconName { Size = Marshal.SizeOf<IconName>(), Window = _window.Handle, Id = 1 };
            return Shell_NotifyIconGetRect(ref which, out _) == 0;
        }
    }

    /// <summary>For tests, which send it what Windows would.</summary>
    internal nint Window => _window.Handle;

    public void Dispose()
    {
        var data = Describe();
        Shell_NotifyIcon(Delete, ref data);
        DestroyIcon(_icon);
        _window.Dispose();
    }

    private void Show()
    {
        var data = Describe();
        Shell_NotifyIcon(Add, ref data);
        Shell_NotifyIcon(SetVersion, ref data);
    }

    private IconData Describe()
    {
        const uint hasMessage = 1, hasIcon = 2, hasTip = 4, showTip = 0x80, version4 = 4;
        return new IconData
        {
            Size = Marshal.SizeOf<IconData>(),
            Window = _window.Handle,
            Id = 1,
            Flags = hasMessage | hasIcon | hasTip | showTip,
            Callback = Callback,
            Icon = _icon,
            Tip = _tip,
            Version = version4,
            Info = "",
            InfoTitle = "",
        };
    }

    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        // File Explorer was restarted, and forgot every icon.
        if (message == _taskbarCreated) Show();
        if (message != Callback) return 0;

        const int selected = 0x400, selectedWithKeyboard = 0x401, contextMenu = 0x7B;
        handled = true;
        switch ((int)(lParam & 0xFFFF))
        {
            case selected or selectedWithKeyboard: _click(); break;
            case contextMenu: OpenMenu((short)(wParam & 0xFFFF), (short)(wParam >> 16 & 0xFFFF)); break;
        }

        return 0;
    }

    private void OpenMenu(int x, int y)
    {
        const uint text = 0, grey = 1, line = 0x800, returnChoice = 0x100, rightButton = 2;
        var menu = CreatePopupMenu();
        for (var index = 0; index < _menu.Count; index++)
        {
            var (label, run, enabled) = _menu[index];
            AppendMenu(menu, run is null ? line : enabled?.Invoke() == false ? grey : text, index + 1, label);
        }

        // Without this the menu would stay open when something else is clicked.
        Native.BringToFront(_window.Handle);
        var choice = TrackPopupMenuEx(menu, returnChoice | rightButton, x, y, _window.Handle, 0);
        DestroyMenu(menu);
        if (choice > 0) _menu[choice - 1].Run?.Invoke();
    }

    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(uint action, ref IconData data);

    [DllImport("shell32.dll")]
    private static extern int Shell_NotifyIconGetRect(ref IconName icon, out Native.Rect place);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint LoadImage(nint module, nint name, uint type, int width, int height, uint flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string? name);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint icon);

    [DllImport("user32.dll")]
    private static extern nint CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenu(nint menu, uint flags, nint id, string text);

    [DllImport("user32.dll")]
    private static extern int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint window, nint area);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(nint menu);

    [StructLayout(LayoutKind.Sequential)]
    private struct IconName
    {
        public int Size;
        public nint Window;
        public uint Id;
        public Guid Item;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct IconData
    {
        public int Size;
        public nint Window;
        public uint Id;
        public uint Flags;
        public uint Callback;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State;
        public uint StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Item;
        public nint BalloonIcon;
    }
}
