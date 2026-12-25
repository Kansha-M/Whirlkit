using System.Globalization;
using System.Text.Json;

namespace Whirlkit.Core;

public enum MediaFormat { Mp4, WebM, Gif, Mp3, M4a, Wav, Flac, Ogg }

/// <summary>What is inside a video or sound file.</summary>
/// <param name="Picture">The video codec, such as "h264". Null for sound files, also when they carry a cover picture.</param>
/// <param name="Pixels">How the picture stores its colours. Many players only take "yuv420p".</param>
/// <param name="Sound">The audio codec, such as "aac", or null.</param>
public sealed record MediaInfo(TimeSpan Length, string? Picture, string? Pixels, string? Sound);

/// <summary>Converts video and sound with FFmpeg. The original is never changed.</summary>
public static class MediaConvert
{
    /// <summary>A GIF is so big for what it shows that a whole film would fill the disk.</summary>
    public const int GifSeconds = 15;

    private static readonly HashSet<string> Video = Extensions("mp4 mkv mov avi webm wmv m4v flv 3gp mpg mpeg ts");
    private static readonly HashSet<string> Audio = Extensions("mp3 wav flac aac ogg m4a opus wma");

    public static bool IsVideo(string path) => Video.Contains(Path.GetExtension(path));

    public static bool IsAudio(string path) => Audio.Contains(Path.GetExtension(path));

    public static async Task<FileOutcome> RunAsync(string path, MediaFormat to, ConvertQuality quality, VideoTools tools,
        IProgress<double>? progress, CancellationToken cancel)
    {
        var info = await ReadAsync(path, tools, cancel);
        if (cancel.IsCancellationRequested) return FileOutcome.Skip(path, "Cancelled");
        if (info is null) return FileOutcome.Fail(path, "This file could not be read");
        if (ReasonToLeave(path, to, info) is { } reason) return FileOutcome.Skip(path, reason);

        var folder = Path.GetDirectoryName(path)!;
        var temp = SafeFile.TempPathIn(folder);
        try
        {
            var length = to == MediaFormat.Gif ? Math.Min(info.Length.TotalSeconds, GifSeconds) : info.Length.TotalSeconds;
            var code = await ToolProcess.RunAsync(tools.Converter, Arguments(path, temp, to, quality, info),
                line =>
                {
                    if (ParseProgress(line) is { } seconds && length > 0) progress?.Report(Math.Clamp(seconds / length, 0, 1));
                },
                _ => { }, cancel, gently: true);

            if (cancel.IsCancellationRequested) return FileOutcome.Skip(path, "Cancelled");
            if (code != 0 || !File.Exists(temp) || new FileInfo(temp).Length == 0) return FileOutcome.Fail(path, "This file could not be converted");

            var output = SafeFile.MoveToFreeName(temp, Path.Combine(folder, Path.GetFileNameWithoutExtension(path) + ExtensionOf(to)));
            return new FileOutcome(path, OutcomeKind.Done, output, new FileInfo(path).Length, new FileInfo(output).Length);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return FileOutcome.Fail(path, e.Message);
        }
        finally
        {
            SafeFile.TryDelete(temp);
        }
    }

    internal static string? ReasonToLeave(string path, MediaFormat to, MediaInfo info)
    {
        var name = ExtensionOf(to)[1..].ToUpperInvariant();
        if (info.Picture is null && to is MediaFormat.Mp4 or MediaFormat.WebM or MediaFormat.Gif) return "This is a sound file, without a picture";
        if (info.Sound is null && IsSound(to)) return "This video has no sound";
        var same = Path.GetExtension(path).Equals(ExtensionOf(to), StringComparison.OrdinalIgnoreCase);
        // An MP4 can hold a kind of video many players refuse. Converting that one is worth it.
        return same && (to != MediaFormat.Mp4 || PlaysEverywhere(info)) ? $"Already {name}" : null;
    }

