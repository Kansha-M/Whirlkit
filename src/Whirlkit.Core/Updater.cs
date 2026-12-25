using System.Diagnostics;
using System.Net;

namespace Whirlkit.Core;

/// <summary>
/// Replaces Whirlkit.exe with a newer one from GitHub. The running program's own file is never touched: it
/// reads its parts from that file as it needs them, and stops working if the file is renamed or replaced.
/// So the new program is saved beside it, started, and takes its place once the old one has closed.
/// </summary>
/// <param name="repository">"owner/name", or empty while Whirlkit has no public home.</param>
public sealed class Updater(GitHubReleases releases, string repository, Version current, string exePath)
{
    public const string AssetName = "Whirlkit.exe";

    /// <summary>The first argument of a new program that should take the place of an old one.</summary>
    public const string ReplaceArgument = "--replace";

    private string FreshPath => Path.ChangeExtension(exePath, ".new.exe");

    public bool Available => repository.Length > 0;

    /// <summary>The newest release if it is newer than this one, otherwise null.</summary>
    public async Task<Release?> CheckAsync(CancellationToken cancel = default)
    {
        if (!Available) return null;
        Release latest;
        try { latest = await releases.LatestAsync(repository, cancel); }
        // GitHub answers this while nothing has been released, and for a private repository.
        catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.NotFound) { return null; }

        return latest.Version is { } version && Trim(version) > Trim(current) ? latest : null;
    }

    /// <summary>
    /// Downloads and checks the new program. Returns its path: start it with <see cref="ReplaceArgument"/>,
    /// the path to replace and this process's number, and then close.
    /// </summary>
    public async Task<string> DownloadAsync(Release release, IProgress<long>? progress = null, CancellationToken cancel = default)
    {
        await releases.DownloadAsync(release.File(AssetName), FreshPath, progress, cancel);
        return FreshPath;
    }

    /// <summary>Runs in the new program: waits for the old one to close and puts a copy of itself in its place.</summary>
    public static async Task ReplaceAsync(string fresh, string target, int oldProcess)
    {
        try
        {
            using var old = Process.GetProcessById(oldProcess);
            await old.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        }
        catch (ArgumentException)
        {
            // It has closed already.
        }

        // Copy first and then swap in one step, so there is a whole program at that path at every moment.
        var copy = target + ".tmp";
        try
        {
            File.Copy(fresh, copy, overwrite: true);
            File.Move(copy, target, overwrite: true);
        }
        catch
        {
            SafeFile.TryDelete(copy);
            throw;
        }
    }

    /// <summary>Call at startup, to clear away the download the last update came from.</summary>
    public async Task RemoveLeftoverAsync()
    {
        // It may need a moment to close after starting this one.
        for (var attempt = 0; attempt < 20 && File.Exists(FreshPath); attempt++)
        {
            SafeFile.TryDelete(FreshPath);
            if (File.Exists(FreshPath)) await Task.Delay(500);
        }
    }

    /// <summary>1.2 and 1.2.0.0 are the same version.</summary>
    private static Version Trim(Version version) => new(version.Major, version.Minor, Math.Max(0, version.Build));
}
