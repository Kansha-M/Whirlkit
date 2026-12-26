using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Whirlkit.Core;
using Whirlkit.Ui;

namespace Whirlkit.Tests;

/// <summary>Shows a bubble on the real screen for a moment, so it only runs with Whirlkit.Tests.exe -explicit only.</summary>
public sealed class RealHelpTests
{
    [Fact(Explicit = true)]
    public async Task Clicking_the_question_mark_explains_the_setting()
    {
        var (text, png, closed) = await UiThread.RunAsync(async () =>
        {
            Theme.Apply(Surface.Cream, Palette.Marigold);
            var window = new SettingsWindow(new SettingsWindow.Host(() => new Settings(), _ => { }, () => "Ctrl+Alt+W", _ => true, false, () => Task.FromResult("")));
            window.Show();
            await Task.Delay(300);
            var button = Buttons(window).Single(item => AutomationProperties.GetName(item) == "About Start with Windows");
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await Task.Delay(400);
            var bubble = (ToolTip)button.ToolTip;
            var shown = bubble.IsOpen ? ((TextBlock)bubble.Content).Text : "";
            var picture = Pictures.Draw((FrameworkElement)VisualTreeHelper.GetChild(bubble, 0), Theme.Plate);
            window.Close();
            await Task.Delay(100);
            return (shown, picture, !bubble.IsOpen);
        });
        Pictures.Check("help-bubble", png, atLeast: 2_000);
        Assert.StartsWith("Opens Whirlkit by itself", text);
        Assert.True(closed);
    }

    private static IEnumerable<Button> Buttons(DependencyObject root) =>
        Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root)).Select(index => VisualTreeHelper.GetChild(root, index))
            .SelectMany(child => child is Button button ? [button] : Buttons(child));
}
