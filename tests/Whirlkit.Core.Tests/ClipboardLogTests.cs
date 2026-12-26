namespace Whirlkit.Core.Tests;

public sealed class ClipboardLogTests
{
    private static ClipboardEntry Text(string value) => new ClipboardEntry.Text(value);

    [Fact]
    public void Newest_is_first_and_copying_again_moves_it_up()
    {
        var log = new ClipboardLog();
        foreach (var text in new[] { "a", "b", "c", "a" }) log.Add(Text(text));
        Assert.Equal([Text("a"), Text("c"), Text("b")], log.Entries);
    }

    [Fact]
    public void The_same_files_are_one_entry()
    {
        var log = new ClipboardLog();
        log.Add(new ClipboardEntry.Files(["x", "y"]));
        log.Add(Text("a"));
        log.Add(new ClipboardEntry.Files(["x", "y"]));
        Assert.Equal(2, log.Entries.Count);
    }

    [Fact]
    public void Old_entries_drop_off_and_empty_or_huge_text_is_ignored()
    {
        var log = new ClipboardLog(capacity: 3);
        for (var i = 0; i < 10; i++) log.Add(Text($"{i}"));
        log.Add(Text("  \n"));
        log.Add(Text(new string('x', 2_000_000)));
        Assert.Equal([Text("9"), Text("8"), Text("7")], log.Entries);
    }

    [Fact]
    public void Pictures_only_get_so_much_memory_and_the_oldest_go_first()
    {
        static ClipboardEntry Picture(byte mark) => new ClipboardEntry.Picture([.. Enumerable.Repeat(mark, 40)], 10, 10, $"shot {mark}");
        var log = new ClipboardLog(pictureBytes: 100);
        log.Add(Picture(1));
        log.Add(Text("a"));
        log.Add(Picture(2));
        log.Add(Picture(3));
        log.Add(new ClipboardEntry.Picture(new byte[500], 99, 99, "big"));
        Assert.Equal([Picture(3), Picture(2), Text("a")], log.Entries);
        log.Add(Picture(2));
        Assert.Equal([Picture(2), Picture(3), Text("a")], log.Entries);
        Assert.Equal("shot 2", log.Entries[0].Preview);
    }

    [Fact]
    public void A_picture_pasted_from_the_list_keeps_its_name()
    {
        var log = new ClipboardLog();
        log.Add(new ClipboardEntry.Picture([1, 2, 3], 10, 10, "Business card"));
        log.Add(Text("a"));
        log.Add(new ClipboardEntry.Picture([1, 2, 3], 10, 10, "Picture 2026-12-26 001532"));
        Assert.Equal(["Business card", "a"], log.Entries.Select(entry => entry.Preview));
    }

    [Fact]
    public void One_entry_or_all_can_be_deleted()
    {
        var log = new ClipboardLog();
        foreach (var text in new[] { "a", "b", "c" }) log.Add(Text(text));
        log.Remove(Text("b"));
        Assert.Equal([Text("c"), Text("a")], log.Entries);
        log.Clear();
        Assert.Empty(log.Entries);
    }

    [Fact]
    public void Previews_are_one_short_line()
    {
        Assert.Equal("one two three", Text("  one\r\n two\t three ").Preview);
        Assert.Equal(161, Text(new string('x', 500)).Preview.Length);
        Assert.Equal("2 files: a.txt, b.txt", new ClipboardEntry.Files([Path.Combine("folder", "a.txt"), Path.Combine("folder", "b.txt")]).Preview);
    }
}
