namespace Whirlkit.Core.Tests;

public sealed class MediaTests
{
    private static readonly MediaInfo Phone = new(TimeSpan.FromSeconds(20), "hevc", "yuv420p10le", "aac");
    private static readonly MediaInfo Common = new(TimeSpan.FromSeconds(20), "h264", "yuv420p", "aac");
    private static readonly MediaInfo Song = new(TimeSpan.FromSeconds(200), null, null, "mp3");

    private static string Line(MediaFormat to, MediaInfo info, ConvertQuality quality = ConvertQuality.High) =>
        string.Join(' ', MediaConvert.Arguments(@"C:\in.mov", @"C:\out.tmp", to, quality, info));

    [Fact]
    public void Video_that_already_plays_everywhere_is_moved_over_without_loss()
    {
        Assert.Contains("-c copy", Line(MediaFormat.Mp4, Common));
        Assert.Contains("libx264", Line(MediaFormat.Mp4, Phone));
    }

    [Fact]
    public void Quality_reaches_the_encoder()
    {
        Assert.Contains("-crf 20", Line(MediaFormat.Mp4, Phone));
        Assert.Contains("-crf 29", Line(MediaFormat.Mp4, Phone, ConvertQuality.Low));
    }

    [Fact]
    public void Ffmpeg_may_only_read_files() =>
        Assert.All(Enum.GetValues<MediaFormat>(), format => Assert.Contains("-protocol_whitelist file -i C:\\in.mov", Line(format, Phone)));

    [Theory]
    [InlineData("a.mp4", MediaFormat.Mp4, "Already MP4")]
    [InlineData("a.mov", MediaFormat.Mp4, null)]
    [InlineData("a.mp4", MediaFormat.Mp3, null)]
    public void Files_that_need_nothing_are_left_alone(string name, MediaFormat to, string? reason) =>
        Assert.Equal(reason, MediaConvert.ReasonToLeave(name, to, Common));

    [Fact]
    public void An_mp4_many_players_refuse_is_still_converted() => Assert.Null(MediaConvert.ReasonToLeave("iphone.mp4", MediaFormat.Mp4, Phone));

    [Fact]
    public void What_is_missing_is_said()
    {
        Assert.Equal("This is a sound file, without a picture", MediaConvert.ReasonToLeave("a.mp3", MediaFormat.Mp4, Song));
        Assert.Equal("This video has no sound", MediaConvert.ReasonToLeave("a.mp4", MediaFormat.Mp3, Common with { Sound = null }));
        Assert.Equal("Already MP3", MediaConvert.ReasonToLeave("a.mp3", MediaFormat.Mp3, Song));
    }

    [Fact]
    public void A_songs_cover_is_not_taken_for_a_video()
    {
        const string json = """
            {"streams":[{"codec_name":"mp3","codec_type":"audio","disposition":{"attached_pic":0}},
                        {"codec_name":"mjpeg","codec_type":"video","pix_fmt":"yuvj420p","disposition":{"attached_pic":1}}],
             "format":{"duration":"200.0"}}
            """;
        Assert.Equal(Song, MediaConvert.ParseInfo(json));
        Assert.Null(MediaConvert.ParseInfo("{}"));
        Assert.Null(MediaConvert.ParseInfo(""));
    }

    [Theory]
    [InlineData("out_time_us=2500000", 2.5)]
    [InlineData("out_time_us=N/A", null)]
    [InlineData("speed=2x", null)]
    public void Reads_progress(string line, double? seconds) => Assert.Equal(seconds, MediaConvert.ParseProgress(line));
}

/// <summary>Runs the real FFmpeg on a clip it makes itself. Set WHIRLKIT_TOOLS to a folder that has it.</summary>
public sealed class RealMediaTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly VideoTools _tools = new(new FakeGitHub().Releases, "home", null, Environment.GetEnvironmentVariable("WHIRLKIT_TOOLS") ?? "none");

    public RealMediaTests() => Assert.SkipUnless(_tools.Available, "Set WHIRLKIT_TOOLS to a folder with ffmpeg.exe and ffprobe.exe");

    public void Dispose() => _temp.Dispose();

    /// <summary>Three seconds of moving picture with a tone, in a form many players refuse.</summary>
    private async Task<string> ClipAsync(string name, params string[] options)
    {
        var path = Path.Combine(_temp.Path, name);
        string[] all = ["-v", "error", "-y", "-f", "lavfi", "-i", "testsrc=size=321x241:rate=24:duration=3", "-f", "lavfi", "-i", "sine=duration=3", .. options, path];
        Assert.Equal(0, await ToolProcess.RunAsync(_tools.Converter, all, _ => { }, _ => { }, default));
        return path;
    }

    private Task<FileOutcome> ConvertAsync(string path, MediaFormat to, IProgress<double>? progress = null, CancellationToken cancel = default) =>
        MediaConvert.RunAsync(path, to, ConvertQuality.Medium, _tools, progress, cancel);

    [Theory]
    [InlineData(MediaFormat.Mp4, "clip.mp4")]
    [InlineData(MediaFormat.WebM, "clip.webm")]
    [InlineData(MediaFormat.Gif, "clip.gif")]
    [InlineData(MediaFormat.Mp3, "clip.mp3")]
    [InlineData(MediaFormat.M4a, "clip.m4a")]
    [InlineData(MediaFormat.Wav, "clip.wav")]
    [InlineData(MediaFormat.Flac, "clip.flac")]
    [InlineData(MediaFormat.Ogg, "clip.ogg")]
    public async Task Converts_a_video(MediaFormat to, string made)
    {
        var clip = await ClipAsync("clip.mkv", "-c:v", "mpeg4", "-c:a", "ac3");
        var progress = new List<double>();
        var result = await ConvertAsync(clip, to, new Direct(progress.Add));
        Assert.Equal((OutcomeKind.Done, null), (result.Kind, result.Reason));
        Assert.Equal(new[] { "clip.mkv", made }.Order(), _temp.Names());
        Assert.Equal(1, progress[^1], 0.1);
        // Reading it back proves it is a whole file: a second conversion starts from it.
        var again = await ConvertAsync(result.Output!, to == MediaFormat.Gif ? MediaFormat.Mp4 : to == MediaFormat.Mp3 ? MediaFormat.Wav : MediaFormat.Mp3);
        Assert.Equal((OutcomeKind.Done, null), (again.Kind, again.Reason));
    }

    [Fact]
    public async Task Cancelling_leaves_nothing_behind()
    {
        var clip = await ClipAsync("clip.mkv", "-c:v", "mpeg4");
        using var stop = new CancellationTokenSource(150);
        var result = await ConvertAsync(clip, MediaFormat.WebM, cancel: stop.Token);
        Assert.Equal("Cancelled", result.Reason);
        Assert.Equal(["clip.mkv"], _temp.Names());
    }

    [Fact]
    public async Task Something_that_is_not_a_video_fails_politely()
    {
        var result = await ConvertAsync(_temp.File("fake.mp4", "hello"), MediaFormat.Mp3);
        Assert.Equal((OutcomeKind.Failed, "This file could not be read"), (result.Kind, result.Reason));
        Assert.Equal(["fake.mp4"], _temp.Names());
    }

    private sealed class Direct(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
