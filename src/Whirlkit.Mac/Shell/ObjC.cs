using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Whirlkit.Shell;

/// <summary>
/// Calls the Mac's own frameworks, which speak Objective-C. Every shape of call needs its own declaration,
/// because the processor passes numbers, pointers and fractions in different places.
/// </summary>
internal static class ObjC
{
    private const string Library = "/usr/lib/libobjc.A.dylib";

    private static readonly ConcurrentDictionary<string, nint> Selectors = new();
    private static readonly ConcurrentDictionary<string, nint> Classes = new();

    /// <summary>Makes the classes of a framework available.</summary>
    public static void Load(string framework) => NativeLibrary.Load($"/System/Library/Frameworks/{framework}.framework/{framework}");

    public static nint Class(string name) => Classes.GetOrAdd(name, static key =>
        objc_getClass(key) is not 0 and var found ? found : throw new InvalidOperationException($"This Mac has no {key}"));

    public static nint Selector(string name) => Selectors.GetOrAdd(name, static key => sel_registerName(key));

    public static nint Send(nint target, string selector) => objc_msgSend(target, Selector(selector));

    public static nint Send(nint target, string selector, nint first) => objc_msgSend(target, Selector(selector), first);

    public static nint Send(nint target, string selector, nint first, nint second) => objc_msgSend(target, Selector(selector), first, second);

    public static nint Send(nint target, string selector, nint first, nint second, nint third) => objc_msgSend(target, Selector(selector), first, second, third);

    /// <summary>For calls that answer yes or no. The answer is one byte, and the rest of the register may hold anything.</summary>
    public static bool Ask(nint target, string selector) => (byte)Send(target, selector) != 0;

    public static bool Ask(nint target, string selector, nint first) => (byte)Send(target, selector, first) != 0;

    public static bool Ask(nint target, string selector, nint first, nint second) => (byte)Send(target, selector, first, second) != 0;

    public static bool Ask(nint target, string selector, nint first, nint second, nint third) => (byte)Send(target, selector, first, second, third) != 0;

    public static bool Understands(nint target, string selector) => target != 0 && Ask(target, "respondsToSelector:", Selector(selector));

    public static nint New(string name) => Send(Send(Class(name), "alloc"), "init");

    /// <summary>An NSString. It lives until the current <see cref="Pool"/> ends.</summary>
    public static nint Text(string value)
    {
        var bytes = Marshal.StringToCoTaskMemUTF8(value);
        try { return Send(Class("NSString"), "stringWithUTF8String:", bytes); }
        finally { Marshal.FreeCoTaskMem(bytes); }
    }

    /// <summary>Reads an NSString. Null stays null.</summary>
    public static string? Text(nint value) => value == 0 ? null : Marshal.PtrToStringUTF8(Send(value, "UTF8String"));

    public static unsafe nint Data(ReadOnlySpan<byte> value)
    {
        fixed (byte* bytes = value) return Send(Class("NSData"), "dataWithBytes:length:", (nint)bytes, value.Length);
    }

    public static byte[]? Data(nint value)
    {
        if (value == 0) return null;
        var bytes = new byte[Send(value, "length")];
        if (bytes.Length > 0) Marshal.Copy(Send(value, "bytes"), bytes, 0, bytes.Length);
        return bytes;
    }

    public static IEnumerable<nint> Items(nint array)
    {
        var count = array == 0 ? 0 : Send(array, "count");
        for (nint index = 0; index < count; index++) yield return Send(array, "objectAtIndex:", index);
    }

    public static nint FileUrl(string path) => Send(Class("NSURL"), "fileURLWithPath:", Text(path));

    /// <summary>Lets go of everything made inside it. The main thread does that by itself between events, but not in the middle of one.</summary>
    public readonly struct Pool : IDisposable
    {
        private readonly nint _pool;

        public Pool() => _pool = objc_autoreleasePoolPush();

        public void Dispose() => objc_autoreleasePoolPop(_pool);
    }

    [DllImport(Library)]
    private static extern nint objc_getClass(string name);

    [DllImport(Library)]
    private static extern nint sel_registerName(string name);

    [DllImport(Library)]
    private static extern nint objc_autoreleasePoolPush();

    [DllImport(Library)]
    private static extern void objc_autoreleasePoolPop(nint pool);

    [DllImport(Library)]
    public static extern nint objc_allocateClassPair(nint parent, string name, nint extra);

    [DllImport(Library)]
    public static extern byte class_addMethod(nint type, nint selector, nint code, string signature);

    [DllImport(Library)]
    public static extern void objc_registerClassPair(nint type);

    [DllImport(Library)]
    private static extern nint objc_msgSend(nint target, nint selector);

    [DllImport(Library)]
    private static extern nint objc_msgSend(nint target, nint selector, nint first);

    [DllImport(Library)]
    private static extern nint objc_msgSend(nint target, nint selector, nint first, nint second);

    [DllImport(Library)]
    private static extern nint objc_msgSend(nint target, nint selector, nint first, nint second, nint third);
}
