using System.Globalization;

namespace Whirlkit.Core;

/// <summary>File work that never overwrites something the user already has.</summary>
public static class SafeFile
{
    /// <summary>Sorts names the way File Explorer does: "page 2" before "page 10".</summary>
    public static StringComparer NaturalOrder { get; } =
        StringComparer.Create(CultureInfo.CurrentCulture, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);

    /// <summary>
    /// Moves a file or folder to <paramref name="desired"/>. If that name is taken, tries
    /// "name (2).ext", "name (3).ext" and so on. Returns the path that was used.
    /// </summary>
    public static string MoveToFreeName(string source, string desired)
    {
        var isFolder = Directory.Exists(source);
        var parent = Path.GetDirectoryName(desired)!;
        var name = isFolder ? Path.GetFileName(desired) : Path.GetFileNameWithoutExtension(desired);
        var extension = isFolder ? "" : Path.GetExtension(desired);

        for (var number = 1; ; number++)
        {
            var candidate = number == 1 ? desired : Path.Combine(parent, $"{name} ({number}){extension}");
            if (Path.Exists(candidate)) continue;
            try
            {
                if (isFolder) Directory.Move(source, candidate);
                else File.Move(source, candidate, overwrite: false);
                return candidate;
            }
            catch (IOException) when (Path.Exists(candidate) && Path.Exists(source))
            {
                // Something took the name between the check and the move. Try the next one.
            }
        }
    }

    /// <summary>What a file name cannot hold here. Path.GetInvalidFileNameChars leaves out ":" on a Mac, which Finder shows as "/".</summary>
    public static IReadOnlyList<char> NotInNames { get; } = OperatingSystem.IsWindows() ? Path.GetInvalidFileNameChars() : ['/', ':', '\0'];

    /// <summary>A name for unfinished work, next to where the finished file will go.</summary>
    public static string TempPathIn(string folder) => Path.Combine(folder, $".whirlkit-{Guid.NewGuid():N}.tmp");

    /// <summary>Writes to a temporary file first, so a failure never leaves half a file under the real name.</summary>
    public static string Write(string desired, Action<Stream> write)
    {
        var temp = TempPathIn(Path.GetDirectoryName(desired)!);
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite)) write(stream);
            return MoveToFreeName(temp, desired);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    /// <summary>Only for Whirlkit's own temporary files and folders.</summary>
    public static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
            else File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
