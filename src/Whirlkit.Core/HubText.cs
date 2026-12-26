namespace Whirlkit.Core;

/// <summary>What the middle of the wheel says while nothing is highlighted.</summary>
public sealed record HubText(string Title, string Detail)
{
    public static HubText For(Selection selection)
    {
        switch (selection.All)
        {
            case []:
                return new HubText("Nothing selected", "Pick files first");
            case [var only]:
                var kind = selection.Files.Count == 1
                    ? $"{Path.GetExtension(only).TrimStart('.').ToUpperInvariant()} · {ByteSize.Format(Size([only]))}".TrimStart(' ', '·')
                    : "Folder";
                return new HubText(Path.GetFileName(only), kind);
            default:
                var detail = selection.Files.Count == 0 ? "Folders" : ByteSize.Format(Size(selection.Files));
                return new HubText($"{selection.All.Count} items", detail);
        }
    }

    private static long Size(IEnumerable<string> files)
    {
        long total = 0;
        foreach (var file in files)
        {
            try { total += new FileInfo(file).Length; }
            catch (IOException) { }
        }

        return total;
    }
}
