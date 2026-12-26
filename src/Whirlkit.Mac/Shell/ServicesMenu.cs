using System.Runtime.InteropServices;
using Avalonia.Threading;

namespace Whirlkit.Shell;

/// <summary>
/// Whirlkit in Finder's right-click menu, under Quick Actions or Services. The app's Info.plist announces it,
/// and this answers when it is picked.
/// </summary>
internal static class ServicesMenu
{
    private static Action<IReadOnlyList<string>>? _picked;

    public static unsafe void Listen(Action<IReadOnlyList<string>> picked)
    {
        _picked = picked;
        var type = ObjC.objc_allocateClassPair(ObjC.Class("NSObject"), "WhirlkitServices", 0);
        ObjC.class_addMethod(type, ObjC.Selector("openWheel:userData:error:"), (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, void>)&OnPicked, "v@:@@^@");
        ObjC.objc_registerClassPair(type);
        ObjC.Send(ObjC.Send(ObjC.Class("NSApplication"), "sharedApplication"), "setServicesProvider:", ObjC.New("WhirlkitServices"));
        NSUpdateDynamicServices();
    }

    [UnmanagedCallersOnly]
    private static void OnPicked(nint self, nint selector, nint board, nint data, nint error)
    {
        var files = new SystemClipboard(board).Files();
        // Finder waits for this call to return, so open the wheel right after it.
        Dispatcher.UIThread.Post(() => _picked?.Invoke(files));
    }

    [DllImport("/System/Library/Frameworks/AppKit.framework/AppKit")]
    private static extern void NSUpdateDynamicServices();
}
