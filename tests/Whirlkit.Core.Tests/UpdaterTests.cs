using System.Diagnostics;
using System.Text;

namespace Whirlkit.Core.Tests;

public sealed class UpdaterTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeGitHub _github = new();
    private readonly CancellationToken _cancel = TestContext.Current.CancellationToken;
    private readonly string _exe;

    public UpdaterTests() => _exe = _temp.File("Whirlkit.exe", "old program");

    public void Dispose() => _temp.Dispose();

    private Updater Updater(string repository = "me/whirlkit", string current = "0.2.0.0") =>
        new(_github.Releases, repository, new Version(current), _exe);

    [Theory]
    [InlineData("v0.3.0", true)]
    [InlineData("v0.2.1", true)]
    [InlineData("v0.2.0", false)]
    [InlineData("v0.2", false)]
    [InlineData("v0.1.9", false)]
    [InlineData("nightly", false)]
    public async Task Offers_only_newer_versions(string tag, bool offered)
    {
        _github.Publish("me/whirlkit", tag);
        Assert.Equal(offered, await Updater().CheckAsync(_cancel) is not null);
    }

    [Fact]
    public async Task Before_the_first_release_there_is_nothing_newer() => Assert.Null(await Updater().CheckAsync(_cancel));

    [Fact]
    public async Task Stays_offline_until_there_is_a_repository()
    {
        var updater = Updater(repository: "");
        Assert.False(updater.Available);
        Assert.Null(await updater.CheckAsync(_cancel));
        Assert.Empty(_github.Requests);
    }

    [Fact]
    public async Task The_new_program_waits_for_the_old_one_and_then_takes_its_place()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The Mac app does not replace itself");
        _github.Publish("me/whirlkit", "v0.3.0", ("Whirlkit.exe", Encoding.UTF8.GetBytes("new program")));
        var updater = Updater();
        var fresh = await updater.DownloadAsync((await updater.CheckAsync(_cancel))!, cancel: _cancel);
        // While the old program runs its file has to stay exactly as it is.
        Assert.Equal("old program", File.ReadAllText(_exe));
        Assert.Equal(["Whirlkit.exe", "Whirlkit.new.exe"], _temp.Names());

        using var old = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 30 127.0.0.1") { CreateNoWindow = true })!;
        var replacing = Whirlkit.Core.Updater.ReplaceAsync(fresh, _exe, old.Id);
        await Task.Delay(300, _cancel);
        Assert.Equal("old program", File.ReadAllText(_exe));
        old.Kill(entireProcessTree: true);
        await replacing;

        Assert.Equal("new program", File.ReadAllText(_exe));
        await updater.RemoveLeftoverAsync();
        Assert.Equal(["Whirlkit.exe"], _temp.Names());
    }

    [Fact]
    public async Task If_the_old_file_cannot_be_replaced_it_stays_whole()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The Mac app does not replace itself");
        var fresh = _temp.File("Whirlkit.new.exe", "new program");
        using (new FileStream(_exe, FileMode.Open, FileAccess.Read, FileShare.Read))
            await Assert.ThrowsAnyAsync<Exception>(() => Whirlkit.Core.Updater.ReplaceAsync(fresh, _exe, oldProcess: int.MaxValue));
        Assert.Equal("old program", File.ReadAllText(_exe));
        Assert.Equal(["Whirlkit.exe", "Whirlkit.new.exe"], _temp.Names());
    }

    [Fact]
    public async Task A_damaged_download_changes_nothing()
    {
        _github.Publish("me/whirlkit", "v0.3.0", corrupt: true, ("Whirlkit.exe", Encoding.UTF8.GetBytes("new program")));
        var updater = Updater();
        var release = (await updater.CheckAsync(_cancel))!;
        await Assert.ThrowsAsync<InvalidDataException>(() => updater.DownloadAsync(release, cancel: _cancel));
        Assert.Equal("old program", File.ReadAllText(_exe));
        Assert.Equal(["Whirlkit.exe"], _temp.Names());
    }

    [Fact]
    public async Task A_file_without_a_checksum_is_refused()
    {
        var file = new ReleaseFile("Whirlkit.exe", new Uri("https://files.test/x"), 1, Digest: null);
        await Assert.ThrowsAsync<InvalidDataException>(() => _github.Releases.DownloadAsync(file, _exe + ".new", cancel: _cancel));
        Assert.Empty(_github.Requests);
    }
}
