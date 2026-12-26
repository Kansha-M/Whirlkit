using System.Runtime.InteropServices;

namespace Whirlkit.Shell;

/// <summary>Puts the user back in the program they came from and presses Command+V there for them.</summary>
internal static class Paster
{
    private const string Graphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const ulong Command = 1 << 20;

    /// <summary>Returns false if the program would not come to the front or Whirlkit may not press keys. Then nothing was pressed.</summary>
    public static async Task<bool> PasteIntoAsync(RunningProgram? target)
    {
        if (target is null || !await Mac.GoBackToAsync(target)) return false;
        if (!Permission.Paste.Given()) return false;

        // A key that is still held down would join in: Return in a chat sends the message.
        const int everySource = 0;
        const ulong modifiers = 0x9E0000;
        const ushort enter = 36;
        for (var waited = 0; waited < 2000 && ((CGEventSourceFlagsState(everySource) & modifiers) != 0 || CGEventSourceKeyState(everySource, enter) != 0); waited += 15)
            await Task.Delay(15);
        // The program needs a moment to give the cursor back to the box it was in.
        await Task.Delay(80);
        // Never type into a program the user did not come from.
        if (Mac.FrontProgram() != target) return false;
        Press(down: true);
        Press(down: false);
        return true;
    }

    private static void Press(bool down)
    {
        const uint wherePeoplePress = 0;
        const ushort v = 9;
        var key = CGEventCreateKeyboardEvent(0, v, down ? (byte)1 : (byte)0);
        CGEventSetFlags(key, Command);
        CGEventPost(wherePeoplePress, key);
        CFRelease(key);
    }

    [DllImport(Graphics)]
    private static extern ulong CGEventSourceFlagsState(int source);

    [DllImport(Graphics)]
    private static extern byte CGEventSourceKeyState(int source, ushort key);

    [DllImport(Graphics)]
    private static extern nint CGEventCreateKeyboardEvent(nint source, ushort key, byte down);

    [DllImport(Graphics)]
    private static extern void CGEventSetFlags(nint happening, ulong flags);

    [DllImport(Graphics)]
    private static extern void CGEventPost(uint where, nint happening);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFRelease(nint thing);
}
