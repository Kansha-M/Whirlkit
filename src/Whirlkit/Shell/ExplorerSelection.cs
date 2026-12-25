using System.Runtime.InteropServices;
using Whirlkit.Core;

namespace Whirlkit.Shell;

/// <summary>Reads what is selected in the File Explorer window (or on the desktop) the user is looking at.</summary>
internal static class ExplorerSelection
{
    private static readonly Guid ShellWindowsClass = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
    private static readonly Guid TopLevelBrowserService = new("4C96BE40-915C-11CF-99D3-00AA004AE837");

    /// <param name="window">Usually the foreground window, taken before the wheel opens.</param>
    public static Selection Read(nint window)
    {
        try
        {
            return Native.ClassName(window) switch
            {
                "CabinetWClass" => ReadFolderWindow(window),
                "Progman" or "WorkerW" => ReadDesktop(),
                _ => Selection.Empty,
            };
        }
        catch (Exception e) when (e is COMException or InvalidCastException
                                      or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            // Explorer closed or navigated while it was being asked. The wheel can still open.
            return Selection.Empty;
        }
    }

    private static Selection ReadFolderWindow(nint window)
    {
        // On Windows 11 all tabs of a window report the same handle. The active tab is the first tab child.
        var activeTab = Native.FindWindowEx(window, 0, "ShellTabWindowClass", null);

        foreach (dynamic? browser in ShellWindows())
        {
            if (browser is null || (nint)(long)browser.HWND != window) continue;
            if (activeTab != 0 && TabOf(browser) != activeTab) continue;
            return FromView(browser.Document);
        }

        return Selection.Empty;
    }

    private static Selection ReadDesktop()
    {
        const int desktop = 0, windowClassDesktop = 8, needDispatch = 1;
        object location = desktop, root = Type.Missing;
        int handle;
        dynamic? browser = ShellWindows().FindWindowSW(ref location, ref root, windowClassDesktop, out handle, needDispatch);
        return browser is null ? Selection.Empty : FromView(browser.Document);
    }

    private static dynamic ShellWindows() =>
        Activator.CreateInstance(Type.GetTypeFromCLSID(ShellWindowsClass, throwOnError: true)!)!;

    private static nint TabOf(object browser)
    {
        var service = TopLevelBrowserService;
        var type = typeof(IOleWindow).GUID;
        ((IServiceProvider)browser).QueryService(ref service, ref type, out var found);
        ((IOleWindow)found).GetWindow(out var tab);
        return tab;
    }

    private static Selection FromView(dynamic view)
    {
        string? folder = view.Folder?.Self?.Path;
        var files = new List<string>();
        var folders = new List<string>();

        foreach (dynamic item in view.SelectedItems())
        {
            string path = item.Path;
            // Things already in the Recycle Bin have real paths, but moving or deleting them there breaks the bin.
            if (path.Contains(@"\$Recycle.Bin\", StringComparison.OrdinalIgnoreCase)) continue;
            if (File.Exists(path)) files.Add(path);
            else if (Directory.Exists(path)) folders.Add(path);
        }

        return new Selection(Directory.Exists(folder) ? folder : null, files, folders);
    }

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider
    {
        void QueryService(ref Guid service, ref Guid type, [MarshalAs(UnmanagedType.IUnknown)] out object found);
    }

    [ComImport, Guid("00000114-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOleWindow
    {
        void GetWindow(out nint window);
        void ContextSensitiveHelp(bool enter);
    }
}
