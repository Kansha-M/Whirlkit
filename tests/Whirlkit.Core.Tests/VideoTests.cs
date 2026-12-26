using System.IO.Compression;
using System.Text;

namespace Whirlkit.Core.Tests;

public sealed class VideoTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly CancellationToken _cancel = TestContext.Current.CancellationToken;

    public void Dispose() => _temp.Dispose();

    [Theory]
    [InlineData("https://example.com/watch?v=1", true)]
    [InlineData("  http://example.com/a.mp4 ", true)]
    [InlineData("--exec calc", false)]
    [InlineData("file:///C:/secret.txt", false)]
    [InlineData(@"C:\video.mp4", false)]
    [InlineData("hello", false)]
    [InlineData(null, false)]
    public void Only_web_links_are_accepted(string? text, bool accepted) =>
        Assert.Equal(accepted, VideoDownload.ParseLink(text) is not null);

    [Fact]
    public void The_link_comes_after_the_options_so_it_cannot_be_one()
    {
        var arguments = VideoDownload.Arguments(new VideoRequest(new Uri("https://example.com/v"), @"C:\out", VideoKind.Audio), Tools(@"C:\tools"), @"C:\work");
        Assert.Equal(["--", "https://example.com/v"], arguments.TakeLast(2));
        Assert.Contains("mp3", arguments);
        // The user's folder is never given to yt-dlp: it could delete an older video with the same title there.
        Assert.DoesNotContain(arguments, argument => argument.Contains(@"C:\out"));
    }

    [Theory]
    [InlineData("WHIRLKIT-PROGRESS|  42.5%", 0.425)]
    [InlineData("WHIRLKIT-PROGRESS|100%", 1.0)]
    [InlineData("WHIRLKIT-PROGRESS|N/A", null)]
    [InlineData("[download] Destination: x", null)]
    public void Reads_progress(string line, double? fraction) => Assert.Equal(fraction, VideoDownload.ParseProgress(line));

    [Theory]
    [InlineData("Unsupported URL: https://x", "There is no video Whirlkit can find at this link")]
    [InlineData("[x] It broke; please report this issue on https://github.com/yt-dlp", "It broke")]
    [InlineData("[youtube] aaaaaaaaaaa: This video is unavailable", "This video is unavailable")]
    [InlineData("[youtube] abc: Sign in to confirm your age. Use --cookies-from-browser or --cookies for the authentication.", "Sign in to confirm your age.")]
    [InlineData("[youtube] ZyexWWVBaLM: Unable to download API page: HTTPSConnection(host='www.youtube.com', port=443): Failed to resolve 'www.youtube.com' ([Errno 11001] getaddrinfo failed) (caused by TransportError(\"x\"))",
        "www.example.com could not be reached. Check your internet connection and try again.")]
    [InlineData("unable to download video data: HTTPSConnection(host='x', port=443): Read timed out.", "www.example.com could not be reached. Check your internet connection and try again.")]
    [InlineData(null, "The download did not finish")]
    public void Errors_are_put_in_plain_words(string? error, string shown) => Assert.Equal(shown, VideoDownload.Explain(error, new Uri("https://www.example.com/v")));

    [Fact]
    public void The_small_script_engine_is_used_and_only_that_one()
    {
        var arguments = VideoDownload.Arguments(new VideoRequest(new Uri("https://example.com/v"), @"C:\out", VideoKind.Video), Tools(@"C:\tools"), @"C:\work").ToList();
        Assert.Equal(["--no-js-runtimes", "--js-runtimes", "quickjs:" + Path.Combine(@"C:\tools", OperatingSystem.IsWindows() ? "qjs.exe" : "qjs")], arguments.GetRange(arguments.IndexOf("--no-js-runtimes"), 3));
    }

    [Fact]
    public async Task A_newer_downloader_is_fetched_once_and_then_used()
    {
        var home = Path.Combine(_temp.Path, "home");
        var ready = Path.Combine(home, "ours");
        Directory.CreateDirectory(ready);
        File.WriteAllText(Path.Combine(ready, VideoTools.VersionsFile), "QuickJS v1\nyt-dlp 2026.12.12\n");
        var github = new FakeGitHub();
        var tools = new VideoTools(github.Releases, home, null, ready);
        Assert.True(tools.ShouldLookForNewer);

        github.Publish(VideoTools.DownloaderRepository, "2026.12.12", (VideoTools.DownloaderAsset, Zip(Program)));
        Assert.False(await tools.GetNewerAsync(_cancel));
        Assert.Equal(Path.Combine(ready, "yt-dlp", Program), tools.Downloader);
        Assert.False(tools.ShouldLookForNewer);

        github.Publish(VideoTools.DownloaderRepository, "2027.01.05", (VideoTools.DownloaderAsset, Zip(Program, "_internal/base.zip")));
        Assert.True(await tools.GetNewerAsync(_cancel));
        Assert.Equal(Path.Combine(home, "newer", Program), tools.Downloader);
        Assert.False(await tools.GetNewerAsync(_cancel));
    }

    [Fact]
    public async Task Looking_is_remembered_even_before_there_is_a_folder_for_it()
    {
        var ready = Directory.CreateDirectory(Path.Combine(_temp.Path, "ours")).FullName;
        File.WriteAllText(Path.Combine(ready, VideoTools.VersionsFile), "yt-dlp 2026.12.12");
        var github = new FakeGitHub();
        github.Publish(VideoTools.DownloaderRepository, "2026.12.12");
        var tools = new VideoTools(github.Releases, Path.Combine(_temp.Path, "not", "there", "yet"), null, ready);
        Assert.False(await tools.GetNewerAsync(_cancel));
        Assert.False(tools.ShouldLookForNewer);
    }

    [Fact]
    public async Task An_update_of_Whirlkit_with_a_newer_downloader_wins_over_one_fetched_before()
    {
        var home = Path.Combine(_temp.Path, "home");
        var ready = Directory.CreateDirectory(Path.Combine(_temp.Path, "ours")).FullName;
        File.WriteAllText(Path.Combine(ready, VideoTools.VersionsFile), "yt-dlp 2026.12.12");
        var github = new FakeGitHub();
        github.Publish(VideoTools.DownloaderRepository, "2027.01.05", (VideoTools.DownloaderAsset, Zip(Program)));
        var tools = new VideoTools(github.Releases, home, null, ready);
        Assert.True(await tools.GetNewerAsync(_cancel));
        Assert.Contains("newer", tools.Downloader);

        File.WriteAllText(Path.Combine(ready, VideoTools.VersionsFile), "yt-dlp 2027.02.01");
        Assert.Contains("ours", tools.Downloader);
        Assert.False(await tools.GetNewerAsync(_cancel));
    }

    /// <summary>What yt-dlp's program is called on this system.</summary>
    private static readonly string Program = OperatingSystem.IsWindows() ? "yt-dlp.exe" : "yt-dlp_macos";

    [Fact]
    public async Task A_damaged_newer_downloader_leaves_ours_in_use()
    {
        var home = Directory.CreateDirectory(Path.Combine(_temp.Path, "home")).FullName;
        var github = new FakeGitHub();
        github.Publish(VideoTools.DownloaderRepository, "2027.01.05", corrupt: true, (VideoTools.DownloaderAsset, Zip(Program)));
        var tools = new VideoTools(github.Releases, home, null, Path.Combine(home, "ours"));
        await Assert.ThrowsAsync<InvalidDataException>(() => tools.GetNewerAsync(_cancel));
        Assert.Contains("ours", tools.Downloader);
        Assert.Empty(_temp.Names());
    }

    [Fact]
    public async Task A_release_gets_the_programs_and_their_licences_but_not_the_rest()
    {
        var github = new FakeGitHub();
        github.Publish(VideoTools.DownloaderRepository, "2026.12.12", (VideoTools.DownloaderAsset, Zip(Program, "_internal/base.zip")));
        github.Publish(ToolFetcher.ScriptsRepository, "v0.19.0", (ToolFetcher.ScriptsAsset, Encoding.UTF8.GetBytes("engine")));
        github.Publish(ToolFetcher.FFmpegRepository, "latest", (ToolFetcher.FFmpegAsset,
            Zip("ff/LICENSE.txt", "ff/bin/ffmpeg.exe", "ff/bin/ffplay.exe", "ff/bin/ffprobe.exe", "ff/bin/avcodec.dll", "ff/doc/manual.html")));
        await ToolFetcher.FetchAsync(github.Releases, Path.Combine(_temp.Path, "t"), _ => { });
        string[] expected = OperatingSystem.IsWindows()
            ? ["avcodec.dll", "ffmpeg.exe", "ffprobe.exe", "licenses/FFmpeg.txt", "qjs.exe", "versions.txt", "yt-dlp/_internal/base.zip", "yt-dlp/yt-dlp.exe"]
            : ["qjs", "versions.txt", "yt-dlp/_internal/base.zip", "yt-dlp/yt-dlp_macos"];
        Assert.Equal(expected, _temp.Names().Select(name => name[2..].Replace('\\', '/')));
        Assert.Equal(["yt-dlp 2026.12.12", "QuickJS v0.19.0"], File.ReadAllLines(Path.Combine(_temp.Path, "t", "versions.txt")));
    }

    private static VideoTools Tools(string folder) => new(new FakeGitHub().Releases, "home", null, folder);

    private static byte[] Zip(params string[] entries)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            foreach (var entry in entries) zip.CreateEntry(entry).Open().Dispose();
        return stream.ToArray();
    }
}
