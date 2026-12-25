using System.Globalization;
using System.Text.RegularExpressions;

namespace Whirlkit.Core;

public enum VideoKind { Video, Audio }

public sealed record VideoRequest(Uri Url, string Folder, VideoKind Kind);

/// <summary>Runs yt-dlp for one link.</summary>
public static partial class VideoDownload
{
    private const string ProgressMark = "WHIRLKIT-PROGRESS|";
    private const string FileMark = "WHIRLKIT-FILE|";

    /// <summary>Accepts web links only. Other text could be read as an option or a local file.</summary>
    public static Uri? ParseLink(string? text) =>
        Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var url) && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp)
            ? url
            : null;

    public static IReadOnlyList<string> Arguments(VideoRequest request, VideoTools tools, string workFolder) =>
    [
        "--ignore-config",
        "--no-playlist",
        "--no-mtime",
        "--windows-filenames",
        "--trim-filenames", "150",
        "--encoding", "utf-8",
        "--ffmpeg-location", tools.Folder,
        "--no-js-runtimes",
        "--js-runtimes", "quickjs:" + tools.Scripts,
        "--paths", workFolder,
        "--output", "%(title)s.%(ext)s",
        "--progress",
        "--newline",
        "--progress-template", $"download:{ProgressMark}%(progress._percent_str)s",
        "--print", $"after_move:{FileMark}%(filepath)s",
        // H.264 up to 1080p plays everywhere. Anything else is used only when a site has no such version.
        .. request.Kind == VideoKind.Video
            ? new[] { "--format-sort", "res:1080,vcodec:h264,acodec:aac", "--merge-output-format", "mp4", "--remux-video", "mp4" }
            : ["--extract-audio", "--audio-format", "mp3", "--audio-quality", "0"],
        "--",
        request.Url.AbsoluteUri,
    ];

    /// <summary>Reads 0 to 1 out of a progress line, or null for other lines.</summary>
    public static double? ParseProgress(string line) =>
        line.StartsWith(ProgressMark, StringComparison.Ordinal)
        && double.TryParse(line[ProgressMark.Length..].Trim().TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var percent)
            ? Math.Clamp(percent / 100, 0, 1)
            : null;

    public static async Task<FileOutcome> RunAsync(VideoRequest request, VideoTools tools, IProgress<double>? progress, CancellationToken cancel)
    {
        // yt-dlp works in an empty folder of its own. In the user's folder it would take an earlier video with the
        // same title for its own work, and delete it after making an MP3.
        var work = SafeFile.TempPathIn(request.Folder);
        try
        {
            Directory.CreateDirectory(work).Attributes |= FileAttributes.Hidden;
            string? file = null, error = null;
            var code = await ToolProcess.RunAsync(tools.Downloader, Arguments(request, tools, work),
                line =>
                {
                    if (line.StartsWith(FileMark, StringComparison.Ordinal)) file = line[FileMark.Length..].Trim();
                    else if (ParseProgress(line) is { } fraction) progress?.Report(fraction);
                },
                line =>
                {
                    if (line.StartsWith("ERROR:", StringComparison.Ordinal)) error = line["ERROR:".Length..].Trim();
                }, cancel);

            var link = request.Url.AbsoluteUri;
            if (cancel.IsCancellationRequested) return FileOutcome.Skip(link, "Cancelled");
            if (code != 0 || !File.Exists(file)) return FileOutcome.Fail(link, Explain(error, request.Url));

            var saved = SafeFile.MoveToFreeName(file, Path.Combine(request.Folder, Path.GetFileName(file)));
            return new FileOutcome(link, OutcomeKind.Done, saved, 0, new FileInfo(saved).Length);
        }
        finally
        {
            SafeFile.TryDelete(work);
        }
    }

    /// <summary>What yt-dlp says when the site was never reached, or the connection was lost on the way.</summary>
    private static readonly string[] _noConnection =
        ["Failed to resolve", "getaddrinfo failed", "Failed to establish a new connection", "unreachable", "timed out", "Connection aborted", "Remote end closed connection"];

    /// <summary>Where the part begins that is not meant for the person who only wants a video.</summary>
    private static readonly string[] _notForPeople = ["; please report", " (caused by", " Use --"];

    /// <summary>yt-dlp's own words are often long and meant for its bug tracker.</summary>
    internal static string Explain(string? error, Uri link)
    {
        if (error is null) return "The download did not finish";
        if (error.Contains("Unsupported URL", StringComparison.OrdinalIgnoreCase)) return "There is no video Whirlkit can find at this link";
        // A mistyped address looks the same as no internet, so name the site.
        if (_noConnection.Any(words => error.Contains(words, StringComparison.OrdinalIgnoreCase))) return $"{link.Host} could not be reached. Check your internet connection and try again.";

        var text = SiteAndNumber().Replace(error, "");
        foreach (var words in _notForPeople)
            if (text.IndexOf(words, StringComparison.OrdinalIgnoreCase) is > 0 and var end) text = text[..end];
        return text.Length > 220 ? text[..220] + "…" : text;
    }

    /// <summary>"[youtube] ZyexWWVBaLM: " in front of the reason.</summary>
    [GeneratedRegex(@"^\[[^\]]+\] (\S+: )?")]
    private static partial Regex SiteAndNumber();
}
