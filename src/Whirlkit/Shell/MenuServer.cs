using System.Runtime.InteropServices;

namespace Whirlkit.Shell;

/// <summary>
/// Takes the selected files from File Explorer when Whirlkit is picked in its right-click menu. Windows finds
/// the running Whirlkit through this, or starts one.
/// </summary>
internal sealed class MenuServer : IDisposable
{
    private readonly uint _registration;

    /// <param name="picked">Called on this thread, which has to be the UI thread.</param>
    public MenuServer(Action<IReadOnlyList<string>> picked, string handler = RightClickMenu.Handler)
    {
        const uint localServer = 4, reuse = 1;
        var type = new Guid(handler);
        Marshal.ThrowExceptionForHR(CoRegisterClassObject(ref type, new Factory(picked), localServer, reuse, out _registration));
    }

    public void Dispose() => _ = CoRevokeClassObject(_registration);

    private sealed class Factory(Action<IReadOnlyList<string>> picked) : IClassFactory
    {
        public int CreateInstance(nint outer, ref Guid type, out nint made)
        {
            const int noAggregation = unchecked((int)0x80040110);
            made = 0;
            if (outer != 0) return noAggregation;
            var unknown = Marshal.GetIUnknownForObject(new Command(picked));
            try { return Marshal.QueryInterface(unknown, in type, out made); }
            finally { Marshal.Release(unknown); }
        }

        public int LockServer(bool locked) => 0;
    }

    /// <summary>One click in the menu.</summary>
    private sealed class Command(Action<IReadOnlyList<string>> picked) : IExecuteCommand, IObjectWithSelection
    {
        private IShellItemArray? _selection;

        public void SetSelection(IShellItemArray? selection) => _selection = selection;

        public int GetSelection(ref Guid type, out nint selection)
        {
            const int notImplemented = unchecked((int)0x80004001);
            selection = 0;
            return notImplemented;
        }

        public void Execute()
        {
            if (_selection is null) return;
            _selection.GetCount(out var count);
            var paths = new List<string>((int)count);
            for (uint index = 0; index < count; index++)
            {
                _selection.GetItemAt(index, out var item);
                const uint filePath = 0x80058000;
                // Things without a real path, such as Control Panel items, answer with an error.
                if (item.GetDisplayName(filePath, out var text) != 0) continue;
                paths.Add(Marshal.PtrToStringUni(text)!);
                Marshal.FreeCoTaskMem(text);
            }

            if (paths.Count > 0) picked(paths);
        }

        public void SetKeyState(uint keys) { }

        public void SetParameters(string? parameters) { }

        public void SetPosition(Native.Point position) { }

        public void SetShowWindow(int show) { }

        public void SetNoShowUI(bool quiet) { }

        public void SetDirectory(string? directory) { }
    }

    [DllImport("ole32.dll")]
    private static extern int CoRegisterClassObject(ref Guid type, [MarshalAs(UnmanagedType.Interface)] IClassFactory factory, uint context, uint flags, out uint registration);

    [DllImport("ole32.dll")]
    private static extern int CoRevokeClassObject(uint registration);

    [ComImport, Guid("00000001-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IClassFactory
    {
        [PreserveSig]
        int CreateInstance(nint outer, ref Guid type, out nint made);

        [PreserveSig]
        int LockServer([MarshalAs(UnmanagedType.Bool)] bool locked);
    }

    [ComImport, Guid("7F9185B0-CB92-43C5-80A9-92277A4F7B54"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IExecuteCommand
    {
        void SetKeyState(uint keys);
        void SetParameters([MarshalAs(UnmanagedType.LPWStr)] string? parameters);
        void SetPosition(Native.Point position);
        void SetShowWindow(int show);
        void SetNoShowUI([MarshalAs(UnmanagedType.Bool)] bool quiet);
        void SetDirectory([MarshalAs(UnmanagedType.LPWStr)] string? directory);
        void Execute();
    }

    [ComImport, Guid("1C9CD5BB-98E9-4491-A60F-31AACC72B83C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IObjectWithSelection
    {
        void SetSelection(IShellItemArray? selection);

        [PreserveSig]
        int GetSelection(ref Guid type, out nint selection);
    }

    /// <summary>The members before the ones used here only keep the others in their place.</summary>
    [ComImport, Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemArray
    {
        void BindToHandler(nint context, ref Guid handler, ref Guid type, out nint bound);
        void GetPropertyStore(int flags, ref Guid type, out nint store);
        void GetPropertyDescriptionList(nint key, ref Guid type, out nint list);
        void GetAttributes(int flags, uint mask, out uint attributes);
        void GetCount(out uint count);
        void GetItemAt(uint index, out IShellItem item);
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(nint context, ref Guid handler, ref Guid type, out nint bound);
        void GetParent(out IShellItem parent);

        [PreserveSig]
        int GetDisplayName(uint form, out nint name);
    }
}
