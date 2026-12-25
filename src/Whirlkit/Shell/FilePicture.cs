using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Whirlkit.Shell;

/// <summary>The small picture File Explorer shows for a file: the photo itself, a PDF's first page, or an icon.</summary>
internal static class FilePicture
{
    /// <summary>Null when Windows has none, for example because the file is gone.</summary>
    public static Task<BitmapSource?> LoadAsync(string path, int size) => StaThread.Run(() => Load(path, size));

    private static BitmapSource? Load(string path, int size)
    {
        var type = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(path, 0, ref type, out var item) != 0) return null;
        if (item.GetImage(new Size { Width = size, Height = size }, 0, out var handle) != 0) return null;
        try
        {
            // WPF's own conversion turns the see-through parts of icons black, so read the pixels directly.
            if (GetObject(handle, Marshal.SizeOf<DibSection>(), out var picture) == 0 || picture.Bits == 0 || picture.BitsPerPixel != 32) return null;
            BitmapSource image = BitmapSource.Create(picture.Width, picture.Height, 96, 96, PixelFormats.Pbgra32, null,
                picture.Bits, picture.Stride * picture.Height, picture.Stride);
            // A positive height means the rows are stored from the bottom up.
            if (picture.HeaderHeight > 0) image = new TransformedBitmap(image, new ScaleTransform(1, -1));
            image = new WriteableBitmap(image);
            image.Freeze();
            return image;
        }
        finally
        {
            DeleteObject(handle);
        }
    }

    [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(Size size, int flags, out nint bitmap);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, nint context, ref Guid type,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);

    [DllImport("gdi32.dll")]
    private static extern int GetObject(nint handle, int size, out DibSection section);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct Size
    {
        public int Width, Height;
    }

    /// <summary>Windows' DIBSECTION. Only the parts used here have names.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 104)]
    private struct DibSection
    {
        [FieldOffset(4)] public int Width;
        [FieldOffset(8)] public int Height;
        [FieldOffset(12)] public int Stride;
        [FieldOffset(18)] public ushort BitsPerPixel;
        [FieldOffset(24)] public nint Bits;
        [FieldOffset(40)] public int HeaderHeight;
    }
}
