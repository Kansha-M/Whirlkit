using System.IO.Compression;

namespace Whirlkit.Core.Tests;

public sealed class ZipTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private string Folder(string name) => Directory.CreateDirectory(Path.Combine(_temp.Path, name)).FullName;

    private string Zip(string name, params string[] entries)
    {
        var path = Path.Combine(_temp.Path, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var entry in entries)
        {
            using var writer = new StreamWriter(zip.CreateEntry(entry).Open());
            writer.Write(entry);
        }

        return path;
    }

    [Fact]
    public void Packing_and_opening_gives_the_same_files_back()
    {
        var docs = Folder("docs");
        Directory.CreateDirectory(Path.Combine(docs, "empty"));
        Directory.CreateDirectory(Path.Combine(docs, "deep", "er"));
        File.WriteAllText(Path.Combine(docs, "deep", "er", "தமிழ்.txt"), "வணக்கம்");
        var progress = new List<double>();

        var made = ZipTools.Create([docs, _temp.File("a.txt", "hello")], new Direct(progress.Add));
        Assert.Equal(Path.GetFileName(_temp.Path) + ".zip", Path.GetFileName(made.Output));
        Assert.Equal(1, progress[^1], 0.001);

        var opened = ZipTools.Extract(made.Output!).Output!;
        Assert.Equal("hello", File.ReadAllText(Path.Combine(opened, "a.txt")));
        Assert.Equal("வணக்கம்", File.ReadAllText(Path.Combine(opened, "docs", "deep", "er", "தமிழ்.txt")));
        Assert.True(Directory.Exists(Path.Combine(opened, "docs", "empty")));
    }

    [Fact]
    public void One_item_gives_the_zip_its_name()
    {
        Assert.Equal("report.zip", Path.GetFileName(ZipTools.Create([_temp.File("report.txt")]).Output));
        File.WriteAllText(Path.Combine(Folder("trip"), "x"), "x");
        Assert.Equal("trip.zip", Path.GetFileName(ZipTools.Create([Path.Combine(_temp.Path, "trip")]).Output));
    }

    [Fact]
    public void A_file_in_use_stops_the_zip_and_is_named()
    {
        var busy = _temp.File("busy.txt");
        var fine = _temp.File("a.txt");
        using var held = new FileStream(busy, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var result = ZipTools.Create([fine, busy]);
        Assert.Equal(OutcomeKind.Failed, result.Kind);
        Assert.StartsWith("busy.txt", result.Reason);
        Assert.Equal(["a.txt", "busy.txt"], _temp.Names());
    }

    [Fact]
    public void A_zip_with_one_folder_does_not_open_into_a_folder_in_a_folder()
    {
        var result = ZipTools.Extract(Zip("download.zip", "game/a.txt", "game/b.txt"));
        Assert.Equal("game", Path.GetFileName(result.Output));
        Assert.Equal(["download.zip", @"game\a.txt", @"game\b.txt"], _temp.Names());
    }

    [Fact]
    public void Opening_twice_keeps_the_first_folder()
    {
        var zip = Zip("a.zip", "1.txt", "2.txt");
        ZipTools.Extract(zip);
        Assert.Equal("a (2)", Path.GetFileName(ZipTools.Extract(zip).Output));
    }

    [Fact]
    public void A_zip_cannot_write_outside_its_folder()
    {
        var inner = Folder("inner");
        var evil = Path.Combine(inner, "evil.zip");
        File.Move(Zip("evil.zip", "../../escaped.txt", "ok.txt"), evil);
        Assert.Equal(OutcomeKind.Failed, ZipTools.Extract(evil).Kind);
        Assert.Equal([@"inner\evil.zip"], _temp.Names());
        Assert.Empty(Directory.GetDirectories(inner));
    }

    [Fact]
    public void A_damaged_zip_leaves_nothing_behind()
    {
        Assert.Equal("This ZIP is damaged", ZipTools.Extract(_temp.File("bad.zip", "nope")).Reason);
        Assert.Equal(["bad.zip"], _temp.Names());
    }

    [Fact]
    public void Cancelling_leaves_nothing_behind()
    {
        var file = _temp.File("a.txt");
        Assert.ThrowsAny<OperationCanceledException>(() => ZipTools.Create([file], cancel: new CancellationToken(canceled: true)));
        Assert.Equal(["a.txt"], _temp.Names());
    }

    private sealed class Direct(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
