using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Whirlkit.Core;
using Whirlkit.Shell;
using Whirlkit.Wheel;

namespace Whirlkit.Ui;

/// <summary>Every change takes effect at once; there is nothing to save.</summary>
internal sealed class SettingsWindow : AppWindow
{
    /// <summary>What the window needs from the app.</summary>
    /// <param name="Shortcut">The one in use, which can differ from the saved one.</param>
    /// <param name="TryHotkey">Starts using a shortcut. Returns false if it cannot be had.</param>
    /// <param name="CheckUpdates">Looks for a new version now and returns what to tell the user.</param>
    /// <param name="Login">Null when Whirlkit cannot open at login from where it is.</param>
    public sealed record Host(Func<Settings> Current, Action<Settings> Change, Func<string> Shortcut, Func<Hotkey, bool> TryHotkey, bool CanUpdate, Func<Task<string>> CheckUpdates,
        AtLogin? Login, IReadOnlyList<Permission> Permissions);

    private readonly Host _host;

    public SettingsWindow(Host host) : base("Whirlkit settings", 760)
    {
        _host = host;
        Build();
        // The user may have said yes in the Mac's settings meanwhile.
        Activated += (_, _) => _permissions?.Invoke();
    }

    private Action? _permissions;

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
            var state = new WheelState(WheelMenu.Build(new Selection("/", ["photo.jpg"], []), DateTime.Today));
            state.PointAt(new WheelHit(WheelZone.Slice, 1));
            var scale = 0.5 * Now.WheelScale;
            preview.Content = new LayoutTransformControl { LayoutTransform = new ScaleTransform(scale, scale), IsHitTestVisible = false, Child = new WheelView(state, new HubText("photo.jpg", "")) };
        }

        ShowPreview();
        var left = Column(Look(ShowPreview), Shortcut(), Convert(), Extras());
        left.Width = 380;
        left.Margin = new Thickness(24, 4, 0, 24);
        // A fixed height, so the text below does not move while the wheel size changes.
        var right = Column(new Border { Height = 390, Child = preview }, Allowed(), Updates());
        right.Margin = new Thickness(8, 0, 24, 24);
        Grid.SetColumn(right, 1);
        Page = new ScrollViewer { MaxHeight = RoomForPage, Content = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { left, right } } };
    }

    private StackPanel Look(Action showPreview)
    {
        var surfaces = Row();
        foreach (var surface in Enum.GetValues<Surface>())
            surfaces.Children.Add(Pick(surface.ToString(), "surface", Now.Surface == surface, () => Change(Now with { Surface = surface }, redraw: true)));

        var accents = Row();
        foreach (var hex in Palette.Accents)
        {
            var chosen = hex.Equals(Now.Accent, StringComparison.OrdinalIgnoreCase);
            var dot = new Border { Margin = new Thickness(2), CornerRadius = new CornerRadius(12), Background = Paint.Solid(Color.Parse(hex)) };
            var pick = Bare(new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(2), BorderBrush = chosen ? Paint.Text : Brushes.Transparent, Child = dot },
                $"Colour {hex}", () => Change(Now with { Accent = hex }, redraw: true));
            pick.Margin = new Thickness(0, 0, 8, 0);
            accents.Children.Add(pick);
        }

        var custom = new TextBox { Text = Now.Accent, Width = 96 };
        ToolTip.SetTip(custom, "Any colour, as #RRGGBB");
        custom.LostFocus += (_, _) => Apply();
        custom.KeyDown += (_, e) => { if (e.Key == Key.Enter) Apply(); };
        accents.Children.Add(custom);
        void Apply()
        {
            if ((custom.Text ?? "").Trim().Equals(Now.Accent, StringComparison.OrdinalIgnoreCase)) return;
            if (Rgb.TryParse(custom.Text) is { } colour) Change(Now with { Accent = colour.ToString() }, redraw: true);
            else custom.Text = Now.Accent;
        }

        var size = new Slider { Minimum = 70, Maximum = 130, TickFrequency = 10, IsSnapToTickEnabled = true, Value = Now.WheelSize, Width = 240, HorizontalAlignment = HorizontalAlignment.Left };
        size.ValueChanged += (_, _) =>
        {
            if ((int)size.Value == Now.WheelSize) return;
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
        var box = new TextBox { Text = _host.Shortcut(), IsReadOnly = true, Width = 220, HorizontalAlignment = HorizontalAlignment.Left };
        box.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key is Key.Tab or Key.Escape) return;
            e.Handled = true;
            if (Read(e.Key, e.KeyModifiers) is not { } hotkey || hotkey.MacText == _host.Shortcut()) return;
            if (_host.TryHotkey(hotkey))
            {
                box.Text = hotkey.MacText;
                Change(Now with { Hotkey = hotkey.Text });
                note.Text = $"From now on, press {hotkey.MacText}.";
            }
            else
            {
                note.Text = $"{hotkey.MacText} cannot be used. Try a different one.";
            }
        }, RoutingStrategies.Tunnel);
        return Column(WithHelp(Heading("Shortcut"), "Shortcut",
            "The keys that open the wheel, from any program. Change them if another program uses the same keys."), box, note);
    }

    internal static Hotkey? Read(Key key, KeyModifiers held)
    {
        var name = key is >= Key.D0 and <= Key.D9 ? ((char)('0' + (key - Key.D0))).ToString() : key.ToString();
        var parts = new[]
        {
            held.HasFlag(KeyModifiers.Control) ? "Ctrl" : null, held.HasFlag(KeyModifiers.Alt) ? "Alt" : null,
            held.HasFlag(KeyModifiers.Shift) ? "Shift" : null, held.HasFlag(KeyModifiers.Meta) ? "Win" : null, name,
        };
        return Hotkey.Parse(string.Join('+', parts.OfType<string>()));
    }

    private StackPanel Convert()
    {
        var qualities = Row();
        foreach (var quality in Enum.GetValues<ConvertQuality>())
            qualities.Children.Add(Pick(quality.ToString(), "quality", Now.ConvertQuality == quality, () => Change(Now with { ConvertQuality = quality })));
        return Column(WithHelp(Heading("Quality when converting"), "Quality",
            "For Convert on the wheel, when making JPG, WebP, MP4 or WebM. High keeps the most detail. Low makes the smallest files, but they can look rough."), qualities);
    }

    private StackPanel Extras()
    {
        var history = Tick("Remember what I copy, until Whirlkit closes", Now.ClipboardHistory, on => Change(Now with { ClipboardHistory = on }));
        var login = Tick("Open when I log in", _host.Login?.Enabled == true, on => _host.Login!.Enabled = on);
        login.IsEnabled = _host.Login is not null;
        return Column(
            Heading("Also"),
            WithHelp(history, "Remember what I copy",
                "Keeps the text, pictures and files you copy, so Clipboard on the wheel can paste them again. They stay on this Mac, in memory only. Turning this off forgets them all at once."),
            WithHelp(login, "Open when I log in",
                "Opens Whirlkit by itself when you turn on the Mac, so the shortcut always works. You only see its small icon at the top of the screen. Whirlkit has to be in your Applications folder for this."));
    }

    /// <summary>What the Mac asks the user about, and what they said.</summary>
    private StackPanel Allowed()
    {
        var rows = Column();
        _permissions = () =>
        {
            rows.Children.Clear();
            foreach (var permission in _host.Permissions)
            {
                var given = permission.Given();
                var name = new TextBlock { Text = permission.Name, Foreground = Paint.Text, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
                Control state;
                if (given)
                {
                    state = new TextBlock { Text = "Allowed", Foreground = Paint.TextSoft, VerticalAlignment = VerticalAlignment.Center };
                }
                else
                {
                    var allow = Button("Allow…", permission.Ask);
                    allow.Margin = default;
                    allow.MinWidth = 0;
                    state = allow;
                }

                DockPanel.SetDock(state, Dock.Right);
                var row = new DockPanel { MinHeight = 32, Margin = new Thickness(0, 0, 0, 6), Children = { state, name } };
                ToolTip.SetTip(row, permission.Why);
                rows.Children.Add(row);
            }
        };
        _permissions();
        return Column(WithHelp(Heading("What the Mac lets Whirlkit do"), "Permissions",
            "A Mac asks you before a program may do these. Everything else in Whirlkit works without them. Point at a line to see what it is for."), rows);
    }

    private StackPanel Updates()
    {
        // Without a place to look there is nothing to explain.
        if (!_host.CanUpdate) return Column(Heading("Whirlkit"), HelpWindow.About());

        var heading = WithHelp(Heading("Whirlkit"), "Updates", "Looks on GitHub for a newer Whirlkit and tells you. Nothing about you or your files is sent.");
        var note = Note("");
        var automatic = Tick("Look for updates once a day", Now.CheckForUpdates, on => Change(Now with { CheckForUpdates = on }));
        automatic.Margin = new Thickness(0, 6, 0, 0);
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

    private static CheckBox Tick(string text, bool on, Action<bool> changed)
    {
        var box = new CheckBox { Content = text, IsChecked = on };
        box.IsCheckedChanged += (_, _) => changed(box.IsChecked == true);
        return box;
    }

    private static RadioButton Pick(string text, string group, bool on, Action picked)
    {
        var button = new RadioButton { Content = text, GroupName = group, IsChecked = on, MinWidth = 0, Margin = new Thickness(0, 0, 22, 0) };
        button.IsCheckedChanged += (_, _) => { if (button.IsChecked == true) picked(); };
        return button;
    }
}
