namespace Whirlkit.Core;

/// <summary>Errors only, on this PC only: errors.log beside the settings.</summary>
public static class Log
{
    public static void Write(Exception error)
    {
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            File.AppendAllText(Path.Combine(Settings.Folder, "errors.log"), $"{DateTime.Now:s} {error}\n\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
