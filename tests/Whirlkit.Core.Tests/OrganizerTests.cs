using ImageMagick;

namespace Whirlkit.Core.Tests;

public sealed class OrganizerTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void By_type_sorts_into_named_folders()
    {
        string[] files = [_temp.File("a.PNG"), _temp.File("b.mp4"), _temp.File("c.pdf"), _temp.File("d.xyz")];
        var result = Organizer.Organize(files, OrganizeBy.Type);
        Assert.Equal(4, result.Moved.Count);
        Assert.Equal([@"Documents\c.pdf", @"Images\a.PNG", @"Other\d.xyz", @"Videos\b.mp4"], _temp.Names());
    }

    [Fact]
    public void Undo_puts_everything_back_and_removes_the_new_folders()
    {
        string[] files = [_temp.File("a.png"), _temp.File("b.mp4")];
        var result = Organizer.Organize(files, OrganizeBy.Type);
        Assert.Equal(0, Organizer.Undo(result));
        Assert.Equal(["a.png", "b.mp4"], _temp.Names());
        Assert.Empty(Directory.GetDirectories(_temp.Path));
    }

    [Fact]
    public void Undo_keeps_folders_that_were_there_before()
    {
        var images = Directory.CreateDirectory(Path.Combine(_temp.Path, "Images")).FullName;
        Organizer.Undo(Organizer.Organize([_temp.File("a.png")], OrganizeBy.Type));
        Assert.True(Directory.Exists(images));
    }

    [Fact]
    public void A_name_clash_keeps_both_files()
    {
        Directory.CreateDirectory(Path.Combine(_temp.Path, "Images"));
        File.WriteAllText(Path.Combine(_temp.Path, "Images", "a.png"), "old");
        Organizer.Organize([_temp.File("a.png", "new")], OrganizeBy.Type);
        Assert.Equal("old", File.ReadAllText(Path.Combine(_temp.Path, "Images", "a.png")));
        Assert.Equal("new", File.ReadAllText(Path.Combine(_temp.Path, "Images", "a (2).png")));
    }

    [Fact]
    public void Organizing_inside_a_sorted_folder_does_not_nest_it_again()
    {
        var images = Directory.CreateDirectory(Path.Combine(_temp.Path, "Images")).FullName;
        var file = Path.Combine(images, "a.png");
        File.WriteAllText(file, "x");
        var result = Organizer.Organize([file], OrganizeBy.Type);
        Assert.Empty(result.Moved);
        Assert.True(File.Exists(file));
    }

    [Theory]
    [InlineData(OrganizeBy.Month, "2025-02")]
    [InlineData(OrganizeBy.Date, "2025-02-03")]
    public void By_date_uses_the_file_date(OrganizeBy by, string folder)
    {
        var file = _temp.File("notes.txt");
        File.SetLastWriteTime(file, new DateTime(2025, 2, 3, 12, 0, 0));
        Organizer.Organize([file], by);
        Assert.Equal([$@"{folder}\notes.txt"], _temp.Names());
    }

    [Fact]
    public void By_date_prefers_when_the_photo_was_taken()
    {
        var photo = _temp.Photo("a.jpg", 64, 64, edit: image =>
        {
            var exif = new ExifProfile();
            exif.SetValue(ExifTag.DateTimeOriginal, "2024:03:09 10:20:30");
            image.SetProfile(exif);
        });
        Organizer.Organize([photo], OrganizeBy.Date);
        Assert.Equal([@"2024-03-09\a.jpg"], _temp.Names());
    }

    [Fact]
    public void A_missing_file_does_not_stop_the_others()
    {
        var result = Organizer.Organize([Path.Combine(_temp.Path, "gone.txt"), _temp.File("a.txt")], OrganizeBy.Type);
        Assert.Single(result.Moved);
        Assert.Equal(OutcomeKind.Failed, Assert.Single(result.NotMoved).Kind);
    }

    [Fact]
    public void A_file_in_the_way_of_the_folder_is_reported_not_overwritten()
    {
        var blocker = _temp.File("Images", "I am a file");
        var result = Organizer.Organize([_temp.File("a.png")], OrganizeBy.Type);
        Assert.Equal(OutcomeKind.Failed, Assert.Single(result.NotMoved).Kind);
        Assert.Equal("I am a file", File.ReadAllText(blocker));
        Assert.True(File.Exists(Path.Combine(_temp.Path, "a.png")));
    }
}
