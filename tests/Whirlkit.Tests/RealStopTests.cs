using System.Diagnostics;
using System.Net.Http;
using Whirlkit.Core;
using Whirlkit.Ui;

namespace Whirlkit.Tests;

/// <summary>Needs FFmpeg (set WHIRLKIT_TOOLS) and shows a message on the screen, so it only runs with -explicit only.</summary>
public sealed class RealStopTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly VideoTools _tools = new(new GitHubReleases(new HttpClient()), "home", null, Environment.GetEnvironmentVariable("WHIRLKIT_TOOLS") ?? "none");

    public RealStopTests() => Assert.SkipUnless(_tools.Available, "Set WHIRLKIT_TOOLS to a folder with ffmpeg.exe and ffprobe.exe");

    public void Dispose() => _temp.Dispose();

    [Fact(Explicit = true)]
    public async Task Closing_Whirlkit_stops_a_conversion_and_clears_its_unfinished_file()
    {
        var clip = Path.Combine(_temp.Path, "clip.mkv");
        using (var make = Process.Start(new ProcessStartInfo(_tools.Converter, ["-v", "error", "-f", "lavfi", "-i", "testsrc=size=1920x1080:rate=30:duration=30", "-c:v", "mpeg4", clip]) { CreateNoWindow = true })!)
            await make.WaitForExitAsync(TestContext.Current.CancellationToken);
        var before = Process.GetProcessesByName("ffmpeg").Length;

        var busy = await UiThread.RunAsync(async () =>
        {
            var runner = new ActionRunner(new Desk(new Toast()), () => new Settings(), _tools);
            _ = runner.ConvertMediaAsync([clip], MediaFormat.WebM);
            await Task.Delay(1500);
            var running = Process.GetProcessesByName("ffmpeg").Length;
            var clock = Stopwatch.StartNew();
            runner.Stop();
            // Stop gives up after three seconds. It should not have needed that.
            Assert.InRange(clock.ElapsedMilliseconds, 0, 2500);
            return running;
        });

        Assert.Equal(before + 1, busy);
        // Windows can still list a program for a moment after it has ended.
        for (var waited = 0; waited < 2000 && Process.GetProcessesByName("ffmpeg").Length > before; waited += 50)
            await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal(before, Process.GetProcessesByName("ffmpeg").Length);
        Assert.Equal(["clip.mkv"], _temp.Names());
    }
}
