using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using ImageMagick;
using Whirlkit.Core;
using Whirlkit.Photo;
using Whirlkit.Shell;
using Whirlkit.Ui;
using Whirlkit.Wheel;

namespace Whirlkit.Tests;

/// <summary>Opens each window with real content, to catch anything that breaks when it is shown.</summary>
public sealed class WindowTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private static SettingsWindow Settings(Surface surface, bool updates = true)
    {
        var settings = new Settings { Surface = surface };
        return new SettingsWindow(new SettingsWindow.Host(() => settings, changed => settings = changed, () => "Control+Option+W", _ => true, updates, () => Task.FromResult(""),
            null, [new Permission("See what is selected in Finder", "", () => true, () => { }), new Permission("Paste for you", "", () => false, () => { }), new Permission("Read text on the screen", "", () => false, () => { })]));
    }

    [Theory]
    [InlineData(Surface.Aubergine)]
    [InlineData(Surface.Ink)]
    [InlineData(Surface.Cream)]
    public Task Settings_opens(Surface surface) => Screen.Shoot($"settings-{surface}", surface, () => Settings(surface));

    [Theory]
    [InlineData(Surface.Aubergine)]
    [InlineData(Surface.Cream)]
    public Task Help_opens(Surface surface) => Screen.Shoot($"help-{surface}", surface, () => new HelpWindow("Control+Option+W") { Back = () => { } });

    [Fact]
    public Task Size_limit_opens() => Screen.Shoot("limit", Surface.Aubergine, () => new LimitWindow(3, "200 KB", (_, _) => { }));

    [Fact]
    public Task Rename_opens_and_shows_the_new_names()
    {
        string[] files = [_temp.File("IMG_1.jpg"), _temp.File("IMG_2.jpg"), _temp.File("IMG_10.jpg")];
        return Screen.Shoot("rename", Surface.Aubergine, () => new RenameWindow(files, _ => { }));
    }

    [Fact]
    public Task Video_opens() => Screen.Shoot("video", Surface.Cream, () => new VideoWindow("https://example.com/video", "/Users/me/Movies", _ => { }));

    [Fact]
    public async Task A_message_shows_its_words_and_buttons()
    {
        await Screen.Shoot("toast", Surface.Aubergine, () => new Window
        {
            Width = 360, SizeToContent = SizeToContent.Height, Background = Paint.Plate, Padding = new Thickness(18),
            Content = Toast.Message("3 photos compressed", "7.4 MB → 1.9 MB · 74% smaller", null, [new MessageButton("Show", () => { }), new MessageButton("Undo", () => { })]),
        });
        await Screen.Shoot("toast-progress", Surface.Aubergine, () => new Window
        {
            Width = 360, SizeToContent = SizeToContent.Height, Background = Paint.Plate, Padding = new Thickness(18),
            Content = Toast.Message("Converting trailer.mp4", "", new ProgressBar { Height = 4, MinHeight = 4, Maximum = 1, Value = 0.4, Margin = new Thickness(0, 10, 0, 0), Foreground = Paint.Accent, Background = Paint.Blade }, [new MessageButton("Cancel", () => { })]),
        });
    }

    private ClipboardLog Log()
    {
        var log = new ClipboardLog();
        log.Add(new ClipboardEntry.Text("The first thing that was copied"));
        log.Add(new ClipboardEntry.Files([_temp.File("bill.pdf")]));
        log.Add(new ClipboardEntry.Files([_temp.Photo("beach.jpg", 800, 600)]));
        using var shot = new MagickImage(MagickColors.SteelBlue, 640, 360);
        log.Add(new ClipboardEntry.Picture(shot.ToByteArray(MagickFormat.Png), 640, 360, "Screenshot 2026-12-26 101500"));
        log.Add(new ClipboardEntry.Text("வணக்கம், this is text"));
        return log;
    }

    [Fact]
    public async Task Clipboard_shows_text_pictures_and_files()
    {
        var png = await Screen.Run(async () =>
        {
            Paint.Apply(Surface.Aubergine, Palette.Marigold);
            var window = new HistoryWindow(Log(), true, _ => { });
            window.Show();
            await window.PicturesLoaded;
            var picture = Screen.Picture(window);
            Assert.Equal(2, window.GetVisualDescendants().OfType<Image>().Count(image => image.Source is not null));
            window.Close();
            return picture;
        });
        Screen.Check("clipboard", png);
    }

    [Fact]
    public Task Clicking_a_line_in_the_clipboard_picks_it_and_the_bin_only_deletes_it() => Screen.Run(async () =>
    {
        var log = Log();
        var picked = new List<string>();
        var window = new HistoryWindow(log, true, entry => picked.Add(entry.Preview));
        window.Show();
        Screen.Picture(window);
        var rows = window.GetVisualDescendants().OfType<ListBoxItem>().ToList();
        var bin = rows[0].GetVisualDescendants().OfType<Button>().Single();
        Click(window, bin);
        Assert.Empty(picked);
        Assert.Equal(4, log.Entries.Count);
        Assert.True(window.IsVisible);

        Screen.Picture(window);
        Click(window, window.GetVisualDescendants().OfType<ListBoxItem>().Last().GetVisualDescendants().OfType<TextBlock>().First());
        await Task.Yield();
        Assert.Equal(["The first thing that was copied"], picked);
        Assert.False(window.IsVisible);
        return true;
    });

    [Fact]
    public async Task The_editor_shows_every_tool()
    {
        var path = _temp.Photo("beach.jpg");
        await Screen.Shoot("edit", Surface.Aubergine, () => Editor(path), window =>
        {
            var edit = (EditWindow)window;
            var red = Avalonia.Media.Color.FromRgb(0xE5, 0x32, 0x2A);
            edit.Do(new EditStep.Add(new Mark(MarkKind.Arrow, [new Point(0.2, 0.8), new Point(0.45, 0.45)], red, 0.008)));
            edit.Do(new EditStep.Add(new Mark(MarkKind.Text, [new Point(0.1, 0.1)], red, 0.008, "Look here")));
            edit.Pick(EditTool.Box);
            edit.Saved();
        });
        await Screen.Shoot("crop", Surface.Cream, () => Editor(path), window => ((EditWindow)window).Pick(EditTool.Crop));

        static EditWindow Editor(string path) => new(Path.GetFileName(path), PhotoFile.Load(path), _ => { }) { Back = () => { } };
    }

    [Fact]
    public Task Dragging_draws_a_box_and_typing_writes_on_the_photo() => Screen.Run(async () =>
    {
        Pixels? saved = null;
        var white = new Pixels(400, 300, [.. Enumerable.Repeat((byte)255, 400 * 300 * 4)]);
        var window = new EditWindow("white.png", white, photo => saved = photo);
        window.Show();
        Screen.Picture(window);
        var surface = window.GetVisualDescendants().OfType<PhotoSurface>().Single();
        Point On(double x, double y) => surface.TranslatePoint(new Point(surface.Area.X + x * surface.Area.Width, surface.Area.Y + y * surface.Area.Height), window)!.Value;

        window.Pick(EditTool.Box);
        window.MouseDown(On(0.2, 0.2), MouseButton.Left);
        window.MouseMove(On(0.5, 0.5));
        window.MouseUp(On(0.6, 0.6), MouseButton.Left);

        window.Pick(EditTool.Text);
        window.MouseDown(On(0.1, 0.7), MouseButton.Left);
        window.MouseUp(On(0.1, 0.7), MouseButton.Left);
        Screen.Picture(window);
        window.KeyTextInput("Hi");
        Screen.Check("edit-writing", Screen.Picture(window));
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        // Return ends the text and must not save.
        Assert.True(window.IsVisible);

        Screen.Picture(window);
        Click(window, window.GetVisualDescendants().OfType<Button>().Single(button => button.Content as string == "Save as a new file"));
        await Task.Yield();
        Assert.False(window.IsVisible);
        Assert.NotNull(saved);
        using var image = new MagickImage();
        image.ReadPixels(saved.Bgra, new PixelReadSettings(400, 300, StorageType.Char, PixelMapping.BGRA));
        // The left side of the box, and somewhere in the words.
        Assert.True(IsRed(image, 80, 120), "There is no box");
        Assert.True(Enumerable.Range(40, 60).Any(x => Enumerable.Range(215, 30).Any(y => IsRed(image, x, y))), "There are no words");
        Assert.False(IsRed(image, 120, 120));
        return true;
    });

    private static bool IsRed(MagickImage image, int x, int y)
    {
        using var values = image.GetPixels();
        var colour = values.GetPixel(x, y).ToColor()!;
        return colour.R > 180 && colour.G < 120 && colour.B < 120;
    }

    internal static void Click(Window window, Visual target)
    {
        var place = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
        window.MouseMove(place);
        window.MouseDown(place, MouseButton.Left);
        window.MouseUp(place, MouseButton.Left);
    }
}
