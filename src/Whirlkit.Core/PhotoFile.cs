using ImageMagick;

namespace Whirlkit.Core;

/// <summary>A photo as plain values: blue, green, red and see-through for every pixel, row by row.</summary>
public sealed record Pixels(int Width, int Height, byte[] Bgra)
{
    public Pixels Turn(bool right)
    {
        var turned = new byte[Bgra.Length];
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
                Copy(x, y, turned, Height, right ? Height - 1 - y : y, right ? x : Width - 1 - x);
        return new Pixels(Height, Width, turned);
    }

    public Pixels Flip()
    {
        var flipped = new byte[Bgra.Length];
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
                Copy(x, y, flipped, Width, Width - 1 - x, y);
        return this with { Bgra = flipped };
    }

    /// <summary>Keeps a part, given from 0 to 1. There is always at least one pixel left.</summary>
    public Pixels Crop(double left, double top, double width, double height)
    {
        var x = Math.Clamp((int)Math.Round(left * Width), 0, Width - 1);
        var y = Math.Clamp((int)Math.Round(top * Height), 0, Height - 1);
        var w = Math.Clamp((int)Math.Round(width * Width), 1, Width - x);
        var h = Math.Clamp((int)Math.Round(height * Height), 1, Height - y);
        var kept = new byte[w * h * 4];
        for (var row = 0; row < h; row++) Bgra.AsSpan(((y + row) * Width + x) * 4, w * 4).CopyTo(kept.AsSpan(row * w * 4));
        return new Pixels(w, h, kept);
    }

    private void Copy(int fromX, int fromY, byte[] to, int toWidth, int toX, int toY) =>
        Bgra.AsSpan((fromY * Width + fromX) * 4, 4).CopyTo(to.AsSpan((toY * toWidth + toX) * 4));
}

/// <summary>Opens a photo for editing and saves the result beside it.</summary>
public static class PhotoFile
{
    public static Pixels Load(string path)
    {
        using var image = ImageTools.OpenUpright(path);
        using var values = image.GetPixels();
        return new Pixels((int)image.Width, (int)image.Height, values.ToByteArray(PixelMapping.BGRA)!);
    }

    /// <summary>Saves as "name (edited)" in the same kind of file, or as JPG or PNG if that kind cannot be written.</summary>
    public static FileOutcome Save(string original, Pixels photo)
    {
        try
        {
            using var image = new MagickImage();
            image.ReadPixels(photo.Bgra, new PixelReadSettings((uint)photo.Width, (uint)photo.Height, StorageType.Char, PixelMapping.BGRA));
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
