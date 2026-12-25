using System.Globalization;
using ImageMagick;

namespace Whirlkit.Core;

public enum OrganizeBy { Type, Month, Date }

public sealed record MovedFile(string From, string To);

/// <summary>Everything needed to report an organize run and to take it back.</summary>
public sealed record OrganizeResult(
    IReadOnlyList<MovedFile> Moved,
    IReadOnlyList<string> CreatedFolders,
    IReadOnlyList<FileOutcome> NotMoved);

/// <summary>Moves files into sub-folders of the folder they are already in.</summary>
public static class Organizer
{
    private static readonly Dictionary<string, string> FolderByExtension = BuildTypeMap();

    public static string TypeFolder(string path) =>
        FolderByExtension.GetValueOrDefault(Path.GetExtension(path), "Other");

    public static OrganizeResult Organize(IEnumerable<string> files, OrganizeBy by)
    {
        var moved = new List<MovedFile>();
        var created = new List<string>();
        var notMoved = new List<FileOutcome>();

        foreach (var file in files)
        {
            try
            {
                if (!File.Exists(file))
                {
                    notMoved.Add(FileOutcome.Fail(file, "The file is no longer there"));
                    continue;
                }

                if (File.GetAttributes(file).HasFlag(FileAttributes.System))
                {
                    notMoved.Add(FileOutcome.Skip(file, "Windows system files are left alone"));
                    continue;
                }

                var parent = Path.GetDirectoryName(file)!;
                var name = FolderNameFor(file, by);
                if (string.Equals(Path.GetFileName(parent), name, StringComparison.OrdinalIgnoreCase))
                {
                    notMoved.Add(FileOutcome.Skip(file, $"Already in {name}"));
                    continue;
                }

                var target = Path.Combine(parent, name);
                if (!Directory.Exists(target))
                {
                    Directory.CreateDirectory(target);
                    created.Add(target);
                }

                moved.Add(new MovedFile(file, SafeFile.MoveToFreeName(file, Path.Combine(target, Path.GetFileName(file)))));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                notMoved.Add(FileOutcome.Fail(file, e.Message));
            }
        }

        RemoveEmpty(created);
        return new OrganizeResult(moved, created, notMoved);
    }

    /// <summary>Puts the files back. Returns how many could not be returned.</summary>
    public static int Undo(OrganizeResult result)
    {
        var failed = 0;
        foreach (var move in result.Moved.Reverse())
        {
            try
            {
                SafeFile.MoveToFreeName(move.To, move.From);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                failed++;
            }
        }

        RemoveEmpty(result.CreatedFolders);
        return failed;
    }

    private static string FolderNameFor(string file, OrganizeBy by) => by switch
    {
        OrganizeBy.Type => TypeFolder(file),
        OrganizeBy.Month => DateOf(file).ToString("yyyy-MM", CultureInfo.InvariantCulture),
        _ => DateOf(file).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
    };

    /// <summary>When a photo was taken if the camera recorded it, otherwise when the file was last changed.</summary>
    public static DateTime DateOf(string file)
    {
        if (Path.GetExtension(file).ToLowerInvariant() is ".jpg" or ".jpeg" or ".heic" or ".tif" or ".tiff")
        {
            try
            {
                using var image = new MagickImage();
                image.Ping(file);
                var taken = image.GetExifProfile()?.GetValue(ExifTag.DateTimeOriginal)?.Value;
                if (DateTime.TryParseExact(taken?.TrimEnd('\0'), "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var date))
                    return date;
            }
            catch (MagickException)
            {
                // Not a readable photo. The file date still works.
            }
        }

        return File.GetLastWriteTime(file);
    }

    private static void RemoveEmpty(IEnumerable<string> folders)
    {
        foreach (var folder in folders)
        {
            try
            {
                if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
                    Directory.Delete(folder);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private static Dictionary<string, string> BuildTypeMap()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Add("Images", "jpg jpeg png gif webp bmp tif tiff heic heif avif svg ico raw cr2 cr3 nef arw dng psd");
        Add("Videos", "mp4 mkv mov avi webm wmv m4v flv 3gp mpg mpeg");
        Add("Audio", "mp3 wav flac aac ogg m4a opus wma");
        Add("Documents", "pdf doc docx odt rtf txt md xls xlsx csv ods ppt pptx odp epub");
        Add("Archives", "zip rar 7z tar gz bz2 xz iso");
        Add("Programs", "exe msi msix appx bat cmd ps1");
        Add("Shortcuts", "lnk url");
        return map;

        void Add(string folder, string extensions)
        {
            foreach (var extension in extensions.Split(' ')) map["." + extension] = folder;
        }
    }
}
