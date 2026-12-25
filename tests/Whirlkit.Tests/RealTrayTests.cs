using System.Runtime.InteropServices;
using Whirlkit.Ui;

namespace Whirlkit.Tests;

/// <summary>Puts an icon near the clock and opens its menu for a moment, so it only runs with -explicit only.</summary>
public sealed class RealTrayTests
{
    [Fact(Explicit = true)]
    public async Task The_icon_appears_reacts_and_goes_away()
    {
        const int callback = 0x8001, selected = 0x400, contextMenu = 0x7B, iconId = 1 << 16;
        var (shown, clicks, opened, closed, back) = await UiThread.RunAsync(async () =>
        {
            var clicks = 0;
            var icon = new TrayIcon(() => clicks++, () => { }, () => { }, () => { }, () => false, () => { }, () => { }) { Shortcut = "Ctrl+Alt+W" };
            await Task.Delay(300);
            var shown = icon.IsShown;
            SendMessage(icon.Window, callback, 0, iconId | selected);

            // The menu waits inside this call until something is picked, so look at it from another thread.
            var watch = Task.Run(async () =>
            {
                for (var waited = 0; waited < 3000; waited += 50)
                {
                    await Task.Delay(50);
                    var menu = FindWindow("#32768", null);
                    if (menu == 0 || !IsWindowVisible(menu)) continue;
                    await Task.Delay(200);
                    const int cancelMode = 0x1F;
                    PostMessage(icon.Window, cancelMode, 0, 0);
                    return true;
                }

                return false;
            });
            SendMessage(icon.Window, callback, 500 << 16 | 500, iconId | contextMenu);
            var opened = await watch;

            // What Windows sends when File Explorer was restarted.
            SendMessage(icon.Window, (int)RegisterWindowMessage("TaskbarCreated"), 0, 0);
            var back = icon.IsShown;
            icon.Dispose();
            return (shown, clicks, opened, !icon.IsShown, back);
        });
        Assert.Equal((true, 1, true, true, true), (shown, clicks, opened, closed, back));
    }

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint window, int message, nint first, nint second);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(nint window, int message, nint first, nint second);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindow(string type, string? title);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);
}
