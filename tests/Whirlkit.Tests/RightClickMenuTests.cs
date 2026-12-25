using Microsoft.Win32;
using Whirlkit.Shell;

namespace Whirlkit.Tests;

/// <summary>Uses a registry key of its own, so the real menu does not change.</summary>
public sealed class RightClickMenuTests : IDisposable
{
    private readonly string _root = $@"Software\WhirlkitTest-{Guid.NewGuid():N}";

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_root, throwOnMissingSubKey: false);

    private RightClickMenu Menu(string program = @"C:\My apps\Whirlkit.exe") => new(program, classes: _root);

    private string? Value(string key, string? name = null)
    {
        using var opened = Registry.CurrentUser.OpenSubKey($@"{_root}\{key}");
        return opened?.GetValue(name) as string;
    }

    [Fact]
    public void It_is_added_the_first_time_for_files_folders_and_empty_places()
    {
        Menu().SetUp(firstTime: true);
        Assert.True(Menu().Enabled);
        Assert.Equal(RightClickMenu.Handler, Value(@"AllFilesystemObjects\shell\Whirlkit\command", "DelegateExecute"));
        Assert.Equal("\"C:\\My apps\\Whirlkit.exe\"", Value($@"CLSID\{RightClickMenu.Handler}\LocalServer32"));
        Assert.Equal("\"C:\\My apps\\Whirlkit.exe\" --folder \"%V\\.\"", Value(@"Directory\Background\shell\Whirlkit\command"));
    }

    [Fact]
    public void Turning_it_off_leaves_nothing_behind_and_it_stays_off()
    {
        var menu = Menu();
        menu.SetUp(firstTime: true);
        menu.Enabled = false;
        menu.SetUp(firstTime: false);
        Assert.False(menu.Enabled);
        Assert.Null(Value($@"CLSID\{RightClickMenu.Handler}\LocalServer32"));
        Assert.Null(Value(@"Directory\Background\shell\Whirlkit\command"));
    }

    [Fact]
    public void It_follows_the_program_to_another_folder()
    {
        Menu(@"C:\old\Whirlkit.exe").SetUp(firstTime: true);
        Menu(@"D:\new\Whirlkit.exe").SetUp(firstTime: false);
        Assert.Equal("\"D:\\new\\Whirlkit.exe\"", Value($@"CLSID\{RightClickMenu.Handler}\LocalServer32"));
    }

    [Theory]
    [InlineData(@"D:\", @"D:\")]
    [InlineData(@"C:\My photos", @"C:\My photos")]
    public void The_clicked_folder_arrives_whole(string folder, string read) =>
        // What Windows puts in for %V, and what Whirlkit makes of it.
        Assert.Equal(read, Path.GetFullPath($@"{folder}\."));
}
