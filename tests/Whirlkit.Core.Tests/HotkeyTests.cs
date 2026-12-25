
namespace Whirlkit.Core.Tests;

public sealed class HotkeyTests
{
    [Theory]
    [InlineData("Ctrl+Alt+W", 3u, 0x57u, "Ctrl+Alt+W")]
    [InlineData("alt + ctrl + space", 3u, 0x20u, "Ctrl+Alt+Space")]
    [InlineData("Win+Shift+F9", 12u, 0x78u, "Shift+Win+F9")]
    public void Reads_shortcuts(string text, uint modifiers, uint key, string normal) =>
        Assert.Equal(new Hotkey(modifiers, key, normal), Hotkey.Parse(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("W")]
    [InlineData("Shift+W")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+W+Q")]
    [InlineData("Ctrl+F99")]
    [InlineData("Ctrl++")]
    public void Refuses_what_would_not_work(string? text) => Assert.Null(Hotkey.Parse(text));
}
