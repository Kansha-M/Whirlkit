using System.Collections.Specialized;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Whirlkit.Core;

namespace Whirlkit.Shell;

/// <summary>What can be known about the place something was copied from.</summary>
internal sealed record CopySource(string? WindowTitle, bool IsScreenshot)
{
    public static CopySource Unknown { get; } = new(null, false);

    /// <summary>Ask as soon as something is copied, while the window is still in front.</summary>
    public static CopySource Now()
    {
        // Print Screen leaves no owner at all.
        var owner = Native.ProgramOf(Native.GetClipboardOwner());
        var screenshot = owner is null || owner.Contains("snip", StringComparison.OrdinalIgnoreCase)
            || owner.Contains("ScreenClip", StringComparison.OrdinalIgnoreCase) || owner.Contains("ScreenSketch", StringComparison.OrdinalIgnoreCase);
        return new CopySource(Native.TitleOf(Native.GetForegroundWindow()), screenshot);
    }
}

/// <summary>Reads and fills the Windows clipboard.</summary>
internal static class SystemClipboard
{
    /// <summary>The name browsers and image programs use for a PNG on the clipboard.</summary>
    private const string PngFormat = "PNG";

    /// <summary>Returns false if another program kept the clipboard locked.</summary>
    public static bool CopyText(string text) => Put(new ClipboardEntry.Text(text));

    /// <summary>Returns false if another program kept the clipboard locked.</summary>
    public static bool Put(ClipboardEntry entry)
    {
        var data = Pack(entry);
        return Retry(() => { Clipboard.SetDataObject(data, copy: true); return true; });
    }

    /// <summary>A web link if that is what was copied last, otherwise null.</summary>
    public static Uri? CopiedLink() => VideoDownload.ParseLink(Retry(() => Clipboard.ContainsText() ? Clipboard.GetText() : null));

    internal static DataObject Pack(ClipboardEntry entry)
    {
        var data = new DataObject();
        switch (entry)
        {
            case ClipboardEntry.Text(var text):
                data.SetText(text);
                break;
            case ClipboardEntry.Files(var paths):
                var list = new StringCollection();
                list.AddRange([.. paths]);
                data.SetFileDropList(list);
                // Always a copy, even if the files were cut at the time: they may have been moved since.
                data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes((int)DragDropEffects.Copy)));
                break;
            case ClipboardEntry.Picture picture:
                data.SetImage(Decode(picture.Png));
                data.SetData(PngFormat, new MemoryStream(picture.Png), autoConvert: false);
                break;
        }

        return data;
    }

    /// <summary>
    /// What the data holds, or null for nothing useful and for things marked as private. Must start on the
    /// UI thread; packing a picture then continues in the background.
    /// </summary>
    /// <param name="source">Where it was copied, to find a name for a picture.</param>
    internal static Task<ClipboardEntry?> UnpackAsync(IDataObject? data, CopySource source)
    {
        if (data is null || IsPrivate(data)) return Nothing();
        if (data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) return Found(new ClipboardEntry.Files(files));
        if (data.GetData(DataFormats.UnicodeText) is string text) return Found(new ClipboardEntry.Text(text));

        var name = PictureName.Guess(data.GetDataPresent(DataFormats.Html) ? data.GetData(DataFormats.Html) as string : null,
            source.WindowTitle, source.IsScreenshot, DateTime.Now);

        // Take the ready-made PNG when there is one: the older format often loses see-through parts.
        if (data.GetDataPresent(PngFormat) && data.GetData(PngFormat) is MemoryStream { Length: > 0 } png)
        {
            var bytes = png.ToArray();
            return Task.Run<ClipboardEntry?>(() => Picture(bytes, name));
        }

        if (data.GetData(DataFormats.Bitmap) is not BitmapSource bitmap) return Nothing();
        bitmap.Freeze();
        return Task.Run<ClipboardEntry?>(() => Picture(Encode(bitmap), name));

        static Task<ClipboardEntry?> Nothing() => Task.FromResult<ClipboardEntry?>(null);
        static Task<ClipboardEntry?> Found(ClipboardEntry entry) => Task.FromResult<ClipboardEntry?>(entry);
    }

    internal static BitmapSource Decode(byte[] png, int height = 0)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        if (height > 0) image.DecodePixelHeight = height;
        image.StreamSource = new MemoryStream(png);
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static ClipboardEntry.Picture Picture(byte[] png, string name)
    {
        var size = BitmapFrame.Create(new MemoryStream(png), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        return new ClipboardEntry.Picture(png, size.PixelWidth, size.PixelHeight, name);
    }

    private static byte[] Encode(BitmapSource bitmap)
    {
        // Many programs leave the see-through value at zero, which would make the whole picture invisible.
        var solid = new FormatConvertedBitmap(bitmap, PixelFormats.Bgr24, null, 0);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(solid) } };
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    /// <summary>Password managers use these marks to ask clipboard tools to look away.</summary>
    private static bool IsPrivate(IDataObject data)
    {
        if (data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing")) return true;
        return data.GetDataPresent("CanIncludeInClipboardHistory")
               && data.GetData("CanIncludeInClipboardHistory") is MemoryStream { Length: >= 4 } allowed
               && BitConverter.ToInt32(allowed.ToArray()) == 0;
    }

    /// <summary>Another program can hold the clipboard for a moment. Try a few times before giving up.</summary>
    private static T? Retry<T>(Func<T> action)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try { return action(); }
            catch (COMException) { Thread.Sleep(50); }
        }

        return default;
    }
}
