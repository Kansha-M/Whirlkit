using System.Runtime.InteropServices;

namespace Whirlkit.Shell;

/// <summary>What a Mac only lets a program do after the user has said yes.</summary>
internal sealed record Permission(string Name, string Why, Func<bool> Given, Action Ask)
{
    private const string Graphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string Services = "/System/Library/Frameworks/CoreServices.framework/CoreServices";

    public static Permission Finder { get; } = new("See what is selected in Finder", "So the wheel knows which files you mean.",
        () => FinderAnswer(ask: false) == 0,
        () =>
        {
            // The Mac only asks once. After a no, only its settings can change that.
            if (FinderNotAsked) Task.Run(AskAboutFinder);
            else OpenSettings("Privacy_Automation");
        });

    /// <summary>True until the user has answered the Mac's question about Finder.</summary>
    public static bool FinderNotAsked => FinderAnswer(ask: false) == -1744;

    /// <summary>Has the Mac ask the user, and waits for the answer. Not on the main thread.</summary>
    public static bool AskAboutFinder() => FinderAnswer(ask: true) == 0;

    public static Permission Paste { get; } = new("Paste for you", "So picking something under Clipboard puts it where you were. Without it you press Command+V yourself.",
        () => CGPreflightPostEventAccess() != 0,
        () =>
        {
            CGRequestPostEventAccess();
            OpenSettings("Privacy_Accessibility");
        });

    public static Permission Screen { get; } = new("Read text on the screen", "For Screen text under Tools. After saying yes, close and open Whirlkit once.",
        () => CGPreflightScreenCaptureAccess() != 0,
        () =>
        {
            CGRequestScreenCaptureAccess();
            OpenSettings("Privacy_ScreenCapture");
        });

    private static void OpenSettings(string page) => Mac.Open($"x-apple.systempreferences:com.apple.preference.security?{page}");

    /// <returns>0 for yes, -1743 for no, -1744 if the user was never asked.</returns>
    private static int FinderAnswer(bool ask)
    {
        const uint byBundle = 0x62756E64 /* "bund" */, anything = 0x2A2A2A2A /* "****" */;
        var name = "com.apple.finder"u8.ToArray();
        if (AECreateDesc(byBundle, name, name.Length, out var finder) != 0) return -1;
        try { return AEDeterminePermissionToAutomateTarget(ref finder, anything, anything, ask ? (byte)1 : (byte)0); }
        finally { _ = AEDisposeDesc(ref finder); }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct Description
    {
        public uint Kind;
        public nint Handle;
    }

    [DllImport(Services)]
    private static extern short AECreateDesc(uint kind, byte[] data, nint size, out Description made);

    [DllImport(Services)]
    private static extern short AEDisposeDesc(ref Description made);

    [DllImport(Services)]
    private static extern int AEDeterminePermissionToAutomateTarget(ref Description target, uint group, uint kind, byte ask);

    [DllImport(Graphics)]
    private static extern byte CGPreflightPostEventAccess();

    [DllImport(Graphics)]
    private static extern byte CGRequestPostEventAccess();

    [DllImport(Graphics)]
    private static extern byte CGPreflightScreenCaptureAccess();

    [DllImport(Graphics)]
    private static extern byte CGRequestScreenCaptureAccess();
}
