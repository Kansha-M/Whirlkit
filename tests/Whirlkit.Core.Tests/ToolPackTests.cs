namespace Whirlkit.Core.Tests;

public sealed class ToolPackTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly string _program;
    private readonly string _home;

    public ToolPackTests()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Whirlkit.exe carries its tools behind itself");
        _program = _temp.File("Whirlkit.exe", "the program itself");
        _home = Path.Combine(_temp.Path, "home");
    }

    public void Dispose() => _temp.Dispose();

    /// <summary>Packs a few files behind the pretend program, and removes the originals.</summary>
    private void Pack(string version)
    {
        var tools = Path.Combine(_temp.Path, "tools");
        Directory.CreateDirectory(Path.Combine(tools, "yt-dlp", "_internal"));
        File.WriteAllText(Path.Combine(tools, "ffmpeg.exe"), version);
        File.WriteAllBytes(Path.Combine(tools, "yt-dlp", "yt-dlp.exe"), new byte[300_000]);
        File.WriteAllText(Path.Combine(tools, "yt-dlp", "_internal", "தமிழ்.txt"), "வணக்கம்");
        ToolPack.Append(tools, _program);
        Directory.Delete(tools, recursive: true);
    }

    [Fact]
    public void What_goes_in_comes_out_and_the_program_keeps_its_own_bytes()
    {
        Pack("one");
        Assert.StartsWith("the program itself", File.ReadAllText(_program));
        Assert.True(new FileInfo(_program).Length < 20_000, "Zeros should pack very small");

        ToolPack.Find(_program)!.Unpack(Path.Combine(_home, "x"));
        Assert.Equal("one", File.ReadAllText(Path.Combine(_home, "x", "ffmpeg.exe")));
        Assert.Equal(new byte[300_000], File.ReadAllBytes(Path.Combine(_home, "x", "yt-dlp", "yt-dlp.exe")));
        Assert.Equal("வணக்கம்", File.ReadAllText(Path.Combine(_home, "x", "yt-dlp", "_internal", "தமிழ்.txt")));
    }

    [Fact]
    public void It_is_found_behind_a_signature_and_while_the_program_runs()
    {
        Pack("one");
        File.AppendAllText(_program, new string('s', 12_000));
        using var running = new FileStream(_program, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        ToolPack.Find(_program)!.Unpack(Path.Combine(_home, "x"));
        Assert.True(File.Exists(Path.Combine(_home, "x", "ffmpeg.exe")));
    }

    [Fact]
    public void A_program_without_tools_has_no_pack() => Assert.Null(ToolPack.Find(_program));

    [Fact]
    public void A_damaged_program_is_noticed_and_leaves_nothing_behind()
    {
        Pack("one");
        var bytes = File.ReadAllBytes(_program);
        bytes[60] ^= 1;
        File.WriteAllBytes(_program, bytes);
        Assert.Throws<InvalidDataException>(() => ToolPack.Find(_program)!.Unpack(Path.Combine(_home, "x")));
        Assert.Equal(["Whirlkit.exe"], _temp.Names());
    }

    [Fact]
    public void Tools_are_unpacked_once_and_replace_those_of_an_older_Whirlkit()
    {
        var github = new FakeGitHub();
        Pack("one");
        var first = new VideoTools(github.Releases, _home, ToolPack.Find(_program));
        first.Prepare();
        var written = File.GetLastWriteTimeUtc(first.Converter);
        first.Prepare();
        Assert.Equal(written, File.GetLastWriteTimeUtc(first.Converter));
        // What the versions before kept here.
        Directory.CreateDirectory(Path.Combine(_home, "newer"));
        File.WriteAllText(Path.Combine(_home, "deno.exe"), "old");

        File.WriteAllText(_program, "a newer program");
        Pack("two");
        var second = new VideoTools(github.Releases, _home, ToolPack.Find(_program));
        second.Prepare();
        Assert.Equal("two", File.ReadAllText(second.Converter));
        Assert.Equal([second.Folder], Directory.GetFileSystemEntries(_home));
        Assert.Empty(github.Requests);
    }

    [Fact]
    public void Without_a_pack_the_reason_is_clear()
    {
        var tools = new VideoTools(new FakeGitHub().Releases, _home, null);
        Assert.False(tools.Available);
        Assert.Equal("This Whirlkit was built without the video tools.", Assert.Throws<InvalidDataException>(tools.Prepare).Message);
    }
}
