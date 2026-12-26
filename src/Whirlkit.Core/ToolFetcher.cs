using System.IO.Compression;

namespace Whirlkit.Core;

/// <summary>Collects the newest tools and their licences in a folder. Only used when a release is made. On a Mac FFmpeg
/// is not among them: build/ffmpeg-mac.sh makes that.</summary>
public static class ToolFetcher
{
    public const string FFmpegRepository = "yt-dlp/FFmpeg-Builds";
    public const string FFmpegAsset = "ffmpeg-master-latest-win64-gpl-shared.zip";
    public const string ScriptsRepository = "quickjs-ng/quickjs";
    public static string ScriptsAsset { get; } = OperatingSystem.IsWindows() ? "qjs-windows-x86_64.exe" : "qjs-darwin-arm64";

    public static async Task FetchAsync(GitHubReleases releases, string folder, Action<string> report)
    {
        Directory.CreateDirectory(folder);
        var licences = Directory.CreateDirectory(Path.Combine(folder, "licenses")).FullName;

        var download = await GetAsync(VideoTools.DownloaderRepository, VideoTools.DownloaderAsset);
        await VideoTools.UnzipProgramAsync(download.File, Path.Combine(folder, VideoTools.DownloaderFolder));
        File.Delete(download.File);

        var scripts = await GetAsync(ScriptsRepository, ScriptsAsset);
        var engine = Path.Combine(folder, OperatingSystem.IsWindows() ? "qjs.exe" : "qjs");
        File.Move(scripts.File, engine);
        await File.WriteAllLinesAsync(Path.Combine(folder, VideoTools.VersionsFile), [$"yt-dlp {download.Tag}", $"QuickJS {scripts.Tag}"]);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(engine, File.GetUnixFileMode(engine) | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
            return;
        }

        var ffmpeg = await GetAsync(FFmpegRepository, FFmpegAsset);
        using (var zip = ZipFile.OpenRead(ffmpeg.File))
        {
            foreach (var entry in zip.Entries.Where(entry => entry.Name.Length > 0))
            {
                // The player and the files for programmers can stay out.
                if (entry.FullName.Contains("/bin/", StringComparison.Ordinal) && entry.Name != "ffplay.exe") entry.ExtractToFile(Path.Combine(folder, entry.Name));
                else if (entry.Name == "LICENSE.txt") entry.ExtractToFile(Path.Combine(licences, "FFmpeg.txt"));
            }
        }

        File.Delete(ffmpeg.File);

        async Task<(string File, string Tag)> GetAsync(string repository, string asset)
        {
            var release = await releases.LatestAsync(repository);
            var file = release.File(asset);
            report($"{asset} {release.Tag}, {ByteSize.Format(file.Size)}");
            var path = Path.Combine(folder, asset + ".download");
            await releases.DownloadAsync(file, path);
            return (path, release.Tag);
        }
    }
}