    internal static IReadOnlyList<string> Arguments(string input, string output, MediaFormat to, ConvertQuality quality, MediaInfo info)
    {
        // Lower means better for these encoders.
        var (h264, vp9) = quality switch
        {
            ConvertQuality.High => ("20", "31"),
            ConvertQuality.Medium => ("24", "36"),
            _ => ("29", "42"),
        };

        string[] sound = to switch
        {
            MediaFormat.Mp3 => ["-c:a", "libmp3lame", "-q:a", "2", "-id3v2_version", "3"],
            MediaFormat.M4a when info.Sound == "aac" => ["-c:a", "copy"],
            MediaFormat.M4a => ["-c:a", "aac", "-b:a", "192k"],
            MediaFormat.Wav => ["-c:a", "pcm_s16le"],
            MediaFormat.Flac => ["-c:a", "flac"],
            MediaFormat.Ogg => ["-c:a", "libvorbis", "-q:a", "6"],
            _ => [],
        };

        string[] work = to switch
        {
            // Only the box is wrong, not what is inside: moving it over takes seconds and loses nothing.
            MediaFormat.Mp4 when PlaysEverywhere(info) => ["-map", "0:v:0", "-map", "0:a:0?", "-c", "copy", "-movflags", "+faststart"],
            MediaFormat.Mp4 =>
            [
                "-map", "0:v:0", "-map", "0:a:0?", "-c:v", "libx264", "-preset", "veryfast", "-crf", h264, "-pix_fmt", "yuv420p",
                // H.264 needs an even width and height.
                "-vf", "scale=trunc(iw/2)*2:trunc(ih/2)*2", "-c:a", "aac", "-b:a", "160k", "-movflags", "+faststart",
            ],
            MediaFormat.WebM =>
            [
                "-map", "0:v:0", "-map", "0:a:0?", "-c:v", "libvpx-vp9", "-crf", vp9, "-b:v", "0", "-row-mt", "1", "-deadline", "good", "-cpu-used", "5",
                "-pix_fmt", "yuv420p", "-c:a", "libopus", "-b:a", "128k",
            ],
            MediaFormat.Gif =>
            [
                "-t", GifSeconds.ToString(CultureInfo.InvariantCulture), "-an", "-filter_complex",
                "[0:v:0]fps=12,scale='min(640,iw)':-2:flags=lanczos,split[a][b];[a]palettegen[p];[b][p]paletteuse", "-loop", "0",
            ],
            _ => ["-map", "0:a:0", "-vn", "-map_metadata", "0", .. sound],
        };

        return
        [
            "-hide_banner", "-nostdin", "-v", "error", "-y", "-progress", "pipe:1", "-nostats",
            // A file that is secretly a playlist must not make FFmpeg open web addresses.
            "-protocol_whitelist", "file", "-i", input,
            .. work, "-sn", "-dn", "-f", Container(to), output,
        ];
    }

    /// <summary>Reads the seconds done so far, or null for other lines.</summary>
    internal static double? ParseProgress(string line)
    {
        const string mark = "out_time_us=";
        return line.StartsWith(mark, StringComparison.Ordinal) && long.TryParse(line.AsSpan(mark.Length), out var microseconds) && microseconds >= 0
            ? microseconds / 1e6
            : null;
    }

    internal static MediaInfo? ParseInfo(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            string? picture = null, pixels = null, sound = null;
            foreach (var stream in document.RootElement.GetProperty("streams").EnumerateArray())
            {
                var codec = Text(stream, "codec_name");
                var kind = Text(stream, "codec_type");
                // A song's cover counts as a video stream too.
                var cover = stream.TryGetProperty("disposition", out var marks) && marks.TryGetProperty("attached_pic", out var attached) && attached.GetInt32() == 1;
                if (kind == "video" && !cover && picture is null) (picture, pixels) = (codec, Text(stream, "pix_fmt"));
                else if (kind == "audio") sound ??= codec;
            }

            if (picture is null && sound is null) return null;
            var length = document.RootElement.TryGetProperty("format", out var format)
                         && double.TryParse(Text(format, "duration"), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) ? seconds : 0;
            return new MediaInfo(TimeSpan.FromSeconds(Math.Max(0, length)), picture, pixels, sound);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or OverflowException)
        {
            return null;
        }

        static string? Text(JsonElement from, string name) => from.TryGetProperty(name, out var value) ? value.GetString() : null;
    }

    private static async Task<MediaInfo?> ReadAsync(string path, VideoTools tools, CancellationToken cancel)
    {
        var json = new System.Text.StringBuilder();
        await ToolProcess.RunAsync(tools.Inspector,
            ["-v", "error", "-protocol_whitelist", "file", "-print_format", "json", "-show_format", "-show_streams", path],
            line => json.AppendLine(line), _ => { }, cancel);
        return ParseInfo(json.ToString());
    }

    private static bool PlaysEverywhere(MediaInfo info) =>
        info is { Picture: "h264", Pixels: "yuv420p" or "yuvj420p", Sound: null or "aac" or "mp3" };

    private static bool IsSound(MediaFormat format) => format is MediaFormat.Mp3 or MediaFormat.M4a or MediaFormat.Wav or MediaFormat.Flac or MediaFormat.Ogg;

    private static string ExtensionOf(MediaFormat format) => "." + format.ToString().ToLowerInvariant();

    private static string Container(MediaFormat format) => format switch
    {
        MediaFormat.Mp4 => "mp4",
        // FFmpeg's name for the kind of MP4 that iTunes and phones expect.
        MediaFormat.M4a => "ipod",
        _ => format.ToString().ToLowerInvariant(),
    };

    private static HashSet<string> Extensions(string names) =>
        new(names.Split(' ').Select(name => "." + name), StringComparer.OrdinalIgnoreCase);
}
