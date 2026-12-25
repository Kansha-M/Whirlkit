using System.IO.Compression;

namespace Whirlkit.Core;

/// <summary>Makes and opens ZIP files.</summary>
public static class ZipTools
{
    /// <summary>These are compressed already. Trying again takes time and saves nothing.</summary>
    private static readonly HashSet<string> AlreadySmall = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".heic", ".avif", ".gif", ".mp4", ".mkv", ".mov", ".webm", ".mp3", ".m4a",
        ".aac", ".ogg", ".opus", ".zip", ".rar", ".7z", ".gz", ".docx", ".xlsx", ".pptx",
    };

    public static bool IsZip(string path) => Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Packs files and folders into one ZIP next to them. If any file cannot be read nothing is made,
    /// so a ZIP is never missing something without saying so.
    /// </summary>
    public static FileOutcome Create(IReadOnlyList<string> paths, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        var parent = Path.GetDirectoryName(paths[0])!;
        var name = paths.Count > 1 ? Path.GetFileName(parent)
            : Directory.Exists(paths[0]) ? Path.GetFileName(paths[0])
            : Path.GetFileNameWithoutExtension(paths[0]);
        // Straight on a drive ("D:\") there is no folder name to use.
        if (name.Length == 0) name = "Files";

        var current = paths[0];
        try
        {
            var entries = paths.SelectMany(path => Entries(path, Path.GetFileName(path))).ToList();
            var total = entries.Sum(entry => Math.Max(0, entry.Size));
            long done = 0;

            var output = SafeFile.Write(Path.Combine(parent, name + ".zip"), stream =>
            {
                using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
                foreach (var (path, entryName, size) in entries)
                {
                    cancel.ThrowIfCancellationRequested();
                    current = path;
                    if (size < 0) zip.CreateEntry(entryName + "/");
                    else zip.CreateEntryFromFile(path, entryName,
                        AlreadySmall.Contains(Path.GetExtension(path)) ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
                    done += Math.Max(0, size);
                    progress?.Report(total == 0 ? 1 : (double)done / total);
                }
            });
            return new FileOutcome(paths[0], OutcomeKind.Done, output, total, new FileInfo(output).Length);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return FileOutcome.Fail(current, $"{Path.GetFileName(current)}: {e.Message}");
        }
    }

    /// <summary>Unpacks a ZIP into a new folder next to it.</summary>
    public static FileOutcome Extract(string path)
    {
        var parent = Path.GetDirectoryName(path)!;
        var temp = SafeFile.TempPathIn(parent);
        try
        {
            using (var zip = ZipFile.OpenRead(path))
            {
                if (zip.Entries.Any(entry => entry.IsEncrypted)) return FileOutcome.Fail(path, "This ZIP needs a password, which Whirlkit cannot use yet");
                var needed = zip.Entries.Sum(entry => entry.Length);
                if (needed > new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace)
                    return FileOutcome.Fail(path, $"Not enough free space: it needs {ByteSize.Format(needed)}");
                // This refuses entries such as "..\..\file" that try to land outside the folder.
                zip.ExtractToDirectory(temp);
            }

            // Many ZIPs hold a single folder. Use that one rather than a folder inside a folder.
            var inside = Directory.GetFileSystemEntries(temp);
            var wrapped = inside.Length == 1 && Directory.Exists(inside[0]);
            var output = SafeFile.MoveToFreeName(wrapped ? inside[0] : temp,
                Path.Combine(parent, wrapped ? Path.GetFileName(inside[0]) : Path.GetFileNameWithoutExtension(path)));
            return new FileOutcome(path, OutcomeKind.Done, output);
        }
        catch (InvalidDataException)
        {
            return FileOutcome.Fail(path, "This ZIP is damaged");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return FileOutcome.Fail(path, e.Message);
        }
        finally
        {
            if (Directory.Exists(temp)) SafeFile.TryDelete(temp);
        }
    }

    /// <summary>Everything under a path. A size of -1 marks an empty folder.</summary>
    private static IEnumerable<(string Path, string Name, long Size)> Entries(string path, string name)
    {
        if (!Directory.Exists(path))
        {
            yield return (path, name, new FileInfo(path).Length);
            yield break;
        }

        var any = false;
        foreach (var child in Directory.EnumerateFileSystemEntries(path))
        {
            // A link to another folder could lead in circles.
            if (Directory.Exists(child) && new DirectoryInfo(child).LinkTarget is not null) continue;
            any = true;
            foreach (var entry in Entries(child, $"{name}/{Path.GetFileName(child)}")) yield return entry;
        }

        if (!any) yield return (path, name, -1);
    }
}
