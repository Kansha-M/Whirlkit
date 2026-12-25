namespace Whirlkit.Core;

/// <summary>What was selected in File Explorer when the wheel opened.</summary>
public sealed record Selection(string? Folder, IReadOnlyList<string> Files, IReadOnlyList<string> Folders)
{
    public static Selection Empty { get; } = new(null, [], []);

    public IReadOnlyList<string> All { get; } = [.. Folders, .. Files];
}

public abstract record WheelCommand
{
    public sealed record Compress(CompressLevel Level) : WheelCommand;
    /// <summary>Asks for a size first.</summary>
    public sealed record CompressToLimit : WheelCommand;
    public sealed record Reduce(ReduceTarget Target) : WheelCommand;
    public sealed record Convert(PhotoFormat Format) : WheelCommand;
    public sealed record PhotosToPdf : WheelCommand;
    /// <summary>Video and sound.</summary>
    public sealed record ConvertMedia(MediaFormat Format) : WheelCommand;
    public sealed record Edit : WheelCommand;
    public sealed record Organize(OrganizeBy By) : WheelCommand;
    public sealed record Rename : WheelCommand;
    public sealed record Zip : WheelCommand;
    public sealed record Unzip : WheelCommand;
    public sealed record MergePdf : WheelCommand;
    public sealed record SplitPdf : WheelCommand;
    public sealed record History : WheelCommand;
    public sealed record ScreenText : WheelCommand;
    public sealed record PhotoText : WheelCommand;
    public sealed record Video : WheelCommand;
    public sealed record Settings : WheelCommand;
    public sealed record Help : WheelCommand;
}

public enum WheelIcon { Compress, Reduce, Convert, Edit, Organize, Pack, Clipboard, Tools }

/// <param name="Enabled">A disabled option stays in its place, so the number keys always mean the same thing.</param>
public sealed record WheelOption(string Label, string Detail, WheelCommand Command, bool Enabled = true);

/// <param name="Hint">Shown in the hub while the slice is highlighted. For a disabled slice, why it is disabled.</param>
public sealed record WheelSlice(
    string Label,
    WheelIcon Icon,
    string Hint,
    bool Enabled,
    IReadOnlyList<WheelOption> Options,
    WheelCommand? Command = null);

public static class WheelMenu
{
    public static IReadOnlyList<WheelSlice> Build(Selection selection, DateTime today)
    {
        var compressible = selection.Files.Count(ImageTools.CanCompress);
        var reducible = selection.Files.Count(ImageTools.CanReduce);
        var readable = selection.Files.Count(ImageTools.CanRead);
        var videos = selection.Files.Count(MediaConvert.IsVideo);
        var sounds = selection.Files.Count(MediaConvert.IsAudio);
        var zips = selection.Files.Count(ZipTools.IsZip);
        var pdfs = selection.Files.Count(PdfTools.IsPdf);
        var files = selection.Files.Count;
        var all = selection.All.Count;

        return
        [
            new("Compress", WheelIcon.Compress,
                compressible > 0 ? $"Make {Count(compressible, "photo")} smaller" : "Select a JPG, PNG or WebP",
                compressible > 0,
                [
                    new("Best", "Looks the same", new WheelCommand.Compress(CompressLevel.Best)),
                    new("Balanced", "Good for sharing", new WheelCommand.Compress(CompressLevel.Balanced)),
                    new("Smallest", "Some detail lost", new WheelCommand.Compress(CompressLevel.Smallest)),
                    new("Size limit…", "Under 200 KB…", new WheelCommand.CompressToLimit()),
                ]),
            new("Reduce", WheelIcon.Reduce,
                reducible > 0 ? $"Fewer pixels for {Count(reducible, "photo")}" : "Select a photo",
                reducible > 0,
                [
                    new("Half", "50%", new WheelCommand.Reduce(ReduceTarget.Half)),
                    new("1920 px", "Full HD", new WheelCommand.Reduce(ReduceTarget.Px1920)),
                    new("1280 px", "Web, chat", new WheelCommand.Reduce(ReduceTarget.Px1280)),
                    new("800 px", "Email", new WheelCommand.Reduce(ReduceTarget.Px800)),
                ]),
            Convert(readable, videos, sounds),
            new("Edit", WheelIcon.Edit,
                readable == 1 ? "Crop, turn or draw on this photo" : readable > 1 ? "Select one photo to edit" : "Select a photo",
                readable == 1, [], new WheelCommand.Edit()),
            new("Organize", WheelIcon.Organize,
                files > 0 ? $"Sort or rename {Count(files, "file")}" : "Select some files",
                files > 0,
                [
                    new("By type", "Images, Videos…", new WheelCommand.Organize(OrganizeBy.Type)),
                    new("By month", $"{today:yyyy-MM}", new WheelCommand.Organize(OrganizeBy.Month)),
                    new("By date", $"{today:yyyy-MM-dd}", new WheelCommand.Organize(OrganizeBy.Date)),
                    new("Rename…", "Many at once", new WheelCommand.Rename()),
                ]),
            new("ZIP · PDF", WheelIcon.Pack,
                all > 0 ? $"Pack or split {Count(all, "item")}" : "Select files or a folder",
                all > 0,
                [
                    new("Make ZIP", all > 1 ? "All in one file" : "Easy to send", new WheelCommand.Zip()),
                    new("Open ZIP", "Into a folder", new WheelCommand.Unzip(), zips > 0),
                    new("Join PDFs", "Into one PDF", new WheelCommand.MergePdf(), pdfs > 1),
                    new("Split PDF", "Page by page", new WheelCommand.SplitPdf(), pdfs > 0),
                ]),
            new("Clipboard", WheelIcon.Clipboard, "Pick something you copied and paste it", true, [], new WheelCommand.History()),
            new("Tools", WheelIcon.Tools, "Read text, get a video, change settings", true,
                [
                    new("Screen text", "Drag over it", new WheelCommand.ScreenText()),
                    new("Photo text", "Read a photo", new WheelCommand.PhotoText(), readable == 1),
                    new("Video", "From a link", new WheelCommand.Video()),
                    new("Settings", "Colours, size", new WheelCommand.Settings()),
                    new("Help", "What it all does", new WheelCommand.Help()),
                ]),
        ];
    }

