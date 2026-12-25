using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Whirlkit.Shell;

/// <summary>
/// Whirlkit's line in the menu File Explorer shows on a right-click. For this user only, so no administrator
/// is needed. Windows 11 puts it under "Show more options": its short menu only takes signed app packages.
/// </summary>
/// <param name="classes">Only tests use another place than Windows' own.</param>
internal sealed class RightClickMenu(string program, string name = "Whirlkit", string? handler = null, string classes = @"Software\Classes")
{
    /// <summary>Identifies <see cref="MenuServer"/> to Windows. Must never change.</summary>
    public const string Handler = "{5E0E7C55-6C0B-4C0E-9C3B-3B1D3B0F7A61}";

    /// <summary>The argument before the folder, when an empty place in a folder was clicked.</summary>
    public const string FolderArgument = "--folder";

    private readonly string _handler = handler ?? Handler;

    public static RightClickMenu Entry { get; } = new(Environment.ProcessPath!);

    private string ItemKey => $@"{classes}\AllFilesystemObjects\shell\{name}";

    private string EmptyPlaceKey => $@"{classes}\Directory\Background\shell\{name}";

    private string HandlerKey => $@"{classes}\CLSID\{_handler}";

    public bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(ItemKey);
            return key is not null;
        }
        set
        {
            if (value) Add();
            else Remove();
            TellExplorer();
        }
    }

    /// <summary>Turns it on the very first time. After that it only follows the program when that has moved.</summary>
    public void SetUp(bool firstTime)
    {
        if (firstTime || (Enabled && !PointsHere())) Enabled = true;
    }

    private void Add()
    {
        // Files and folders. An ordinary command would start one Whirlkit for every selected file; this way
        // Windows hands the whole selection over in one go.
        using (var item = Registry.CurrentUser.CreateSubKey(ItemKey))
        {
            Describe(item);
            item.SetValue("MultiSelectModel", "Player");
            using var command = item.CreateSubKey("command");
            command.SetValue("DelegateExecute", _handler);
        }

        using (var server = Registry.CurrentUser.CreateSubKey($@"{HandlerKey}\LocalServer32")) server.SetValue(null, $"\"{program}\"");

        using var empty = Registry.CurrentUser.CreateSubKey(EmptyPlaceKey);
        Describe(empty);
        using var open = empty.CreateSubKey("command");
        // The "\." keeps "D:\" from ending in a backslash and a quote, which would be read as part of the name.
        open.SetValue(null, $"\"{program}\" {FolderArgument} \"%V\\.\"");
    }

    private void Describe(RegistryKey key)
    {
        key.SetValue("MUIVerb", name);
        key.SetValue("Icon", $"\"{program}\",0");
    }

    private void Remove()
    {
        foreach (var key in new[] { ItemKey, EmptyPlaceKey, HandlerKey }) Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
    }

    private bool PointsHere()
    {
        using var server = Registry.CurrentUser.OpenSubKey($@"{HandlerKey}\LocalServer32");
        return server?.GetValue(null) as string == $"\"{program}\"";
    }

    private static void TellExplorer()
    {
        const int associationsChanged = 0x08000000;
        SHChangeNotify(associationsChanged, 0, 0, 0);
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int what, uint flags, nint first, nint second);
}
