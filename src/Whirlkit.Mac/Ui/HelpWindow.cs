using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Whirlkit.Core;

namespace Whirlkit.Ui;

/// <summary>Says what every tool on the wheel is for.</summary>
internal sealed class HelpWindow : AppWindow
{
    public HelpWindow(string shortcut) : base("Whirlkit help", 640)
    {
        var page = Column(
            Heading("How it works"),
            Body($"1.  Select files in Finder.\n2.  Press {shortcut}. The wheel opens around your mouse.\n3.  Click what you want."),
            Note("You can also right-click the files and pick Whirlkit under Quick Actions or Services, or drop files on the Whirlkit icon."),
            Note("Compress, Reduce, Convert and ZIP · PDF make a new file and leave yours as it was. If you do not like a result, press Undo in the message that follows."));
        page.Margin = new Thickness(28, 6, 28, 26);
        foreach (var topic in HelpText.Topics) page.Children.Add(Topic(topic));

        var about = About();
        about.Margin = new Thickness(0, 26, 0, 0);
        about.Children.Add(Note("Comes with FFmpeg and yt-dlp (GPL, version 3) and QuickJS (MIT), which are programs by others. Their source is at github.com/FFmpeg/FFmpeg, github.com/yt-dlp/yt-dlp and github.com/quickjs-ng/quickjs."));
        page.Children.Add(about);
        Page = new ScrollViewer { Content = page, MaxHeight = Math.Min(640, RoomForPage) };
    }

    /// <summary>Who made this. Also shown at the bottom of the settings.</summary>
    public static StackPanel About()
    {
        var version = typeof(App).Assembly.GetName().Version!;
        return Column(
            new TextBlock { Text = "Developed by Kansha M", FontWeight = FontWeight.SemiBold, Foreground = Paint.Text },
            Note($"Whirlkit {version.Major}.{version.Minor}.{version.Build} for Mac. Free and open source, under the MIT licence."));
    }

    private static Border Topic(HelpTopic topic)
    {
        var title = Row(
            new IconView(Icons.Of(topic.Icon), 22) { Margin = new Thickness(0, 0, 10, 0) },
            new TextBlock { Text = topic.Label, FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Paint.Text, VerticalAlignment = VerticalAlignment.Center });
        title.Margin = new Thickness(0, 0, 0, 6);
        var words = Column(title, Body(topic.Does), Note(topic.When));

        if (topic.Options.Count > 0)
        {
            var options = new Grid { Margin = new Thickness(0, 10, 0, 0), ColumnDefinitions = new ColumnDefinitions("112,*") };
            for (var row = 0; row < topic.Options.Count; row++)
            {
                options.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                Add(topic.Options[row].Label, Paint.Text, FontWeight.SemiBold, row, 0);
                Add(topic.Options[row].Use, Paint.TextSoft, FontWeight.Normal, row, 1);
            }

            words.Children.Add(options);

            void Add(string text, IBrush colour, FontWeight weight, int row, int column)
            {
                var block = new TextBlock { Text = text, Foreground = colour, FontWeight = weight, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 8, 3) };
                Grid.SetRow(block, row);
                Grid.SetColumn(block, column);
                options.Children.Add(block);
            }
        }

        return new Border { Background = Paint.BladeOff, CornerRadius = new CornerRadius(10), Padding = new Thickness(18, 14, 18, 15), Margin = new Thickness(0, 12, 0, 0), Child = words };
    }

    private static TextBlock Body(string text) => new() { Text = text, Foreground = Paint.Text, TextWrapping = TextWrapping.Wrap, LineHeight = 21 };
}
