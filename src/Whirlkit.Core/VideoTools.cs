using System.IO.Compression;

namespace Whirlkit.Core;

/// <summary>
/// The programs that download and convert video. They are inside Whirlkit.exe and unpacked the first time one
/// is needed, so converting never needs the internet.
/// </summary>
/// <param name="home">Where they go. Holds one folder per version, and a newer yt-dlp if there is one.</param>
/// <param name="pack">Null while working on Whirlkit without a pack.</param>
/// <param name="ready">A folder that has the tools already. For tests, and for running from source.</param>
public sealed class VideoTools(GitHubReleases releases, string home, ToolPack? pack, string? ready = null)
{
    public const string DownloaderRepository = "yt-dlp/yt-dlp";
    public const string DownloaderAsset = "yt-dlp_win.zip";
    public const string DownloaderFolder = "yt-dlp";

    /// <summary>The file in the pack that says which versions are inside, one per line: a name, a space, the version.</summary>
    public const string VersionsFile = "versions.txt";

    private readonly Lock _preparing = new();

    public string Folder { get; } = ready ?? Path.Combine(home, pack?.Id ?? "none");

    private string Newer => Path.Combine(home, "newer");

    /// <summary>Its date says when we last looked for a newer yt-dlp.</summary>
    private string Checked => Path.Combine(home, "checked");

    /// <summary>False only when Whirlkit was built without the tools.</summary>
    public bool Available => pack is not null || File.Exists(Converter);

    public string Downloader => File.Exists(Path.Combine(Newer, "yt-dlp.exe")) ? Path.Combine(Newer, "yt-dlp.exe") : Path.Combine(Folder, DownloaderFolder, "yt-dlp.exe");

    public string Converter => Path.Combine(Folder, "ffmpeg.exe");

    /// <summary>Says what is inside a file.</summary>
    public string Inspector => Path.Combine(Folder, "ffprobe.exe");

    /// <summary>The JavaScript engine yt-dlp needs for YouTube.</summary>
    public string Scripts => Path.Combine(Folder, "qjs.exe");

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
        var found = latest.Tag != DownloaderVersion();
        if (found)
        {
            var zip = SafeFile.TempPathIn(home);
            var fresh = SafeFile.TempPathIn(home);
            try
            {
                await releases.DownloadAsync(latest.File(DownloaderAsset), zip, cancel: cancel);
                await Task.Run(() => ZipFile.ExtractToDirectory(zip, fresh), cancel);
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

    private string? DownloaderVersion() => new[] { Newer, Folder }.Select(folder => Path.Combine(folder, VersionsFile)).Where(File.Exists)
        .SelectMany(File.ReadLines).FirstOrDefault(line => line.StartsWith(DownloaderFolder + " ", StringComparison.Ordinal))?[(DownloaderFolder.Length + 1)..];
}
