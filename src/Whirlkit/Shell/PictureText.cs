using System.Windows;
using ImageMagick;
using Whirlkit.Core;

namespace Whirlkit.Shell;

/// <summary>Reads text out of pictures with the reader built into Windows. Works offline.</summary>
internal static class PictureText
{
    /// <summary>Thrown when Windows has no reader for any language on this PC.</summary>
    public sealed class NoReaderException : Exception;

    public static Task<string> ReadPhotoAsync(string path) => ReadAsync(() => ImageTools.OpenUpright(path));

    public static Task<string> ReadPartAsync(byte[] png, Int32Rect area) => ReadAsync(() =>
    {
        var image = new MagickImage(png);
        image.Crop(new MagickGeometry(area.X, area.Y, (uint)area.Width, (uint)area.Height));
        image.ResetPage();
        return image;
    });

    private static Task<string> ReadAsync(Func<MagickImage> open) => Task.Run(() =>
    {
        using var image = open();
        ImageTools.OnWhite(image);
        var longest = Math.Max(image.Width, image.Height);
        // Screen text is small for the reader. Twice the size makes it far more accurate.
        if (longest < 1500) image.Resize(new Percentage(200));
        else if (longest > WindowsReader.LargestSide) image.Resize((uint)WindowsReader.LargestSide, (uint)WindowsReader.LargestSide);

        // Black and white pictures hold fewer values per pixel. This always gives the four the reader expects.
        using var values = image.GetPixels();
        var lines = WindowsReader.Read(values.ToByteArray(PixelMapping.BGRA)!, (int)image.Width, (int)image.Height) ?? throw new NoReaderException();
        return string.Join(Environment.NewLine, lines);
    });
}
