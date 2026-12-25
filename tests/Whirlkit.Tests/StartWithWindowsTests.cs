using Microsoft.Win32;
using Whirlkit.Shell;

namespace Whirlkit.Tests;

/// <summary>Uses a registry key of its own, never the one Windows starts programs from.</summary>
public sealed class StartWithWindowsTests : IDisposable
{
    private readonly string _key = $@"Software\WhirlkitTest-{Guid.NewGuid():N}";

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);

    private string? Saved()
    {
        using var key = Registry.CurrentUser.OpenSubKey(_key);
        return key?.GetValue("Whirlkit") as string;
    }

    [Fact]
    public void It_is_on_from_the_first_start()
    {
        new StartWithWindows(@"C:\My apps\Whirlkit.exe", _key).SetUp(firstTime: true);
        Assert.Equal("\"C:\\My apps\\Whirlkit.exe\"", Saved());
    }

    [Fact]
    public void Once_turned_off_it_stays_off()
    {
        var entry = new StartWithWindows(@"C:\Whirlkit.exe", _key);
        entry.SetUp(firstTime: true);
        entry.Enabled = false;
        entry.SetUp(firstTime: false);
        Assert.False(entry.Enabled);
        Assert.Null(Saved());
    }

    [Fact]
    public void It_follows_the_program_to_another_folder()
    {
        new StartWithWindows(@"C:\old\Whirlkit.exe", _key).SetUp(firstTime: true);
        new StartWithWindows(@"D:\new\Whirlkit.exe", _key).SetUp(firstTime: false);
        Assert.Equal("\"D:\\new\\Whirlkit.exe\"", Saved());
    }
}
