using Microsoft.Win32;

namespace Whirlkit.Shell;

/// <summary>The per-user "run at sign-in" entry.</summary>
/// <param name="keyPath">Only tests use another place than Windows' own.</param>
internal sealed class StartWithWindows(string program, string keyPath = @"Software\Microsoft\Windows\CurrentVersion\Run")
{
    private const string Name = "Whirlkit";

    public static StartWithWindows Entry { get; } = new(Environment.ProcessPath!);

    private string Command => $"\"{program}\"";

    public bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath);
            return key?.GetValue(Name) is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(keyPath);
            if (value) key.SetValue(Name, Command);
            else key.DeleteValue(Name, throwOnMissingValue: false);
        }
    }

    /// <summary>
    /// Turns it on the very first time. After that only the user's own choice counts, but if Whirlkit was
    /// moved to another folder the entry follows it.
    /// </summary>
    public void SetUp(bool firstTime)
    {
        if (firstTime || Enabled) Enabled = true;
    }
}
