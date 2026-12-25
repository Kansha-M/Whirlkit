using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImageMagick;
using Whirlkit.Core;

namespace Whirlkit.Photo;

/// <summary>Opens a photo for editing and saves the result beside it.</summary>
internal static class PhotoFile
{
    public static BitmapSource Load(string path)
    {
        using var image = ImageTools.OpenUpright(path);
        using var values = image.GetPixels();
        var (width, height) = ((int)image.Width, (int)image.Height);
        var photo = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, values.ToByteArray(PixelMapping.BGRA)!, width * 4);
        photo.Freeze();
        return photo;
    }

    /// <summary>Saves as "name (edited)" in the same kind of file, or as JPG or PNG if that kind cannot be written.</summary>
    public static FileOutcome Save(string original, BitmapSource photo)
    {
        try
        {
            var straight = new FormatConvertedBitmap(photo, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[photo.PixelWidth * 4 * photo.PixelHeight];
            straight.CopyPixels(pixels, photo.PixelWidth * 4, 0);

            using var image = new MagickImage();
            image.ReadPixels(pixels, new PixelReadSettings((uint)photo.PixelWidth, (uint)photo.PixelHeight, StorageType.Char, PixelMapping.BGRA));
            var seeThrough = !image.IsOpaque;
            var (format, extension) = Path.GetExtension(original).ToLowerInvariant() switch
            {
                ".png" => (MagickFormat.Png, ".png"),
                ".webp" => (MagickFormat.WebP, ".webp"),
                ".jpg" or ".jpeg" or ".jfif" => (MagickFormat.Jpeg, Path.GetExtension(original)),
                _ => seeThrough ? (MagickFormat.Png, ".png") : (MagickFormat.Jpeg, ".jpg"),
            };

            if (format == MagickFormat.Jpeg) ImageTools.OnWhite(image);
            image.Quality = 92;
            KeepDetails(original, image);
            var bytes = image.ToByteArray(format);
            var name = Path.GetFileNameWithoutExtension(original) + " (edited)" + extension;
            var output = SafeFile.Write(Path.Combine(Path.GetDirectoryName(original)!, name), stream => stream.Write(bytes));
            return new FileOutcome(original, OutcomeKind.Done, output, new FileInfo(original).Length, bytes.Length);
        }
        catch (Exception e) when (e is MagickException or IOException or UnauthorizedAccessException)
        {
            return FileOutcome.Fail(original, e is MagickException ? "The photo could not be saved" : e.Message);
        }
    }

    /// <summary>Takes over the date and camera. The rotation flag and small preview no longer fit.</summary>
    private static void KeepDetails(string original, MagickImage image)
    {
        using var source = new MagickImage();
        source.Ping(original);
        if (source.GetExifProfile() is not { } details) return;
        details.SetValue(ExifTag.Orientation, (ushort)1);
        details.SetValue(ExifTag.PixelXDimension, new Number(image.Width));
        details.SetValue(ExifTag.PixelYDimension, new Number(image.Height));
        details.RemoveThumbnail();
        image.SetProfile(details);
        image.Orientation = Orientation.TopLeft;
    }
}
