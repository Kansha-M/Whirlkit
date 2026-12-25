namespace Whirlkit.Core;

public abstract record ClipboardEntry
{
    public sealed record Text(string Value) : ClipboardEntry
    {
        public override string Preview { get; } = Shorten(Value);
    }

    public sealed record Files(IReadOnlyList<string> Paths) : ClipboardEntry
    {
        public override string Preview { get; } = Paths.Count == 1
            ? Path.GetFileName(Paths[0])
            : $"{Paths.Count} files: {Shorten(string.Join(", ", Paths.Select(Path.GetFileName)))}";

        public bool Equals(Files? other) => other is not null && Paths.SequenceEqual(other.Paths);

        public override int GetHashCode() => Paths.Aggregate(0, HashCode.Combine);
    }

    /// <summary>A copied image, such as a screenshot. Kept as PNG, which is far smaller than the raw pixels.</summary>
    /// <param name="Name">Without extension. See <see cref="PictureName"/>.</param>
    public sealed record Picture(byte[] Png, int Width, int Height, string Name) : ClipboardEntry
    {
        public override string Preview => Name;

        public bool Equals(Picture? other) => other is not null && Png.AsSpan().SequenceEqual(other.Png);

        public override int GetHashCode() => HashCode.Combine(Png.Length, Width, Height);
    }

    /// <summary>One line that is enough to recognise it by.</summary>
    public abstract string Preview { get; }

    private static string Shorten(string text)
    {
        // Only look at the start: a copied document can be huge.
        var line = string.Join(' ', text[..Math.Min(text.Length, 600)].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length <= 160 ? line : line[..160] + "…";
    }
}

/// <summary>
/// What was copied since Whirlkit started, newest first. It is only ever kept in memory:
/// nothing is written to disk, and closing Whirlkit forgets it.
/// </summary>
/// <param name="pictureBytes">All pictures together may take this much memory. The oldest go first.</param>
public sealed class ClipboardLog(int capacity = 60, long pictureBytes = 100_000_000)
{
    private const int LongestText = 1_000_000;
    private readonly List<ClipboardEntry> _entries = [];

    public IReadOnlyList<ClipboardEntry> Entries => _entries;

    public event Action? Changed;

    /// <summary>Copying something again moves it to the top instead of listing it twice.</summary>
    public void Add(ClipboardEntry entry)
    {
        if (entry is ClipboardEntry.Text { Value: var text } && (string.IsNullOrWhiteSpace(text) || text.Length > LongestText)) return;
        if (entry is ClipboardEntry.Picture picture && picture.Png.Length > pictureBytes) return;
        if (_entries.Count > 0 && _entries[0].Equals(entry)) return;
        // Keep the one from before: a picture pasted from here comes back without the name it had.
        if (_entries.IndexOf(entry) is >= 0 and var known)
        {
            entry = _entries[known];
            _entries.RemoveAt(known);
        }

        _entries.Insert(0, entry);
        if (_entries.Count > capacity) _entries.RemoveAt(capacity);
        while (_entries.OfType<ClipboardEntry.Picture>().Sum(item => (long)item.Png.Length) > pictureBytes)
            _entries.Remove(_entries.OfType<ClipboardEntry.Picture>().Last());
        Changed?.Invoke();
    }

    public void Remove(ClipboardEntry entry)
    {
        if (_entries.Remove(entry)) Changed?.Invoke();
    }

    public void Clear()
    {
        _entries.Clear();
        Changed?.Invoke();
    }
}