    /// <summary>The options follow what is selected. With several kinds, photos go first and then video.</summary>
    private static WheelSlice Convert(int photos, int videos, int sounds)
    {
        if (photos == 0 && videos > 0)
        {
            return new("Convert", WheelIcon.Convert, $"Change the format of {Count(videos, "video")}", true,
            [
                new("MP4", "Plays anywhere", new WheelCommand.ConvertMedia(MediaFormat.Mp4)),
                new("WebM", "For websites", new WheelCommand.ConvertMedia(MediaFormat.WebM)),
                new("GIF", $"First {MediaConvert.GifSeconds} seconds", new WheelCommand.ConvertMedia(MediaFormat.Gif)),
                new("MP3", "Only the sound", new WheelCommand.ConvertMedia(MediaFormat.Mp3)),
                new("M4A", "Sound for phones", new WheelCommand.ConvertMedia(MediaFormat.M4a)),
                new("WAV", "Sound, no loss", new WheelCommand.ConvertMedia(MediaFormat.Wav)),
            ]);
        }

        if (photos == 0 && sounds > 0)
        {
            return new("Convert", WheelIcon.Convert, $"Change the format of {Count(sounds, "song")}", true,
            [
                new("MP3", "Plays anywhere", new WheelCommand.ConvertMedia(MediaFormat.Mp3)),
                new("M4A", "Good on phones", new WheelCommand.ConvertMedia(MediaFormat.M4a)),
                new("WAV", "For editing", new WheelCommand.ConvertMedia(MediaFormat.Wav)),
                new("FLAC", "Small, no loss", new WheelCommand.ConvertMedia(MediaFormat.Flac)),
                new("OGG", "For games, web", new WheelCommand.ConvertMedia(MediaFormat.Ogg)),
            ]);
        }

        return new("Convert", WheelIcon.Convert,
            photos > 0 ? $"Change the format of {Count(photos, "photo")}" : "Select a photo, video or song", photos > 0,
            [
                new("JPG", "Works anywhere", new WheelCommand.Convert(PhotoFormat.Jpg)),
                new("PNG", "No detail lost", new WheelCommand.Convert(PhotoFormat.Png)),
                new("WebP", "Small, for web", new WheelCommand.Convert(PhotoFormat.WebP)),
                new("PDF", photos > 1 ? "All in one file" : "One page", new WheelCommand.PhotosToPdf()),
                new("GIF", "256 colours", new WheelCommand.Convert(PhotoFormat.Gif)),
                new("ICO", "Windows icon", new WheelCommand.Convert(PhotoFormat.Ico)),
            ]);
    }

    public static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";
}
