using ImageMagick;
using ImageMagick.Drawing;
using Whirlkit.Shell;

namespace Whirlkit.Tests;

public sealed class PictureTextTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public PictureTextTests() => Assert.SkipUnless(WindowsReader.Available, "Windows has no text reader on this PC");

    public void Dispose() => _temp.Dispose();

    private static MagickImage Sign()
    {
        var image = new MagickImage(MagickColors.White, 700, 160);
        new Drawables().Font("Segoe UI").FontPointSize(28).FillColor(MagickColors.Black)
            .Text(20, 50, "Invoice number 4821").Text(20, 120, "Total due 1500 rupees").Draw(image);
        return image;
    }

    [Fact]
    public async Task Reads_every_line_of_a_photo()
    {
        var path = Path.Combine(_temp.Path, "sign.png");
        using (var image = Sign()) image.Write(path);
        Assert.Equal(["Invoice number 4821", "Total due 1500 rupees"], (await PictureText.ReadPhotoAsync(path)).Split(Environment.NewLine));
    }

    [Fact]
    public async Task Reads_only_the_part_that_was_picked()
    {
        using var image = Sign();
        var text = await PictureText.ReadPartAsync(image.ToByteArray(MagickFormat.Png), new System.Windows.Int32Rect(0, 80, 700, 70));
        Assert.Equal("Total due 1500 rupees", text);
    }

    [Fact]
    public async Task A_picture_without_text_gives_nothing()
    {
        using var image = new MagickImage(MagickColors.White, 300, 300);
        Assert.Equal("", await PictureText.ReadPartAsync(image.ToByteArray(MagickFormat.Png), new System.Windows.Int32Rect(0, 0, 300, 300)));
    }

    [Theory]
    [InlineData(100, 100, 200, 50, 125, 125, 250, 63)]
    [InlineData(0, 0, 1536, 864, 0, 0, 1920, 1080)]
    [InlineData(-20, 860, 100, 100, 0, 1075, 125, 5)]
    public void A_box_drawn_on_a_scaled_screen_picks_the_right_pixels(double x, double y, double w, double h, int left, int top, int width, int height) =>
        Assert.Equal(new System.Windows.Int32Rect(left, top, width, height),
            ScreenPicker.ToPixels(new System.Windows.Rect(x, y, w, h), new System.Windows.Size(1536, 864), 1920, 1080));
}
