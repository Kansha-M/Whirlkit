using ImageMagick;
using ImageMagick.Formats;

namespace Whirlkit.Core;

public enum CompressLevel { Best, Balanced, Smallest }

public enum ReduceTarget { Half, Px1920, Px1280, Px800 }

public enum PhotoFormat { Jpg, Png, WebP, Gif, Ico }

/// <summary>How much detail JPG and WebP keep when converting.</summary>
public enum ConvertQuality { High, Medium, Low }

/// <summary>
/// Photo work. The result is always a new file next to the original; the original is never changed.
/// </summary>
public static class ImageTools
{
    private static readonly HashSet<string> Compressible = Extensions("jpg jpeg jfif png webp");
    private static readonly HashSet<string> Reducible = Extensions("jpg jpeg jfif png webp bmp tif tiff");
    private static readonly HashSet<string> Readable = Extensions(
        "jpg jpeg jfif png webp gif bmp tif tiff heic heif avif ico psd cr2 cr3 nef arw dng raf orf rw2");

    /// <summary>A result has to save at least this much to be worth a second copy of the photo.</summary>
    private const double WorthKeeping = 0.97;

    public static bool CanCompress(string path) => Compressible.Contains(Path.GetExtension(path));

    public static bool CanReduce(string path) => Reducible.Contains(Path.GetExtension(path));

    /// <summary>Whether this can be the starting point for Convert, a PDF, or reading text.</summary>
    public static bool CanRead(string path) => Readable.Contains(Path.GetExtension(path));

    public static FileOutcome Compress(string path, CompressLevel level)
    {
        if (!CanCompress(path)) return FileOutcome.Skip(path, "Compress works on JPG, PNG and WebP");

        return Process(path, " (compressed)", null, image =>
        {
            var target = level switch
            {
                CompressLevel.Best => 88u,
                CompressLevel.Balanced => 75u,
                _ => 55u,
            };

            if (image.Format == MagickFormat.Png)
            {
                // PNG has no quality setting. Fewer colours is what makes it small; "Best" keeps them all.
                if (level != CompressLevel.Best) FewerColours(image, level == CompressLevel.Balanced ? 256u : 96u);
                image.Quality = 95;
            }
            else
            {
                // Saving above the photo's own quality would only make it bigger.
                image.Quality = image.Quality is > 0 and var current ? Math.Min(current, target) : target;
                if (image.Format == MagickFormat.WebP) image.Settings.SetDefine(MagickFormat.WebP, "method", "6");
            }

            var bytes = image.ToByteArray(image.Format);
            return bytes.Length > new FileInfo(path).Length * WorthKeeping
                ? Result.Leave("Already about as small as it gets at this level")
                : new Result(bytes);
        });
    }

    /// <summary>
    /// Makes a photo fit under a size, for upload forms and mail. Lowers the quality first and only then
    /// the number of pixels. Camera details such as the date and place are left out of the result.
    /// </summary>
    public static FileOutcome CompressTo(string path, long maxBytes)
    {
        if (!CanCompress(path)) return FileOutcome.Skip(path, "Compress works on JPG, PNG and WebP");
        if (File.Exists(path) && new FileInfo(path).Length <= maxBytes)
            return FileOutcome.Skip(path, $"Already under {ByteSize.FormatLimit(maxBytes)}");

        return Process(path, $" (under {ByteSize.FormatLimit(maxBytes)})", null, image =>
        {
            Upright(image);
            image.Strip();
            return FitUnder(image, maxBytes) is { } bytes
                ? new Result(bytes)
                : Result.Leave($"Could not get it under {ByteSize.FormatLimit(maxBytes)}");
        });
    }

    public static FileOutcome Reduce(string path, ReduceTarget target)
    {
        if (!CanReduce(path)) return FileOutcome.Skip(path, "Reduce works on JPG, PNG, WebP, BMP and TIFF");

        var pixels = target switch
        {
            ReduceTarget.Px1920 => 1920,
            ReduceTarget.Px1280 => 1280,
            ReduceTarget.Px800 => 800,
            _ => 0,
        };

        return Process(path, pixels == 0 ? " (half size)" : $" ({pixels}px)", null, image =>
        {
            // Measuring the longest side gives the same answer for portrait, landscape and rotated phone photos.
            var longest = Math.Max(image.Width, image.Height);
            if (longest <= pixels) return Result.Leave($"The photo is only {longest} px, not more than {pixels} px");

            var scale = pixels == 0 ? 0.5 : (double)pixels / longest;
            Scale(image, scale);
            if (image.GetExifProfile() is { } exif)
            {
                exif.SetValue(ExifTag.PixelXDimension, new Number(image.Width));
                exif.SetValue(ExifTag.PixelYDimension, new Number(image.Height));
                exif.RemoveThumbnail();
                image.SetProfile(exif);
            }

            return new Result(image.ToByteArray(image.Format));
        });
    }

    public static FileOutcome Convert(string path, PhotoFormat to, ConvertQuality quality)
    {
        if (!CanRead(path)) return FileOutcome.Skip(path, "This is not a photo Whirlkit can read");

        var (format, extension) = to switch
        {
            PhotoFormat.Jpg => (MagickFormat.Jpeg, ".jpg"),
            PhotoFormat.Png => (MagickFormat.Png, ".png"),
            PhotoFormat.WebP => (MagickFormat.WebP, ".webp"),
            PhotoFormat.Gif => (MagickFormat.Gif, ".gif"),
            _ => (MagickFormat.Ico, ".ico"),
        };

        return Process(path, "", extension, image =>
        {
            if (image.Format == format) return Result.Leave($"Already {extension[1..].ToUpperInvariant()}");

            Upright(image);
            if (to == PhotoFormat.Jpg) OnWhite(image);
            if (to is PhotoFormat.Jpg or PhotoFormat.WebP)
            {
                image.Quality = quality switch
                {
                    ConvertQuality.High => 92,
                    ConvertQuality.Medium => 80,
                    _ => 60,
                };
            }

            if (to == PhotoFormat.Ico)
            {
                image.Strip();
                if (Math.Max(image.Width, image.Height) > 256) Scale(image, 256.0 / Math.Max(image.Width, image.Height));
                var side = Math.Max(image.Width, image.Height);
                image.BackgroundColor = MagickColors.Transparent;
                image.Extent(side, side, Gravity.Center);
                image.Settings.SetDefine(MagickFormat.Icon, "auto-resize", side >= 256 ? "256,64,48,32,16" : "48,32,16");
            }

            return new Result(image.ToByteArray(format));
        });
    }

