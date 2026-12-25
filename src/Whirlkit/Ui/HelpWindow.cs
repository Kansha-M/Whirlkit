using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Whirlkit.Core;
using Whirlkit.Wheel;

namespace Whirlkit.Ui;

/// <summary>Says what every tool on the wheel is for.</summary>
internal sealed class HelpWindow : AppWindow
{
    public HelpWindow(string shortcut) : base("Whirlkit help", 640)
    {
        var page = Column(
            Heading("How it works"),
            Body($"1.  Select files in File Explorer.\n2.  Press {shortcut}. The wheel opens around your mouse.\n3.  Click what you want."),
            Note("You can also right-click the files and pick Whirlkit. In Windows 11 it is under \"Show more options\"."),
            Note("Compress, Reduce, Convert and ZIP · PDF make a new file and leave yours as it was. If you do not like a result, press Undo in the message that follows."));
        page.Margin = new Thickness(28, 6, 28, 26);
        foreach (var topic in HelpText.Topics) page.Children.Add(Topic(topic));

        var about = About();
        about.Margin = new Thickness(0, 26, 0, 0);
        about.Children.Add(Note("Comes with FFmpeg and yt-dlp (GPL, version 3) and QuickJS (MIT), which are programs by others. Their source is at github.com/FFmpeg/FFmpeg, github.com/yt-dlp/yt-dlp and github.com/quickjs-ng/quickjs."));
        page.Children.Add(about);
        Page = Scrolling.Calm(new ScrollViewer { Content = page, MaxHeight = Math.Min(700, SystemParameters.WorkArea.Height - 130), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
    }

    /// <summary>Who made this. Also shown at the bottom of the settings.</summary>
    public static StackPanel About()
    {
        var version = typeof(App).Assembly.GetName().Version!;
        return Column(
            new TextBlock { Text = "Developed by Kansha M", FontWeight = FontWeights.SemiBold, Foreground = Theme.Text },
            Note($"Whirlkit {version.Major}.{version.Minor}.{version.Build}. Free and open source, under the MIT licence."));
    }

    private static Border Topic(HelpTopic topic)
    {
        var title = Row(new WheelIconView(topic.Icon), new TextBlock { Text = topic.Label, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Theme.Text, VerticalAlignment = VerticalAlignment.Center });
        title.Margin = new Thickness(0, 0, 0, 6);
        var words = Column(title, Body(topic.Does), Note(topic.When));

        if (topic.Options.Count > 0)
        {
            var options = new Grid { Margin = new Thickness(0, 10, 0, 0), ColumnDefinitions = { new() { Width = new GridLength(112) }, new() } };
            for (var row = 0; row < topic.Options.Count; row++)
            {
                options.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Add(topic.Options[row].Label, Theme.Text, FontWeights.SemiBold, row, 0);
                Add(topic.Options[row].Use, Theme.TextSoft, FontWeights.Normal, row, 1);
            }

            words.Children.Add(options);

            void Add(string text, Brush colour, FontWeight weight, int row, int column)
            {
                var block = new TextBlock { Text = text, Foreground = colour, FontWeight = weight, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 8, 3) };
                Grid.SetRow(block, row);
                Grid.SetColumn(block, column);
                options.Children.Add(block);
            }
        }

        return new Border { Background = Theme.BladeOff, CornerRadius = new CornerRadius(10), Padding = new Thickness(18, 14, 18, 15), Margin = new Thickness(0, 12, 0, 0), Child = words };
    }

    private static TextBlock Body(string text) => new() { Text = text, Foreground = Theme.Text, TextWrapping = TextWrapping.Wrap, LineHeight = 21 };

    /// <summary>The same icon as on the wheel.</summary>
    private sealed class WheelIconView : FrameworkElement
    {
        private readonly WheelIcon _icon;

        public WheelIconView(WheelIcon icon)
        {
            _icon = icon;
            Width = Height = 26;
            Margin = new Thickness(-2, 0, 10, 0);
        }

        protected override void OnRender(DrawingContext dc) => WheelView.DrawIcon(dc, this, _icon, 13, 13, Theme.Text);
    }
}
