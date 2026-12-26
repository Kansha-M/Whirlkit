using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Whirlkit.Shell;

namespace Whirlkit.Ui;

/// <summary>The common look of Whirlkit's ordinary windows, and small helpers to fill them.</summary>
internal abstract class AppWindow : Window
{
    private readonly ContentControl _page = new() { Focusable = false };
    private readonly ContentControl _top = new() { Focusable = false };
    private Action? _back;
    private bool _closed;

    protected AppWindow(string title, double width)
    {
        Title = title;
        Width = width;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = Paint.Font;
        FontSize = 14;
        Refresh();
        DockPanel.SetDock(_top, Dock.Top);
        Content = new DockPanel { Children = { _top, _page } };
        Closed += (_, _) => _closed = true;
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                OnEscape();
            }
            // Whirlkit has no menu bar to offer this.
            else if (e.Key == Key.W && e.KeyModifiers == KeyModifiers.Meta)
            {
                e.Handled = true;
                Close();
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    protected virtual void OnEscape() => Close();

    /// <summary>How high a page can be before it has to scroll, with room for the title and the Back button.</summary>
    protected double RoomForPage => (Screens.Primary?.WorkingArea.Height ?? 900) - 90;

    /// <summary>Everything below the Back button.</summary>
    protected Control Page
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

        var button = Button("", () =>
        {
            Closed += (_, _) => back();
            Close();
        });
        button.Content = Row(
            new IconView(Sign.Back, 14) { Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center },
            new TextBlock { Text = "Back", VerticalAlignment = VerticalAlignment.Center });
        button.MinWidth = 0;
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.Margin = new Thickness(20, 14, 0, 0);
        AutomationProperties.SetName(button, "Back to the wheel");
        _top.Content = button;
    }

    /// <summary>Shows the window in front, even though Whirlkit normally has no window at all.</summary>
    public void Present()
    {
        if (_closed) return;
        Show();
        Mac.ComeToFront();
        Activate();
    }

    /// <summary>Takes over colours that changed while the window is open.</summary>
    protected void Refresh()
    {
        RequestedThemeVariant = Paint.Variant;
        Background = Paint.Plate;
        Foreground = Paint.Text;
        Styles.Clear();
        Styles.Add(new Style(box => box.OfType<TextBox>()) { Setters = { new Setter(TextBox.SelectionForegroundBrushProperty, Paint.OnAccent) } });
        ShowBack();
    }

    protected static StackPanel Column(params Control[] children) => Fill(new StackPanel(), children);

    protected static StackPanel Row(params Control[] children) => Fill(new StackPanel { Orientation = Orientation.Horizontal }, children);

    protected static TextBlock Heading(string text) => new()
    {
        Text = text, FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Paint.Text, Margin = new Thickness(0, 18, 0, 8),
    };

    protected static TextBlock Note(string text) => new()
    {
        Text = text, FontSize = 12.5, Foreground = Paint.TextSoft, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0),
    };

    /// <summary>Puts a small "?" behind something. Pointing at it, clicking it or reaching it with Tab explains the thing.</summary>
    protected static StackPanel WithHelp(Control thing, string name, string help)
    {
        var button = new Button
        {
            Width = 18, Height = 18, MinWidth = 0, MinHeight = 0, Margin = new Thickness(8, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Help), FocusAdorner = null,
            Template = new FuncControlTemplate<Button>((_, _) => new Border
            {
                BorderBrush = Paint.TextSoft, BorderThickness = new Thickness(1.2), Background = Brushes.Transparent, CornerRadius = new CornerRadius(9),
                Child = new TextBlock
                {
                    Text = "?", FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = Paint.TextSoft,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
            }),
        };
        ToolTip.SetTip(button, new ToolTip
        {
            Content = new TextBlock { Text = help, TextWrapping = TextWrapping.Wrap, MaxWidth = 300, FontSize = 13, Foreground = Paint.Text },
            Background = Paint.Blade, BorderBrush = Paint.TextOff, Padding = new Thickness(12, 9, 12, 10),
        });
        ToolTip.SetPlacement(button, PlacementMode.Right);
        ToolTip.SetShowDelay(button, 100);
        AutomationProperties.SetName(button, $"About {name}");
        AutomationProperties.SetHelpText(button, help);
        button.Click += (_, _) => ToolTip.SetIsOpen(button, true);
        button.GotFocus += (_, _) => ToolTip.SetIsOpen(button, true);
        button.LostFocus += (_, _) => ToolTip.SetIsOpen(button, false);
        button.PointerExited += (_, _) => ToolTip.SetIsOpen(button, false);

        // The gap around a heading belongs around the whole row, or the "?" would sit too high.
        var row = Row(thing, button);
        row.Margin = thing.Margin;
        thing.Margin = default;
        return row;
    }

    protected static Control Field(string label, Control input)
    {
        var caption = new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 4), Foreground = Paint.Text };
        AutomationProperties.SetLabeledBy(input, caption);
        var column = Column(caption, input);
        column.Margin = new Thickness(0, 0, 0, 12);
        return column;
    }

    protected static Button Button(string text, Action click, bool primary = false)
    {
        var button = new Button { Content = text, MinWidth = 84, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(14, 6, 14, 7), HorizontalContentAlignment = HorizontalAlignment.Center };
        if (primary)
        {
            button.IsDefault = true;
            // The accent look of the theme also covers "under the mouse" and "switched off".
            button.Classes.Add("accent");
            button.FontWeight = FontWeight.SemiBold;
        }

        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>A button that is only its content, without a frame.</summary>
    protected static Button Bare(Control content, string name, Action click)
    {
        var button = new Button
        {
            Content = content, MinWidth = 0, MinHeight = 0, Padding = default, Cursor = new Cursor(StandardCursorType.Hand),
            Template = new FuncControlTemplate<Button>((owner, _) => new Border { Background = Brushes.Transparent, Child = new ContentPresenter { Content = owner.Content } }),
        };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => click();
        return button;
    }

    private static StackPanel Fill(StackPanel panel, Control[] children)
    {
        panel.Children.AddRange(children);
        return panel;
    }
}
