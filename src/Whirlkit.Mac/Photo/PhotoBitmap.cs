using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using ImageMagick;
using Whirlkit.Core;

namespace Whirlkit.Photo;

/// <summary>Between the plain pixels the shared code works with and the pictures the screen can show.</summary>
internal static class PhotoBitmap
{
    private static readonly Vector Dpi = new(96, 96);

    public static Bitmap Show(Pixels photo)
    {
        var held = GCHandle.Alloc(photo.Bgra, GCHandleType.Pinned);
        try
        {
            return new Bitmap(PixelFormats.Bgra8888, AlphaFormat.Unpremul, held.AddrOfPinnedObject(), new PixelSize(photo.Width, photo.Height), Dpi, photo.Width * 4);
        }
        finally
        {
            held.Free();
        }
    }

    /// <summary>Draws over a photo, pixel for pixel, and reads the result back.</summary>
    public static Pixels Paint(Pixels photo, Action<Avalonia.Media.DrawingContext, Rect> draw)
    {
        var size = new PixelSize(photo.Width, photo.Height);
        using var shown = Show(photo);
        using var canvas = new RenderTargetBitmap(size, Dpi);
        using (var dc = canvas.CreateDrawingContext())
        {
            var area = new Rect(0, 0, photo.Width, photo.Height);
            dc.DrawImage(shown, area);
            draw(dc, area);
        }

        var values = new byte[photo.Bgra.Length];
        var held = GCHandle.Alloc(values, GCHandleType.Pinned);
        try
        {
            canvas.CopyPixels(new PixelRect(size), held.AddrOfPinnedObject(), values.Length, photo.Width * 4);
        }
        finally
        {
            held.Free();
        }

        var swapped = canvas.Format == PixelFormats.Rgba8888;
        for (var at = 0; at < values.Length; at += 4)
        {
            if (swapped) (values[at], values[at + 2]) = (values[at + 2], values[at]);
            // The canvas keeps colours already mixed with how see-through they are. Take that out again.
            if (values[at + 3] is > 0 and < 255 and var alpha)
                for (var part = 0; part < 3; part++) values[at + part] = (byte)Math.Min(255, (values[at + part] * 255 + alpha / 2) / alpha);
        }

        return photo with { Bgra = values };
    }

    /// <summary>A small picture for a list, or null if the file cannot be read.</summary>
    public static Bitmap? Small(string path, int height) => Small(() => ImageTools.OpenUpright(path), height);

    public static Bitmap? Small(byte[] png, int height) => Small(() => new MagickImage(png), height);

    private static Bitmap? Small(Func<MagickImage> open, int height)
    {
        try
        {
            using var image = open();
            image.Thumbnail(0, (uint)height);
            using var values = image.GetPixels();
            return Show(new Pixels((int)image.Width, (int)image.Height, values.ToByteArray(PixelMapping.BGRA)!));
        }
        catch (Exception e) when (e is MagickException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
