using System.Security;

namespace Whirlkit.Shell;

/// <summary>Opens Whirlkit when the user signs in. The Mac shows it under "Login Items", where it can be turned off too.</summary>
/// <param name="folder">Only tests use another place than the Mac's own.</param>
internal sealed class AtLogin(string app, string folder)
{
    public const string Name = "io.github.kansha-m.whirlkit";

    /// <summary>Null when Whirlkit does not run from an app in a lasting place, for example from the disk image it came in.</summary>
    public static AtLogin? Entry { get; } = AppPath is { } app && !IsTemporary(app)
        ? new AtLogin(app, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents")) : null;

    /// <summary>Where Whirlkit.app is. Null while running from source.</summary>
    public static string? AppPath => Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(Environment.ProcessPath))) is { } app
        && app.EndsWith(".app", StringComparison.Ordinal) ? app : null;

    /// <summary>A disk image, or the hidden copy a Mac runs when a new app was not moved to Applications.</summary>
    public static bool IsTemporary(string app) => app.StartsWith("/Volumes/", StringComparison.Ordinal) || app.Contains("/AppTranslocation/", StringComparison.Ordinal);

    private string FilePath => Path.Combine(folder, Name + ".plist");

    public bool Enabled
    {
        get => File.Exists(FilePath) && File.ReadAllText(FilePath) == Content;
        set
        {
            if (!value)
            {
                File.Delete(FilePath);
                return;
            }

            Directory.CreateDirectory(folder);
            File.WriteAllText(FilePath, Content);
        }
    }

    private string Content => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0">
        <dict>
            <key>Label</key>
            <string>{Name}</string>
            <key>ProgramArguments</key>
            <array>
                <string>/usr/bin/open</string>
                <string>-g</string>
                <string>{SecurityElement.Escape(app)}</string>
            </array>
            <key>RunAtLoad</key>
            <true/>
            <key>AssociatedBundleIdentifiers</key>
            <string>{Name}</string>
        </dict>
        </plist>

        """;
}
