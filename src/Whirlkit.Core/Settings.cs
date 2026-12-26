using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Whirlkit.Core;

/// <summary>Kept in settings.json in <see cref="Folder"/>, so it can also be edited by hand.</summary>
public sealed record Settings
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        // Otherwise "Ctrl+Alt+W" is written as "Ctrl\u002BAlt\u002BW", which nobody wants to edit.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public string Hotkey { get; init; } = Core.Hotkey.Default.Text;
    public Surface Surface { get; init; } = Surface.Aubergine;
    public string Accent { get; init; } = Palette.Marigold;

    /// <summary>In percent.</summary>
    public int WheelSize { get; init; } = 100;

    public ConvertQuality ConvertQuality { get; init; } = ConvertQuality.High;
    public bool ClipboardHistory { get; init; } = true;
    public bool CheckForUpdates { get; init; } = true;

    /// <summary>
    /// True once starting with Windows, or at login on a Mac, has been turned on by itself. From then on Whirlkit leaves it as the user
    /// sets it. The choice itself is kept by the system, not here.
    /// </summary>
    public bool StartWithWindowsSetUp { get; init; }

    /// <summary>The same for the line in the right-click menu.</summary>
    public bool RightClickMenuSetUp { get; init; }

    /// <summary>The limit typed last time.</summary>
    public string SizeLimit { get; init; } = "200 KB";

    [JsonIgnore]
    public double WheelScale => Math.Clamp(WheelSize, 70, 130) / 100.0;

    /// <summary>Set WHIRLKIT_HOME to keep a second, separate Whirlkit, for example while working on it.</summary>
    [JsonIgnore]
    public static string? OwnHome { get; } = Environment.GetEnvironmentVariable("WHIRLKIT_HOME") is { Length: > 0 } home ? home : null;

    /// <summary>%LocalAppData%\Whirlkit, or ~/Library/Application Support/Whirlkit on a Mac.</summary>
    [JsonIgnore]
    public static string Folder { get; } = OwnHome
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Whirlkit");

    private static string FilePath => Path.Combine(Folder, "settings.json");

    /// <summary>A missing or broken file gives the defaults.</summary>
    public static Settings Load(out bool firstRun)
    {
        firstRun = !File.Exists(FilePath);
        if (firstRun)
        {
            var fresh = new Settings();
            fresh.Save();
            return fresh;
        }

        try
        {
            return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json) ?? new Settings();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Write(e);
            return new Settings();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write(e);
        }
    }
}
