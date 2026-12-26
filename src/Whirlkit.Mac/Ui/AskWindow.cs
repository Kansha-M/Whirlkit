using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Whirlkit.Ui;

/// <summary>A yes or no question on top of another window. Closing it means no.</summary>
internal sealed class AskWindow : AppWindow
{
    private AskWindow(string question, string yes, string no) : base("Whirlkit", 380)
    {
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        // Enter must take the harmless answer.
        var stay = Button(no, () => Close(false), primary: true);
        var row = Row(stay, Button(yes, () => Close(true)));
        row.Margin = new Thickness(0, 18, 0, 0);
        row.HorizontalAlignment = HorizontalAlignment.Left;
        Page = new Border { Padding = new Thickness(24, 20, 24, 22), Child = Column(new TextBlock { Text = question, TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = 15 }, row) };
    }

    public static Task<bool> ShowAsync(Window over, string question, string yes, string no) => new AskWindow(question, yes, no).ShowDialog<bool>(over);
}
