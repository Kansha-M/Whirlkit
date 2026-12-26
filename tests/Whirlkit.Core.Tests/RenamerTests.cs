namespace Whirlkit.Core.Tests;

public sealed class RenamerTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private string[] Files(params string[] names) => [.. names.Select(name => _temp.File(name, name))];

    private static string[] NewNames(IEnumerable<RenameStep> plan) => [.. plan.Select(step => Path.GetFileName(step.To))];

    [Fact]
    public void Numbers_files_in_the_order_Explorer_shows_them()
    {
        var plan = Renamer.Plan(Files("img10.jpg", "img2.jpg", "img1.png"), new RenameRules("Trip {n}", Start: 9));
        Assert.Equal(["Trip 09.png", "Trip 10.jpg", "Trip 11.jpg"], NewNames(plan));
        Renamer.Apply(plan);
        Assert.Equal("img1.png", File.ReadAllText(Path.Combine(_temp.Path, "Trip 09.png")));
        Assert.Equal(3, _temp.Names().Length);
    }

    [Fact]
    public void Finds_and_replaces_part_of_the_name()
    {
        var plan = Renamer.Plan(Files("IMG_one.jpg", "img_two.jpg"), new RenameRules("{name}", "img_", "Goa "));
        Assert.Equal(["Goa one.jpg", "Goa two.jpg"], NewNames(plan));
    }

    [Fact]
    public void Date_is_filled_in()
    {
        var file = _temp.File("a.txt");
        File.SetLastWriteTime(file, new DateTime(2025, 2, 3));
        Assert.Equal(["2025-02-03 a.txt"], NewNames(Renamer.Plan([file], new RenameRules("{date} {name}"))));
    }

    [Fact]
    public void Files_can_take_each_others_names_and_undo_puts_them_back()
    {
        var files = Files("1.txt", "2.txt", "3.txt");
        var moves = Renamer.Apply(Renamer.Plan(files, new RenameRules("{n}", Start: 2)));
        Assert.Equal(["2.txt", "3.txt", "4.txt"], _temp.Names());
        Assert.Equal("1.txt", File.ReadAllText(files[1]));
        Renamer.Undo(moves);
        Assert.Equal(["1.txt", "2.txt", "3.txt"], _temp.Names());
        Assert.All(files, file => Assert.Equal(Path.GetFileName(file), File.ReadAllText(file)));
    }

    [Fact]
    public void Changing_only_capitals_works()
    {
        Renamer.Apply(Renamer.Plan(Files("photo.jpg"), new RenameRules("PHOTO")));
        Assert.Equal(["PHOTO.jpg"], _temp.Names());
    }

    [Fact]
    public void A_Mac_refuses_only_what_Finder_cannot_show()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "A rule of the Mac");
        Assert.Equal("A name cannot hold / or :", Assert.Single(Renamer.Plan(Files("a.txt"), new RenameRules("a:b"))).Problem);
        Assert.Null(Assert.Single(Renamer.Plan(Files("a.txt"), new RenameRules("What? \"Yes\" <1>"))).Problem);
    }

    [Theory]
    [InlineData("same", "Two files would get this name. Add {n}")]
    [InlineData("a/b{n}", "Windows does not allow")]
    [InlineData("a:x{n}", "Windows does not allow")]
    [InlineData("what?{n}", "Windows does not allow")]
    [InlineData("  ", "The name is empty")]
    [InlineData("NUL", "Windows keeps this name for itself")]
    [InlineData("taken", "Another file already has this name")]
    public void Says_why_a_name_will_not_work_and_changes_nothing(string pattern, string problem)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() || !problem.StartsWith("Windows", StringComparison.Ordinal), "A rule of Windows");
        _temp.File("taken.txt", "keep me");
        var files = pattern is "NUL" or "taken" ? Files("a.txt") : Files("a.txt", "b.txt");
        var before = _temp.Names();
        var plan = Renamer.Plan(files, new RenameRules(pattern));
        Assert.All(plan, step => Assert.StartsWith(problem, step.Problem));
        Assert.Empty(Renamer.Apply(plan));
        Assert.Equal(before, _temp.Names());
        Assert.Equal("keep me", File.ReadAllText(Path.Combine(_temp.Path, "taken.txt")));
    }

    [Fact]
    public void If_one_file_is_stuck_all_keep_their_old_names()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "A Mac lets files be renamed while they are open");
        var files = Files("a.txt", "b.txt");
        var plan = Renamer.Plan(files, new RenameRules("new {n}"));
        using (new FileStream(files[1], FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.ThrowsAny<IOException>(() => Renamer.Apply(plan));
        Assert.Equal(["a.txt", "b.txt"], _temp.Names());
    }
}
