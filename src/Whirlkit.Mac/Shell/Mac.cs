using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace Whirlkit.Shell;

/// <summary>A running program.</summary>
/// <param name="Bundle">Its lasting name, such as "com.apple.finder".</param>
internal sealed record RunningProgram(int Process, string Bundle)
{
    public bool IsFinder => Bundle == "com.apple.finder";
}

/// <summary>Small things only the system knows or can do. On other systems, where tests also run, they do nothing.</summary>
internal static class Mac
{
    private const string Graphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    private static nint App => ObjC.Send(ObjC.Class("NSApplication"), "sharedApplication");

    private static nint Workspace => ObjC.Send(ObjC.Class("NSWorkspace"), "sharedWorkspace");

    /// <summary>In points, from the top left of the first screen.</summary>
    public static Point MousePosition()
    {
        if (!OperatingSystem.IsMacOS()) return default;
        var now = CGEventCreate(0);
        try
        {
            var place = CGEventGetLocation(now);
            return new Point(place.X, place.Y);
        }
        finally
        {
            CFRelease(now);
        }
    }

    public static bool ReducedMotion => OperatingSystem.IsMacOS() && ObjC.Ask(Workspace, "accessibilityDisplayShouldReduceMotion");

    /// <summary>Lets Whirlkit's windows have the keyboard. It has no icon in the Dock, so the Mac does not do that by itself.</summary>
    public static void ComeToFront()
    {
        if (OperatingSystem.IsMacOS()) ObjC.Send(App, "activateIgnoringOtherApps:", 1);
    }

    /// <summary>Shows a window on every desktop, also over a program that fills the screen.</summary>
    public static void FloatOverEverything(Window window)
    {
        const nint everyDesktop = 1, besideFullScreen = 1 << 8, popUpMenu = 101;
        if (!OperatingSystem.IsMacOS() || window.TryGetPlatformHandle() is not IMacOSTopLevelPlatformHandle handle) return;
        ObjC.Send(handle.NSWindow, "setCollectionBehavior:", everyDesktop | besideFullScreen);
        ObjC.Send(handle.NSWindow, "setLevel:", popUpMenu);
    }

    /// <summary>
    /// The program the user is in, or null if there is none. While Whirlkit itself is in front it is the one
    /// before: Whirlkit has no menus, so the Mac leaves that one's in the menu bar.
    /// </summary>
    public static RunningProgram? FrontProgram()
    {
        if (!OperatingSystem.IsMacOS()) return null;
        using var pool = new ObjC.Pool();
        return Other("frontmostApplication") ?? Other("menuBarOwningApplication");

        static RunningProgram? Other(string which)
        {
            var program = ObjC.Send(Workspace, which);
            return program == 0 || ProcessOf(program) == Environment.ProcessId ? null
                : new RunningProgram(ProcessOf(program), ObjC.Text(ObjC.Send(program, "bundleIdentifier")) ?? "");
        }
    }

    /// <summary>Gives the front back to a program. Returns false if it is gone or does not come.</summary>
    public static async Task<bool> GoBackToAsync(RunningProgram program)
    {
        const nint allWindows = 1, ignoringOthers = 2;
        if (IsInFront(program.Process)) return true;
        var running = ObjC.Send(ObjC.Class("NSRunningApplication"), "runningApplicationWithProcessIdentifier:", program.Process);
        if (running == 0) return false;
        ObjC.Send(running, "activateWithOptions:", allWindows | ignoringOthers);
        if (await Arrived(400)) return true;

        // The Mac did not like being asked. Hiding Whirlkit also gives the front back. Then show its messages again.
        ObjC.Send(App, "hide:", 0);
        var arrived = await Arrived(600);
        ObjC.Send(App, "unhideWithoutActivation");
        return arrived;

        async Task<bool> Arrived(int milliseconds)
        {
            for (var waited = 0; waited < milliseconds; waited += 15)
            {
                if (IsInFront(program.Process)) return true;
                await Task.Delay(15);
            }

            return false;
        }
    }

    /// <summary>After the last window has closed: without this Whirlkit would stay in front with nothing to show, and typing would go nowhere.</summary>
    public static async Task LeaveFrontAsync()
    {
        if (OperatingSystem.IsMacOS() && IsInFront(Environment.ProcessId) && FrontProgram() is { } before) await GoBackToAsync(before);
    }

    private static bool IsInFront(int process)
    {
        using var pool = new ObjC.Pool();
        return ObjC.Send(Workspace, "frontmostApplication") is not 0 and var front && ProcessOf(front) == process;
    }

    private static int ProcessOf(nint program) => (int)ObjC.Send(program, "processIdentifier");

    public static void Open(string addressOrPath, params string[] options) =>
        Process.Start(new ProcessStartInfo("/usr/bin/open", [.. options, addressOrPath]) { UseShellExecute = false })?.Dispose();

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Place
    {
        public readonly double X, Y;
    }

    [DllImport(Graphics)]
    private static extern nint CGEventCreate(nint source);

    [DllImport(Graphics)]
    private static extern Place CGEventGetLocation(nint happening);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFRelease(nint thing);
}