    /// <summary>Loads any readable photo the right way up, for a PDF page or for reading its text.</summary>
    internal static MagickImage OpenUpright(string path)
    {
        var image = Open(path);
        Upright(image);
        return image;
    }

    internal static void OnWhite(MagickImage image)
    {
        if (!image.HasAlpha) return;
        image.BackgroundColor = MagickColors.White;
        image.Alpha(AlphaAction.Remove);
    }

    /// <summary>What a photo tool produced, or why it left the photo alone.</summary>
    private readonly record struct Result(byte[]? Bytes, string? Reason = null)
    {
        public static Result Leave(string reason) => new(null, reason);
    }

    private static FileOutcome Process(string path, string suffix, string? newExtension, Func<MagickImage, Result> work)
    {
        try
        {
            if (HoldsSeveralPictures(path))
                return FileOutcome.Skip(path, "Animated and multi-page images are not supported");

            using var image = Open(path);
            var result = work(image);
            if (result.Bytes is not { } bytes) return FileOutcome.Skip(path, result.Reason!);

            var name = Path.GetFileNameWithoutExtension(path) + suffix + (newExtension ?? Path.GetExtension(path));
            var output = SafeFile.Write(Path.Combine(Path.GetDirectoryName(path)!, name), stream => stream.Write(bytes));
            return new FileOutcome(path, OutcomeKind.Done, output, new FileInfo(path).Length, bytes.Length);
        }
        catch (Exception e) when (e is MagickException or IOException or UnauthorizedAccessException)
        {
            return FileOutcome.Fail(path, e is MagickException ? "This image could not be read" : e.Message);
        }
    }

    private static MagickImage Open(string path)
    {
        if (!Path.GetExtension(path).Equals(".ico", StringComparison.OrdinalIgnoreCase)) return new MagickImage(path);

        // An icon holds the same picture in several sizes. Use the biggest.
        using var sizes = new MagickImageCollection(path);
        return new MagickImage(sizes.MaxBy(size => size.Width)!);
    }

    /// <summary>Reading only the first frame would silently drop the rest of an animation or a multi-page scan.</summary>
    private static bool HoldsSeveralPictures(string path) =>
        new MagickImageInfo(path).Format is MagickFormat.Gif or MagickFormat.WebP or MagickFormat.Tiff
        && MagickImageInfo.ReadCollection(path).Skip(1).Any();

    /// <summary>Turns the pixels themselves, so the photo is upright even where the rotation flag is ignored.</summary>
    private static void Upright(MagickImage image)
    {
        image.AutoOrient();
        image.Orientation = Orientation.TopLeft;
        if (image.ColorSpace == ColorSpace.CMYK) image.TransformColorSpace(ColorProfiles.USWebCoatedSWOP, ColorProfiles.SRGB);
        else if (image.GetColorProfile() is not null) image.TransformColorSpace(ColorProfiles.SRGB);
    }

    private static byte[]? FitUnder(MagickImage image, long maxBytes)
    {
        const uint lowest = 45, highest = 92;
        var format = image.Format;

        for (var round = 0; round < 12; round++)
        {
            byte[] smallest;
            if (format == MagickFormat.Png)
            {
                using var fewer = new MagickImage(image);
                FewerColours(fewer, 256);
                fewer.Quality = 95;
                smallest = fewer.ToByteArray(format);
                if (smallest.Length <= maxBytes) return smallest;
            }
            else
            {
                smallest = At(lowest);
                if (smallest.Length <= maxBytes)
                {
                    // Search for the best quality that still fits.
                    var best = smallest;
                    for (uint low = lowest, high = highest; low < high;)
                    {
                        var middle = (low + high + 1) / 2;
                        var attempt = At(middle);
                        if (attempt.Length <= maxBytes) (best, low) = (attempt, middle);
                        else high = middle - 1;
                    }

                    return best;
                }
            }

            // Size roughly follows the number of pixels. Aim a little low so it does not take many rounds.
            if (Math.Min(image.Width, image.Height) < 16) return null;
            Scale(image, Math.Clamp(Math.Sqrt((double)maxBytes / smallest.Length) * 0.95, 0.3, 0.9));
        }

        return null;

        byte[] At(uint quality)
        {
            image.Quality = quality;
            return image.ToByteArray(format);
        }
    }

    private static void FewerColours(MagickImage image, uint colours) =>
        image.Quantize(new QuantizeSettings { Colors = colours, DitherMethod = DitherMethod.FloydSteinberg });

    private static void Scale(MagickImage image, double scale)
    {
        var width = Math.Max(1u, (uint)Math.Round(image.Width * scale));
        var height = Math.Max(1u, (uint)Math.Round(image.Height * scale));
        image.Resize(new MagickGeometry(width, height) { IgnoreAspectRatio = true });
    }

    private static HashSet<string> Extensions(string names) =>
        new(names.Split(' ').Select(name => "." + name), StringComparer.OrdinalIgnoreCase);
}
