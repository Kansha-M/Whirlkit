using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImageMagick;
using Whirlkit.Core;
using Whirlkit.Photo;
using Whirlkit.Ui;

namespace Whirlkit.Tests;

public sealed class EditTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>Red, green, blue and white quarters, so every turn can be told apart.</summary>
    private static BitmapSource Quarters(int width = 80, int height = 40)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var colour = (x < width / 2, y < height / 2) switch { (true, true) => Colors.Red, (false, true) => Colors.Lime, (true, false) => Colors.Blue, _ => Colors.White };
                var at = (y * width + x) * 4;
                (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = (colour.B, colour.G, colour.R, 255);
            }

        var photo = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        photo.Freeze();
        return photo;
    }

    private static Color At(BitmapSource photo, double x, double y)
    {
        var pixel = new byte[4];
        new FormatConvertedBitmap(photo, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect((int)(x * (photo.PixelWidth - 1)), (int)(y * (photo.PixelHeight - 1)), 1, 1), pixel, 4, 0);
        return Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]);
    }

    private static string Corners(BitmapSource photo) => string.Join(' ', new[] { (0.1, 0.1), (0.9, 0.1), (0.1, 0.9), (0.9, 0.9) }
        .Select(place => At(photo, place.Item1, place.Item2)).Select(colour => colour == Colors.Red ? "R" : colour == Colors.Lime ? "G" : colour == Colors.Blue ? "B" : colour == Colors.White ? "W" : colour.ToString()));

    [Fact]
    public void Turning_mirroring_and_cropping_do_what_they_say()
    {
        var photo = Quarters();
        Assert.Equal("R G B W", Corners(photo));
        var right = new EditStep.Turn(true).Apply(photo);
        Assert.Equal(("B R W G", 40, 80), (Corners(right), right.PixelWidth, right.PixelHeight));
        Assert.Equal("R G B W", Corners(EditStep.Apply(photo, [new EditStep.Turn(true), new EditStep.Turn(false)])));
        Assert.Equal("G R W B", Corners(new EditStep.Flip().Apply(photo)));

        var part = new EditStep.Crop(new Rect(0.5, 0, 0.5, 0.5)).Apply(photo);
        Assert.Equal(("G G G G", 40, 20), (Corners(part), part.PixelWidth, part.PixelHeight));
    }

    [Theory]
    [InlineData((int)MarkKind.Arrow, 0.5, 0.5)]
    [InlineData((int)MarkKind.Box, 0.25, 0.5)]
    [InlineData((int)MarkKind.Pen, 0.5, 0.5)]
    public void Marks_land_where_they_were_drawn(int kind, double x, double y)
    {
        var painted = UiThread.Run(() => new EditStep.Add(new Mark((MarkKind)kind, [new(0.25, 0.25), new(0.75, 0.75)], Colors.Black, 0.03)).Apply(Quarters(800, 400)));
        Assert.Equal(Colors.Black, At(painted, x, y));
        Assert.Equal("R G B W", Corners(painted));
    }

    [Fact]
    public void Words_are_drawn()
    {
        var painted = UiThread.Run(() => new EditStep.Add(new Mark(MarkKind.Text, [new(0.3, 0.3)], Colors.Black, 0.02, "HELLO")).Apply(Quarters(800, 400)));
        var dark = Enumerable.Range(0, 200).Count(step => At(painted, 0.3 + step * 0.002, 0.42) == Colors.Black);
        Assert.InRange(dark, 10, 190);
    }

    [Theory]
    [InlineData("a.jpg", "a (edited).jpg", MagickFormat.Jpeg)]
    [InlineData("a.png", "a (edited).png", MagickFormat.Png)]
    [InlineData("a.webp", "a (edited).webp", MagickFormat.WebP)]
    [InlineData("a.bmp", "a (edited).jpg", MagickFormat.Jpeg)]
    public void Saving_makes_a_new_file_and_leaves_the_original_alone(string name, string made, MagickFormat format)
    {
        var path = _temp.Photo(name, 300, 200);
        var before = File.ReadAllBytes(path);
        var edited = new EditStep.Crop(new Rect(0, 0, 0.5, 1)).Apply(PhotoBitmap.Load(path));
        var result = PhotoFile.Save(path, PhotoBitmap.Read(edited));
        Assert.Equal((OutcomeKind.Done, made), (result.Kind, Path.GetFileName(result.Output)));
        Assert.Equal(before, File.ReadAllBytes(path));
        using var after = new MagickImage(result.Output!);
        Assert.Equal((format, 150u, 200u), (after.Format, after.Width, after.Height));
    }

    [Fact]
    public void A_sideways_phone_photo_is_upright_and_keeps_its_date()
    {
        var path = _temp.Photo("a.jpg", 300, 200, edit: TempFolder.Sideways);
        var photo = PhotoBitmap.Load(path);
        Assert.Equal((200, 300), (photo.PixelWidth, photo.PixelHeight));
        using var after = new MagickImage(PhotoFile.Save(path, PhotoBitmap.Read(photo)).Output!);
        var details = after.GetExifProfile()!;
        Assert.Equal((200u, 300u), (after.Width, after.Height));
        Assert.Equal((ushort)1, details.GetValue(ExifTag.Orientation)!.Value);
        Assert.Equal("2024:03:09 10:20:30", details.GetValue(ExifTag.DateTimeOriginal)!.Value);
    }

    [Theory]
    [InlineData("edit", (int)EditTool.None)]
    [InlineData("edit-crop", (int)EditTool.Crop)]
    [InlineData("edit-arrow", (int)EditTool.Arrow)]
    public void The_window_opens_with_each_tool(string name, int tool) => Pictures.Check(name, UiThread.Run(() =>
    {
        Theme.Apply(Surface.Aubergine, Palette.Marigold);
        var window = new EditWindow("beach.jpg", PhotoBitmap.Load(_temp.Photo("beach.jpg", 1600, 1000)), _ => { });
        window.Do(new EditStep.Add(new Mark(MarkKind.Arrow, [new(0.2, 0.75), new(0.42, 0.5)], Color.FromRgb(0x1E, 0x7B, 0xE0), 0.008)));
        window.Do(new EditStep.Add(new Mark(MarkKind.Box, [new(0.44, 0.3), new(0.7, 0.6)], Colors.White, 0.004)));
        window.Do(new EditStep.Add(new Mark(MarkKind.Text, [new(0.12, 0.78)], Colors.White, 0.008, "Look here")));
        if (tool != 0) window.Pick((EditTool)tool);
        window.Saved();
        return Pictures.Draw(window);
    }));

    [Fact]
    public void Enter_never_saves_because_it_also_ends_a_text() => Assert.False(UiThread.Run(() =>
    {
        var window = new EditWindow("a.jpg", Quarters(), _ => { });
        window.Do(new EditStep.Flip());
        window.Saved();
        window.Left = -20_000;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.ShowActivated = false;
        window.Show();
        var isDefault = Buttons(window).Any(button => button.IsDefault);
        window.Close();
        return isDefault;
    }));

    private static IEnumerable<System.Windows.Controls.Button> Buttons(DependencyObject root) =>
        Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root)).Select(index => VisualTreeHelper.GetChild(root, index))
            .SelectMany(child => child is System.Windows.Controls.Button button ? [button] : Buttons(child));
}
