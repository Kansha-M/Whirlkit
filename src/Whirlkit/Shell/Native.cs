using System.Runtime.InteropServices;
using System.Text;

namespace Whirlkit.Shell;

internal static class Native
{
    public const int WmHotkey = 0x0312;
    public const int WmClipboardUpdate = 0x031D;
    public const uint ModNoRepeat = 0x4000;

    [DllImport("user32.dll")]
    public static extern bool AddClipboardFormatListener(nint window);

    /// <summary>The window that filled the clipboard, or 0.</summary>
    [DllImport("user32.dll")]
    public static extern nint GetClipboardOwner();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(nint window, StringBuilder text, int capacity);

    public static string TitleOf(nint window)
    {
        var text = new StringBuilder(512);
        return GetWindowText(window, text, text.Capacity) > 0 ? text.ToString() : "";
    }

    /// <summary>For example "SnippingTool". Null if the window or its program is gone.</summary>
    public static string? ProgramOf(nint window)
    {
        if (window == 0 || GetWindowThreadProcessId(window, out var process) == 0) return null;
        try
        {
            using var program = System.Diagnostics.Process.GetProcessById((int)process);
            return program.ProcessName;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    [DllImport("user32.dll")]
    public static extern bool RemoveClipboardFormatListener(nint window);

    [DllImport("user32.dll")]
    public static extern nint GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern nint FindWindowEx(nint parent, nint after, string? className, string? title);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    public static extern bool UnregisterHotKey(nint window, int id);

    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint thread, uint to, bool attach);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    /// <summary>The size of Windows' INPUT. All zeros means a mouse report without any change.</summary>
    private const int InputSize = 40;

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, byte[] inputs, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    /// <summary>
    /// Gives a window the keyboard. Windows sometimes refuses a program that was not used last; sharing input
    /// with the window in front for a moment gets past that. Without it the wheel shows but ignores keys.
    /// </summary>
    public static void BringToFront(nint window)
    {
        if (SetForegroundWindow(window) && GetForegroundWindow() == window) return;

        // Windows lets the program that had the last input come forward. An empty mouse report, which moves and
        // presses nothing, makes that this one. PowerToys does the same.
        var nothing = new byte[InputSize];
        _ = SendInput(1, nothing, InputSize);
        if (SetForegroundWindow(window) && GetForegroundWindow() == window) return;

        var front = GetWindowThreadProcessId(GetForegroundWindow(), out _);
        var own = GetCurrentThreadId();
        if (front == 0 || front == own || !AttachThreadInput(own, front, true)) return;
        try { SetForegroundWindow(window); }
        finally { AttachThreadInput(own, front, false); }
    }

    /// <summary>Paints the title bar. Windows 10 ignores this.</summary>
    public static void ColourTitleBar(nint window, System.Windows.Media.Color colour)
    {
        const int captionColour = 35;
        var value = colour.R | colour.G << 8 | colour.B << 16;
        _ = DwmSetWindowAttribute(window, captionColour, ref value, sizeof(int));
    }

    public const int AnyProcess = -1;

    [DllImport("user32.dll")]
    public static extern bool AllowSetForegroundWindow(int process);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(Point point, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, StringBuilder name, int capacity);

    public static string ClassName(nint window)
    {
        var name = new StringBuilder(256);
        return GetClassName(window, name, name.Capacity) > 0 ? name.ToString() : "";
    }

    /// <summary>The whole monitor under a point, in real pixels.</summary>
    public static Rect ScreenAt(Point point)
    {
        const uint nearest = 2;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfo(MonitorFromPoint(point, nearest), ref info);
        return info.Monitor;
    }

    /// <summary>The work area (screen minus taskbar) and scale of the monitor under a point, in real pixels.</summary>
    public static (Rect Work, double Scale) MonitorAt(Point point)
    {
        const uint nearest = 2;
        var monitor = MonitorFromPoint(point, nearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfo(monitor, ref info);
        var scale = GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1;
        return (info.Work, scale);
    }

    public static void Place(nint window, int x, int y, int width, int height)
    {
        const uint noZOrder = 0x4, noActivate = 0x10;
        SetWindowPos(window, 0, x, y, width, height, noZOrder | noActivate);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Point
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }
}
