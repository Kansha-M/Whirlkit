using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Whirlkit.Shell;

namespace Whirlkit.Tests;

/// <summary>
/// Shows a small window for a moment and presses Ctrl+V in it, so it only runs when asked for:
/// Whirlkit.Tests.exe -explicit only
/// The window notes the key press but does not paste, so the user's clipboard stays out of it.
/// </summary>
public sealed class RealPasteTests
{
    [Fact(Explicit = true)]
    public async Task Goes_back_to_the_window_and_presses_ctrl_v_in_the_box_that_had_the_cursor()
    {
        var (sent, pressed, gone) = await UiThread.RunAsync(async () =>
        {
            var pressed = new List<string>();
            var first = new TextBox();
            var second = new TextBox();
            foreach (var (box, name) in new[] { (first, "first"), (second, "second") })
                box.PreviewKeyDown += (_, e) =>
                {
                    e.Handled = true;
                    if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control) pressed.Add(name);
                };
            var target = new Window { Title = "Whirlkit paste test", Width = 320, Height = 140, Topmost = true, Content = new StackPanel { Children = { first, second } } };
            target.Show();
            var handle = new WindowInteropHelper(target).Handle;
            Native.BringToFront(handle);
            second.Focus();
            await Task.Delay(200);

            var other = new Window { Title = "In between", Width = 200, Height = 100 };
            other.Show();
            Native.BringToFront(new WindowInteropHelper(other).Handle);
            await Task.Delay(200);
            other.Close();

            var sent = await Paster.PasteIntoAsync(handle);
            await Task.Delay(300);
            target.Close();
            return (sent, pressed, gone: await Paster.PasteIntoAsync(handle));
        });
        Assert.True(sent);
        Assert.Equal(["second"], pressed);
        Assert.False(gone);
    }
}
