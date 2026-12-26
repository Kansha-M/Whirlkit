using System.IO.Compression;

namespace Whirlkit.Core;

/// <summary>
/// The programs that download and convert video. On Windows they are inside Whirlkit.exe and unpacked the first
/// time one is needed. The Mac app has them in a folder. Either way converting never needs the internet.
/// </summary>
/// <param name="home">Where they go. Holds one folder per version, and a newer yt-dlp if there is one.</param>
/// <param name="pack">Null on a Mac, and while working on Whirlkit without a pack.</param>
/// <param name="ready">A folder that has the tools already: the one in the Mac app, or one for tests.</param>
public sealed class VideoTools(GitHubReleases releases, string home, ToolPack? pack, string? ready = null)
{
    public const string DownloaderRepository = "yt-dlp/yt-dlp";
    public static string DownloaderAsset { get; } = OperatingSystem.IsWindows() ? "yt-dlp_win.zip" : "yt-dlp_macos.zip";
    public const string DownloaderFolder = "yt-dlp";

    /// <summary>The file in the pack that says which versions are inside, one per line: a name, a space, the version.</summary>
    public const string VersionsFile = "versions.txt";

    private static readonly string DownloaderProgram = OperatingSystem.IsWindows() ? "yt-dlp.exe" : "yt-dlp_macos";

    private readonly Lock _preparing = new();

    public string Folder { get; } = ready ?? Path.Combine(home, pack?.Id ?? "none");

    private string Newer => Path.Combine(home, "newer");

    /// <summary>Its date says when we last looked for a newer yt-dlp.</summary>
    private string Checked => Path.Combine(home, "checked");

    /// <summary>False only when Whirlkit was built without the tools.</summary>
    public bool Available => pack is not null || File.Exists(Converter);

    /// <summary>A downloaded one is only used while it is newer than ours: an update of Whirlkit can bring a newer one still.</summary>
    public string Downloader => File.Exists(Path.Combine(Newer, DownloaderProgram)) && string.CompareOrdinal(VersionIn(Newer), VersionIn(Folder)) > 0
        ? Path.Combine(Newer, DownloaderProgram) : Path.Combine(Folder, DownloaderFolder, DownloaderProgram);

    public string Converter => Program("ffmpeg");

    /// <summary>Says what is inside a file.</summary>
    public string Inspector => Program("ffprobe");

    /// <summary>The JavaScript engine yt-dlp needs for YouTube.</summary>
    public string Scripts => Program("qjs");

    private string Program(string name) => Path.Combine(Folder, OperatingSystem.IsWindows() ? name + ".exe" : name);

    /// <summary>Unpacks the tools if that has not been done. Takes a second or two.</summary>
    public void Prepare()
    {
        lock (_preparing)
        {
            if (File.Exists(Converter)) return;
            if (pack is null) throw new InvalidDataException("This Whirlkit was built without the video tools.");

            pack.Unpack(Folder);
            // Tools of an older Whirlkit. That includes a downloaded yt-dlp, which may be older than ours now.
            foreach (var old in Directory.EnumerateFileSystemEntries(home).Where(entry => !entry.Equals(Folder, StringComparison.OrdinalIgnoreCase)).ToList())
                SafeFile.TryDelete(old);
        }
    }

    /// <summary>Sites change and an old yt-dlp stops working, so it is worth looking for a newer one now and then.</summary>
    public bool ShouldLookForNewer => !File.Exists(Checked) || File.GetLastWriteTimeUtc(Checked) < DateTime.UtcNow.AddDays(-7);

    /// <summary>Gets a newer yt-dlp if there is one. Returns false if ours is the newest.</summary>
    public async Task<bool> GetNewerAsync(CancellationToken cancel = default)
    {
        var latest = await releases.LatestAsync(DownloaderRepository, cancel);
        var found = string.CompareOrdinal(latest.Tag, VersionIn(Newer)) > 0 && string.CompareOrdinal(latest.Tag, VersionIn(Folder)) > 0;
        Directory.CreateDirectory(home);
        if (found)
        {
            var zip = SafeFile.TempPathIn(home);
            var fresh = SafeFile.TempPathIn(home);
            try
            {
                await releases.DownloadAsync(latest.File(DownloaderAsset), zip, cancel: cancel);
                await UnzipProgramAsync(zip, fresh);
                await File.WriteAllTextAsync(Path.Combine(fresh, VersionsFile), $"{DownloaderFolder} {latest.Tag}", cancel);
                if (Directory.Exists(Newer)) Directory.Delete(Newer, recursive: true);
                Directory.Move(fresh, Newer);
            }
            finally
            {
                SafeFile.TryDelete(zip);
                if (Directory.Exists(fresh)) SafeFile.TryDelete(fresh);
            }
        }

        await File.WriteAllTextAsync(Checked, "", cancel);
        return found;
    }

    /// <summary>On a Mac its own unpacker is needed: programs there hold links between files, which .NET would write as text.</summary>
    internal static async Task UnzipProgramAsync(string zip, string folder)
    {
        if (OperatingSystem.IsWindows()) await Task.Run(() => ZipFile.ExtractToDirectory(zip, folder));
        else if (await ToolProcess.RunAsync("/usr/bin/ditto", ["-x", "-k", zip, folder], _ => { }, _ => { }, CancellationToken.None) != 0)
            throw new InvalidDataException("The new video downloader could not be unpacked");
    }

    /// <summary>The version of yt-dlp in a folder, such as "2026.12.12". They sort like text. Null if there is none.</summary>
    private static string? VersionIn(string folder) => Path.Combine(folder, VersionsFile) is var file && File.Exists(file)
        ? File.ReadLines(file).FirstOrDefault(line => line.StartsWith(DownloaderFolder + " ", StringComparison.Ordinal))?[(DownloaderFolder.Length + 1)..] : null;
}
