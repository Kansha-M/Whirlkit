using System.Windows.Media;
using System.Windows.Media.Imaging;
using Whirlkit.Core;

namespace Whirlkit.Photo;

/// <summary>Between the plain pixels the shared code works with and the pictures Windows can show.</summary>
internal static class PhotoBitmap
{
    public static BitmapSource Load(string path)
    {
        var pixels = PhotoFile.Load(path);
        var photo = BitmapSource.Create(pixels.Width, pixels.Height, 96, 96, PixelFormats.Bgra32, null, pixels.Bgra, pixels.Width * 4);
        photo.Freeze();
        return photo;
    }

    public static Pixels Read(BitmapSource photo)
    {
        var straight = new FormatConvertedBitmap(photo, PixelFormats.Bgra32, null, 0);
        var values = new byte[photo.PixelWidth * 4 * photo.PixelHeight];
        straight.CopyPixels(values, photo.PixelWidth * 4, 0);
        return new Pixels(photo.PixelWidth, photo.PixelHeight, values);
    }
}
