using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Whirlkit.Core;
using Whirlkit.Shell;
using Whirlkit.Wheel;

namespace Whirlkit.Ui;

/// <summary>Every change takes effect at once; there is nothing to save.</summary>
internal sealed class SettingsWindow : AppWindow
{
    /// <summary>What the window needs from the app.</summary>
    /// <param name="Shortcut">The one in use, which can differ from the saved one if another program has that.</param>
    /// <param name="TryHotkey">Starts using a shortcut. Returns false if another program has it.</param>
    /// <param name="CheckUpdates">Looks for a new version now and returns what to tell the user.</param>
    public sealed record Host(Func<Settings> Current, Action<Settings> Change, Func<string> Shortcut, Func<Hotkey, bool> TryHotkey, bool CanUpdate, Func<Task<string>> CheckUpdates);

    private readonly Host _host;

    public SettingsWindow(Host host) : base("Whirlkit settings", 760)
    {
        _host = host;
        Build();
    }

    private Settings Now => _host.Current();

    private void Change(Settings settings, bool redraw = false)
    {
        _host.Change(settings);
        if (!redraw) return;
        Refresh();
        Build();
    }

    private void Build()
    {
        var preview = new ContentControl { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 24, 0, 0) };
        void ShowPreview()
        {
            var state = new WheelState(WheelMenu.Build(new Selection(@"C:\", ["photo.jpg"], []), DateTime.Today));
            state.PointAt(new WheelHit(WheelZone.Slice, 1));
            var scale = 0.5 * Now.WheelScale;
            preview.Content = new WheelView(state, new HubText("photo.jpg", "")) { IsHitTestVisible = false, LayoutTransform = new ScaleTransform(scale, scale) };
        }

        ShowPreview();
        var left = Column(
            Look(ShowPreview), Shortcut(), Convert(), Extras());
        left.Width = 380;
        left.Margin = new Thickness(24, 4, 0, 24);
        // A fixed height, so the text below does not move while the wheel size changes.
        var right = Column(new Border { Height = 390, Child = preview }, Video(), Updates());
        right.Margin = new Thickness(8, 0, 24, 24);
        var grid = new Grid { ColumnDefinitions = { new() { Width = GridLength.Auto }, new() } };
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        Page = grid;
    }

    private StackPanel Look(Action showPreview)
    {
        var surfaces = Row();
        foreach (var surface in Enum.GetValues<Surface>())
        {
            var pick = new RadioButton { Content = surface.ToString(), GroupName = "surface", IsChecked = Now.Surface == surface, MinWidth = 0, Margin = new Thickness(0, 0, 22, 0) };
            pick.Checked += (_, _) => Change(Now with { Surface = surface }, redraw: true);
            surfaces.Children.Add(pick);
        }

        var accents = Row();
        foreach (var hex in Theme.Accents)
        {
            var chosen = hex.Equals(Now.Accent, StringComparison.OrdinalIgnoreCase);
            var colour = new SolidColorBrush(Theme.TryParse(hex)!.Value);
            var pick = new Button
            {
                Width = 32, Height = 32, Margin = new Thickness(0, 0, 8, 0), ToolTip = hex, Cursor = Cursors.Hand,
                Template = Swatch(colour, chosen ? Theme.Text : Brushes.Transparent),
            };
            pick.Click += (_, _) => Change(Now with { Accent = hex }, redraw: true);
            accents.Children.Add(pick);
        }

        var custom = new TextBox { Text = Now.Accent, Width = 96, ToolTip = "Any colour, as #RRGGBB" };
        custom.LostKeyboardFocus += (_, _) => Apply();
        custom.KeyDown += (_, e) => { if (e.Key == Key.Enter) Apply(); };
        accents.Children.Add(custom);
        void Apply()
        {
            if (custom.Text.Trim().Equals(Now.Accent, StringComparison.OrdinalIgnoreCase)) return;
            if (Theme.TryParse(custom.Text) is { } colour) Change(Now with { Accent = $"#{colour.R:X2}{colour.G:X2}{colour.B:X2}" }, redraw: true);
            else custom.Text = Now.Accent;
        }

        var size = new Slider { Minimum = 70, Maximum = 130, TickFrequency = 10, IsSnapToTickEnabled = true, Value = Now.WheelSize, Width = 240, HorizontalAlignment = HorizontalAlignment.Left };
        size.ValueChanged += (_, _) =>
        {
            Change(Now with { WheelSize = (int)size.Value });
            showPreview();
        };

        return Column(
            WithHelp(Heading("Look"), "Look", "How the wheel and these windows look. The small wheel on the right shows every change."),
            Field("Background", surfaces), Field("Highlight colour", accents), Field("Wheel size", size));
    }

    private StackPanel Shortcut()
    {
        var note = Note("Click the box and press the keys you want.");
        var box = new TextBox { Text = _host.Shortcut(), IsReadOnly = true, Width = 200, HorizontalAlignment = HorizontalAlignment.Left };
        box.PreviewKeyDown += (_, e) =>
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key is Key.Tab or Key.Escape) return;
            e.Handled = true;
            if (Read(key) is not { } hotkey) return;
            if (hotkey.Text == _host.Shortcut()) return;
            if (_host.TryHotkey(hotkey))
            {
                box.Text = hotkey.Text;
                Change(Now with { Hotkey = hotkey.Text });
                note.Text = $"From now on, press {hotkey.Text}.";
            }
            else
            {
                note.Text = $"Another program already uses {hotkey.Text}. Try a different one.";
            }
        };
        return Column(WithHelp(Heading("Shortcut"), "Shortcut",
            "The keys that open the wheel, from any program. Change them if another program uses the same keys."), box, note);

        static Hotkey? Read(Key key)
        {
            var held = Keyboard.Modifiers;
            var name = key switch
            {
                >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
                Key.Space => "Space",
                _ => key.ToString(),
            };
            var parts = new[]
            {
                held.HasFlag(ModifierKeys.Control) ? "Ctrl" : null, held.HasFlag(ModifierKeys.Alt) ? "Alt" : null,
                held.HasFlag(ModifierKeys.Shift) ? "Shift" : null, held.HasFlag(ModifierKeys.Windows) ? "Win" : null, name,
            };
            return Hotkey.Parse(string.Join('+', parts.OfType<string>()));
        }
    }

