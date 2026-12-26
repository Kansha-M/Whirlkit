using System.Diagnostics;
using ImageMagick;
using ImageMagick.Drawing;
using Whirlkit.Core;
using Whirlkit.Shell;

namespace Whirlkit.Tests;

/// <summary>Uses the Mac's own frameworks. The clipboard in these tests is a private one, never the user's.</summary>
public sealed class RealMacTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly SystemClipboard _board = null!;

    public RealMacTests()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Needs a Mac");
        ObjC.Load("AppKit");
        _board = new SystemClipboard(ObjC.Send(ObjC.Class("NSPasteboard"), "pasteboardWithUniqueName"));
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task Text_goes_onto_the_clipboard_and_comes_back()
    {
        var before = _board.Changes;
        Assert.True(_board.Put(new ClipboardEntry.Text("வணக்கம் 👋 https://example.com")));
        Assert.True(_board.Changes > before);
        Assert.Equal(new ClipboardEntry.Text("வணக்கம் 👋 https://example.com"), await _board.ReadAsync());
        Assert.Null(_board.CopiedLink());
        _board.Put(new ClipboardEntry.Text(" https://example.com/v?a=1 "));
        Assert.Equal("https://example.com/v?a=1", _board.CopiedLink()?.AbsoluteUri);
    }

    [Fact]
    public async Task Files_go_onto_the_clipboard_and_come_back()
    {
        var entry = new ClipboardEntry.Files([_temp.File("My photo #1.txt"), _temp.File("படம்.txt")]);
        Assert.True(_board.Put(entry));
        Assert.Equal(entry.Paths.Select(Real), Assert.IsType<ClipboardEntry.Files>(await _board.ReadAsync()).Paths.Select(Real));

        // "/var" is a link to "/private/var", and either may come back.
        static string Real(string path) => path.StartsWith("/private", StringComparison.Ordinal) ? path["/private".Length..] : path;
    }

    [Fact]
    public async Task Pictures_go_onto_the_clipboard_and_come_back()
    {
        using var image = new MagickImage(MagickColors.Tomato, 40, 30);
        var png = image.ToByteArray(MagickFormat.Png);
        Assert.True(_board.Put(new ClipboardEntry.Picture(png, 40, 30, "x")));
        var back = Assert.IsType<ClipboardEntry.Picture>(await _board.ReadAsync());
        Assert.Equal((40, 30), (back.Width, back.Height));
        Assert.Equal(png, back.Png);
        Assert.StartsWith("Screenshot", back.Name);
    }

    [Fact]
    public async Task What_a_password_manager_copies_is_left_alone()
    {
        _board.Put(new ClipboardEntry.Text("secret"));
        Assert.True(_board.Mark("org.nspasteboard.ConcealedType"));
        Assert.Null(await _board.ReadAsync());
    }

    [Fact]
    public void Reads_every_line_in_a_picture()
    {
        using var image = new MagickImage(MagickColors.White, 900, 260);
        new Drawables().Font("Helvetica").FontPointSize(44).FillColor(MagickColors.Black).Text(40, 80, "Invoice number 4821").Text(40, 190, "Total due 1500 rupees").Draw(image);
        Assert.Equal("Invoice number 4821\nTotal due 1500 rupees", PictureText.Read(image.ToByteArray(MagickFormat.Png)));
    }

    [Fact]
    public async Task Reads_the_words_in_a_photo_file_and_finds_none_in_an_empty_one()
    {
        var path = Path.Combine(_temp.Path, "empty.jpg");
        using (var image = new MagickImage(MagickColors.White, 300, 300)) image.Write(path);
        Assert.Equal("", await PictureText.ReadPhotoAsync(path));
    }

    [Fact]
    public async Task Undone_files_go_to_the_Trash()
    {
        var name = $"whirlkit-test-{Guid.NewGuid():N}.txt";
        var path = _temp.File(name);
        Assert.True(await MacFiles.TrashAsync([path]));
        Assert.False(File.Exists(path));
        Assert.False(await MacFiles.TrashAsync([path]));
        var trashed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".Trash", name);
        if (File.Exists(trashed)) File.Delete(trashed);
    }

    [Fact]
    public void The_login_entry_is_one_a_Mac_accepts()
    {
        new AtLogin("/Applications/Whirlkit.app", _temp.Path).Enabled = true;
        using var check = Process.Start(new ProcessStartInfo("/usr/bin/plutil", ["-lint", Path.Combine(_temp.Path, AtLogin.Name + ".plist")]) { RedirectStandardOutput = true })!;
        check.WaitForExit();
        Assert.Equal(0, check.ExitCode);
    }

    [Fact]
    public void Knows_the_mouse_and_the_program_in_front()
    {
        var mouse = Mac.MousePosition();
        Assert.True(double.IsFinite(mouse.X) && double.IsFinite(mouse.Y));
        _ = Mac.ReducedMotion;
        _ = Mac.FrontProgram();
    }

    [Fact]
    public void Asking_what_is_allowed_does_not_ask_the_user()
    {
        foreach (var permission in new[] { Permission.Finder, Permission.Paste, Permission.Screen }) _ = permission.Given();
    }
}
