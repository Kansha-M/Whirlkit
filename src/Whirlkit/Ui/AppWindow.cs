using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Whirlkit.Ui;

/// <summary>The common look of Whirlkit's ordinary windows, and small helpers to fill them.</summary>
internal abstract class AppWindow : Window
{
    private readonly ContentControl _page = new() { Focusable = false };
    private readonly ContentControl _top = new() { Focusable = false };
    private Action? _back;

    protected AppWindow(string title, double width)
    {
        Title = title;
        Width = width;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Whirlkit;component/Assets/whirlkit.ico"));
        ThemeMode = Theme.IsLight ? ThemeMode.Light : ThemeMode.Dark;
        Refresh();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape) OnEscape();
        };
        DockPanel.SetDock(_top, Dock.Top);
        Content = new DockPanel { Children = { _top, _page } };
    }

    protected virtual void OnEscape() => Close();

    /// <summary>Everything below the Back button.</summary>
    protected UIElement Page
    {
        set => _page.Content = value;
    }

    /// <summary>Where the user came from. Shows a Back button when set.</summary>
    public Action? Back
    {
        set
        {
            _back = value;
            ShowBack();
        }
    }

    private void ShowBack()
    {
        if (_back is not { } back)
        {
            _top.Content = null;
            return;
        }

        var label = Row(
            new TextBlock { Text = "\uE72B", FontFamily = Theme.IconFont, FontSize = 12, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center },
            new TextBlock { Text = "Back", VerticalAlignment = VerticalAlignment.Center });
        var button = Button("", () =>
        {
            Close();
            // A window may ask first, and stay.
            if (!IsVisible) back();
        });
        button.Content = label;
        button.MinWidth = 0;
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.Margin = new Thickness(20, 14, 0, 0);
        AutomationProperties.SetName(button, "Back to the wheel");
        _top.Content = button;
    }

    /// <summary>Shows the window in front, even though Whirlkit normally has no window at all.</summary>
    public void Present()
    {
        Show();
        Shell.Native.BringToFront(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        Activate();
    }

    /// <summary>Takes over colours that changed while the window is open.</summary>
    protected void Refresh()
    {
        ThemeMode = Theme.IsLight ? ThemeMode.Light : ThemeMode.Dark;
        Background = Theme.Plate;
        Foreground = Theme.Text;
        FontFamily = Theme.Font;
        FontSize = 14;

        UseOwnAccent();
        ShowBack();
        Shell.Native.ColourTitleBar(new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle(), ((SolidColorBrush)Theme.Plate).Color);
    }

    /// <summary>
    /// The Windows look paints ticks, sliders and so on in the system's highlight colour. This finds
    /// everything in that colour and puts Whirlkit's own over it.
    /// </summary>
    private void UseOwnAccent()
    {
        Resources.Clear();
        var system = new HashSet<Color>
        {
            SystemColors.AccentColor, SystemColors.AccentColorLight1, SystemColors.AccentColorLight2, SystemColors.AccentColorLight3,
            SystemColors.AccentColorDark1, SystemColors.AccentColorDark2, SystemColors.AccentColorDark3,
        };

        foreach (var look in Resources.MergedDictionaries.ToList())
        {
            foreach (var key in look.Keys)
            {
                var replace = look[key] switch
                {
                    SolidColorBrush brush => system.Contains(brush.Color),
                    GradientBrush gradient => gradient.GradientStops.Any(stop => system.Contains(stop.Color)),
                    _ => false,
                };
                if (replace) Resources[key] = Theme.Accent;
                else if (key is string name && look[key] is Brush && (name.StartsWith("TextOnAccentFillColor", StringComparison.Ordinal)
                    || name.Contains("CheckGlyph", StringComparison.Ordinal))) Resources[key] = Theme.OnAccent;
            }
        }
    }

    protected static StackPanel Column(params UIElement[] children) => Fill(new StackPanel(), children);

    protected static StackPanel Row(params UIElement[] children) => Fill(new StackPanel { Orientation = Orientation.Horizontal }, children);

    protected static TextBlock Heading(string text) => new()
    {
        Text = text, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Theme.Text, Margin = new Thickness(0, 18, 0, 8),
    };

    protected static TextBlock Note(string text) => new()
    {
        Text = text, FontSize = 12.5, Foreground = Theme.TextSoft, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0),
    };

    /// <summary>Puts a small "?" behind something. Pointing at it, clicking it or reaching it with Tab explains the thing.</summary>
    protected StackPanel WithHelp(FrameworkElement thing, string name, string help)
    {
        var bubble = new ToolTip
        {
            Content = new TextBlock { Text = help, TextWrapping = TextWrapping.Wrap, MaxWidth = 300, FontSize = 13, Foreground = Theme.Text },
            Background = Theme.Blade, BorderBrush = Theme.TextOff, Padding = new Thickness(12, 9, 12, 10), Placement = PlacementMode.Right,
        };
        var ring = new FrameworkElementFactory(typeof(Border));
        ring.SetValue(Border.BorderBrushProperty, Theme.TextSoft);
        ring.SetValue(Border.BorderThicknessProperty, new Thickness(1.2));
        ring.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        ring.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
        var mark = new FrameworkElementFactory(typeof(TextBlock));
        mark.SetValue(TextBlock.TextProperty, "?");
        mark.SetValue(TextBlock.FontSizeProperty, 11.5);
        mark.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        mark.SetValue(TextBlock.ForegroundProperty, Theme.TextSoft);
        mark.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        mark.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        ring.AppendChild(mark);

        var button = new Button
        {
            Width = 18, Height = 18, MinWidth = 0, MinHeight = 0, Margin = new Thickness(8, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            Cursor = System.Windows.Input.Cursors.Help, ToolTip = bubble, Template = new ControlTemplate(typeof(Button)) { VisualTree = ring },
        };
        bubble.PlacementTarget = button;
        ToolTipService.SetInitialShowDelay(button, 100);
        ToolTipService.SetShowDuration(button, 60_000);
        AutomationProperties.SetName(button, $"About {name}");
        AutomationProperties.SetHelpText(button, help);
        button.Click += (_, _) => bubble.IsOpen = true;
        button.GotKeyboardFocus += (_, _) => bubble.IsOpen = true;
        button.LostKeyboardFocus += (_, _) => bubble.IsOpen = false;
        button.MouseLeave += (_, _) => bubble.IsOpen = false;
        // It is a small window of its own, and would stay on the screen when this one closes.
        button.Unloaded += (_, _) => bubble.IsOpen = false;
        Closing += (_, _) => bubble.IsOpen = false;

        // The gap around a heading belongs around the whole row, or the "?" would sit too high.
        var row = Row(thing, button);
        row.Margin = thing.Margin;
        thing.Margin = default;
        return row;
    }

    protected static FrameworkElement Field(string label, FrameworkElement input)
    {
        var caption = new Label { Content = label, Target = input, Padding = new Thickness(0, 0, 0, 4), Foreground = Theme.Text };
        var column = Column(caption, input);
        column.Margin = new Thickness(0, 0, 0, 12);
        return column;
    }

    protected static Button Button(string text, Action click, bool primary = false)
    {
        var button = new Button { Content = text, MinWidth = 84, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(14, 6, 14, 7) };
        if (primary)
        {
            button.IsDefault = true;
            button.Background = Theme.Accent;
            button.Foreground = Theme.OnAccent;
            button.FontWeight = FontWeights.SemiBold;
        }

        button.Click += (_, _) => click();
        return button;
    }

    private static StackPanel Fill(StackPanel panel, UIElement[] children)
    {
        foreach (var child in children) panel.Children.Add(child);
        return panel;
    }
}
