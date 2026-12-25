using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Whirlkit.Core;
using Whirlkit.Shell;

namespace Whirlkit.Tests;

/// <summary>Works on clipboard-like data. Never touches the user's clipboard.</summary>
public sealed class SystemClipboardTests
{
    private static Task<ClipboardEntry?> Read(Action<DataObject> fill) => UiThread.RunAsync(() =>
    {
        var data = new DataObject();
        fill(data);
        return SystemClipboard.UnpackAsync(data, new CopySource("beach.jpg - Photos", false));
    });

    /// <summary>Half red, half blue, with the see-through value at zero, as many programs leave it.</summary>
    private static BitmapSource Shot()
    {
        var pixels = new byte[80 * 40 * 4];
        for (var i = 0; i < pixels.Length; i += 4) pixels[i + (i / 4 % 80 < 40 ? 2 : 0)] = 255;
        return BitmapSource.Create(80, 40, 96, 96, PixelFormats.Bgra32, null, pixels, 80 * 4);
    }

    private static Color ColourAt(byte[] png, int x, int y)
    {
        var pixel = new byte[4];
        new FormatConvertedBitmap(SystemClipboard.Decode(png), PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]);
    }

    [Fact]
    public async Task Text_and_files_are_remembered()
    {
        Assert.Equal(new ClipboardEntry.Text("hello"), await Read(data => data.SetText("hello")));
        Assert.Equal(new ClipboardEntry.Files([@"C:\a.pdf"]), await Read(data => data.SetData(DataFormats.FileDrop, new[] { @"C:\a.pdf" })));
        Assert.Null(await Read(_ => { }));
    }

    [Fact]
    public async Task A_screenshot_is_remembered_and_is_not_see_through()
    {
        var picture = Assert.IsType<ClipboardEntry.Picture>(await Read(data => data.SetImage(Shot())));
        Assert.Equal((80, 40, "beach"), (picture.Width, picture.Height, picture.Name));
        Assert.Equal((Colors.Red, Colors.Blue), (ColourAt(picture.Png, 5, 5), ColourAt(picture.Png, 75, 35)));
    }

    [Fact]
    public async Task Pasting_a_picture_back_does_not_list_it_twice()
    {
        var first = await Read(data => data.SetImage(Shot()));
        var again = await UiThread.RunAsync(() => SystemClipboard.UnpackAsync(SystemClipboard.Pack(first!), CopySource.Unknown));
        Assert.Equal(first, again);
    }

    [Theory]
    [InlineData("ExcludeClipboardContentFromMonitorProcessing", 1)]
    [InlineData("CanIncludeInClipboardHistory", 0)]
    public async Task Passwords_marked_as_private_are_not_remembered(string mark, int value) => Assert.Null(await Read(data =>
    {
        data.SetText("my password");
        data.SetData(mark, new MemoryStream(BitConverter.GetBytes(value)));
    }));
}
