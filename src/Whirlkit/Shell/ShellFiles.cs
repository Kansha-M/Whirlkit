using System.Runtime.InteropServices;

namespace Whirlkit.Shell;

/// <summary>File work done by Windows itself, so its own questions and rules apply.</summary>
internal static class ShellFiles
{
    /// <summary>
    /// Sends items to the Recycle Bin. On a drive that has none (most USB sticks and network folders)
    /// Windows asks before deleting for good. Returns false if the user said no or it failed.
    /// </summary>
    public static Task<bool> RecycleAsync(IReadOnlyList<string> paths) => StaThread.Run(() =>
    {
        const uint delete = 3;
        const ushort noConfirmation = 0x10, allowUndo = 0x40, warnIfPermanent = 0x4000;
        var request = new FileOperation
        {
            Operation = delete,
            From = string.Join('\0', paths) + "\0\0",
            Flags = allowUndo | noConfirmation | warnIfPermanent,
        };
        return SHFileOperation(ref request) == 0 && !request.Aborted;
    });

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref FileOperation operation);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileOperation
    {
        public nint Window;
        public uint Operation;
        [MarshalAs(UnmanagedType.LPWStr)] public string From;
        [MarshalAs(UnmanagedType.LPWStr)] public string? To;
        public ushort Flags;
        [MarshalAs(UnmanagedType.Bool)] public bool Aborted;
        public nint NameMappings;
        [MarshalAs(UnmanagedType.LPWStr)] public string? ProgressTitle;
    }
}
