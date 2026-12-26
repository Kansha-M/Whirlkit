using Avalonia.Input;
using Whirlkit.Core;
using Whirlkit.Shell;
using Whirlkit.Ui;

namespace Whirlkit.Tests;

public sealed class PartsTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Theory]
    [InlineData("Ctrl+Alt+W", 13)]
    [InlineData("Ctrl+Alt+Q", 12)]
    [InlineData("Ctrl+A", 0)]
    [InlineData("Ctrl+M", 46)]
    [InlineData("Ctrl+0", 29)]
    [InlineData("Ctrl+9", 25)]
    [InlineData("Ctrl+Space", 49)]
    [InlineData("Ctrl+F5", 96)]
    public void Every_key_has_its_place_on_a_Mac(string text, uint place) => Assert.Equal(place, GlobalHotkey.KeyCode(Hotkey.Parse(text)!.VirtualKey));

    [Fact]
    public void No_two_keys_share_a_place()
    {
        var keys = Enumerable.Range('A', 26).Concat(Enumerable.Range('0', 10)).Select(key => GlobalHotkey.KeyCode((uint)key)).ToList();
        Assert.DoesNotContain(null, keys);
        Assert.Equal(36, keys.Distinct().Count());
    }

    [Fact]
    public void Shortcuts_are_read_and_named_as_on_a_Mac()
    {
        Assert.Equal("Control+Option+W", SettingsWindow.Read(Key.W, KeyModifiers.Control | KeyModifiers.Alt)!.MacText);
        Assert.Equal("Shift+Command+1", SettingsWindow.Read(Key.D1, KeyModifiers.Meta | KeyModifiers.Shift)!.MacText);
        Assert.Null(SettingsWindow.Read(Key.W, KeyModifiers.Shift));
    }

    [Fact]
    public void Finders_answer_becomes_a_folder_with_files_and_folders()
    {
        var file = _temp.File("My photo.jpg");
        var folder = Directory.CreateDirectory(Path.Combine(_temp.Path, "Trip")).FullName;
        var selection = Finder.Parse($"@{_temp.Path}/\n{file}\n{folder}/\n/gone.txt\n");
        Assert.Equal(_temp.Path, selection.Folder);
        Assert.Equal([file], selection.Files);
        Assert.Equal([folder], selection.Folders);
        Assert.Null(Finder.Parse("").Folder);
    }

    [Fact]
    public void Opening_at_login_can_be_switched_on_and_off()
    {
        var folder = Path.Combine(_temp.Path, "LaunchAgents");
        var entry = new AtLogin("/Applications/Tom & Jerry/Whirlkit.app", folder);
        Assert.False(entry.Enabled);
        entry.Enabled = true;
        Assert.True(entry.Enabled);
        Assert.Contains("Tom &amp; Jerry", File.ReadAllText(Path.Combine(folder, AtLogin.Name + ".plist")));
        // After Whirlkit was moved the old entry leads nowhere.
        Assert.False(new AtLogin("/Applications/Whirlkit.app", folder).Enabled);
        entry.Enabled = false;
        Assert.False(entry.Enabled);
    }

    [Theory]
    [InlineData("/Volumes/Whirlkit/Whirlkit.app", true)]
    [InlineData("/private/var/folders/x/AppTranslocation/A1/d/Whirlkit.app", true)]
    [InlineData("/Applications/Whirlkit.app", false)]
    public void Knows_when_it_was_not_moved_to_Applications(string app, bool temporary) => Assert.Equal(temporary, AtLogin.IsTemporary(app));
}
