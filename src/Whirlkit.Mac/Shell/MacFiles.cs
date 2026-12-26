namespace Whirlkit.Shell;

internal static class MacFiles
{
    /// <summary>Moves things to the Trash. Returns false if that failed for any of them.</summary>
    public static Task<bool> TrashAsync(IReadOnlyList<string> paths) => Task.Run(() =>
    {
        using var pool = new ObjC.Pool();
        var files = ObjC.Send(ObjC.Class("NSFileManager"), "defaultManager");
        return paths.Count(path => !ObjC.Ask(files, "trashItemAtURL:resultingItemURL:error:", ObjC.FileUrl(path), 0, 0)) == 0;
    });
}