    private StackPanel Convert()
    {
        var qualities = Row();
        foreach (var (quality, label) in new[] { (ConvertQuality.High, "High"), (ConvertQuality.Medium, "Medium"), (ConvertQuality.Low, "Low") })
        {
            var pick = new RadioButton { Content = label, GroupName = "quality", IsChecked = Now.ConvertQuality == quality, MinWidth = 0, Margin = new Thickness(0, 0, 22, 0) };
            pick.Checked += (_, _) => Change(Now with { ConvertQuality = quality });
            qualities.Children.Add(pick);
        }

        return Column(WithHelp(Heading("Quality when converting"), "Quality",
            "For Convert on the wheel, when making JPG, WebP, MP4 or WebM. High keeps the most detail. Low makes the smallest files, but they can look rough."), qualities);
    }

    private StackPanel Extras()
    {
        var history = new CheckBox { Content = "Remember what I copy, until Whirlkit closes", IsChecked = Now.ClipboardHistory };
        history.Click += (_, _) => Change(Now with { ClipboardHistory = history.IsChecked == true });
        var start = new CheckBox { Content = "Start with Windows", IsChecked = StartWithWindows.Entry.Enabled };
        start.Click += (_, _) => StartWithWindows.Entry.Enabled = start.IsChecked == true;
        var menu = new CheckBox { Content = "Show in the right-click menu", IsChecked = RightClickMenu.Entry.Enabled };
        menu.Click += (_, _) => RightClickMenu.Entry.Enabled = menu.IsChecked == true;
        return Column(
            Heading("Also"),
            WithHelp(history, "Remember what I copy",
                "Keeps the text, pictures and files you copy, so Clipboard on the wheel can paste them again. They stay on this PC, in memory only. Turning this off forgets them all at once."),
            WithHelp(start, "Start with Windows",
                "Opens Whirlkit by itself when you turn on the PC, so the shortcut always works. You only see its small icon near the clock."),
            WithHelp(menu, "Show in the right-click menu",
                "Adds Whirlkit to the menu you get when you right-click a file, a folder or an empty place. In Windows 11 it is under \"Show more options\"."));
    }

    private StackPanel Video() => Column(
        WithHelp(Heading("Video tools"), "Video tools",
            "yt-dlp finds and downloads videos, FFmpeg converts them, and QuickJS helps with sites such as YouTube. They are free programs by others, and their licences are in the help. Before a download, Whirlkit gets a newer yt-dlp if there is one, because sites change."),
        Note("yt-dlp, FFmpeg and QuickJS are built in. Converting works without internet."));

    private StackPanel Updates()
    {
        var heading = WithHelp(Heading("Whirlkit"), "Updates",
            "Looks on GitHub for a newer Whirlkit and offers to install it. Nothing about you or your files is sent.");
        // Until Whirlkit has a home on GitHub there is nothing to look for, so there is nothing to explain.
        if (!_host.CanUpdate) return Column(Heading("Whirlkit"), HelpWindow.About());

        var note = Note("");
        var automatic = new CheckBox { Content = "Look for updates once a day", IsChecked = Now.CheckForUpdates, Margin = new Thickness(0, 10, 0, 0) };
        automatic.Click += (_, _) => Change(Now with { CheckForUpdates = automatic.IsChecked == true });
        Button check = null!;
        check = Button("Look now", async () =>
        {
            check.IsEnabled = false;
            note.Text = "Looking…";
            note.Text = await _host.CheckUpdates();
            check.IsEnabled = true;
        });
        check.HorizontalAlignment = HorizontalAlignment.Left;
        check.Margin = new Thickness(0, 8, 0, 0);
        return Column(heading, HelpWindow.About(), automatic, check, note);
    }

    private static ControlTemplate Swatch(Brush colour, Brush ring)
    {
        var dot = new FrameworkElementFactory(typeof(Border));
        dot.SetValue(Border.BackgroundProperty, colour);
        dot.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        dot.SetValue(MarginProperty, new Thickness(2));
        var outline = new FrameworkElementFactory(typeof(Border));
        outline.SetValue(Border.BorderBrushProperty, ring);
        outline.SetValue(Border.BorderThicknessProperty, new Thickness(2));
        outline.SetValue(Border.CornerRadiusProperty, new CornerRadius(16));
        outline.AppendChild(dot);
        return new ControlTemplate(typeof(Button)) { VisualTree = outline };
    }
}
