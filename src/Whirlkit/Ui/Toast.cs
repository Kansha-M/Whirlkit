using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Whirlkit.Ui;

internal sealed record ToastButton(string Label, Action Click);

/// <summary>One small message at the bottom right of the screen. A new message replaces the old one.</summary>
internal sealed class Toast
{
    private readonly DispatcherTimer _timer = new();
    private readonly Border _card = new() { CornerRadius = new CornerRadius(12), Padding = new Thickness(18, 14, 18, 14), Margin = new Thickness(12) };
    private readonly Window _window;
    private ProgressBar? _bar;
    private string _progressTitle = "";

    public Toast()
    {
        _window = new Window
        {
            Title = "Whirlkit message",
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            ShowActivated = false,
            Topmost = true,
            Width = 360,
            SizeToContent = SizeToContent.Height,
            FontFamily = Theme.Font,
            Content = _card,
        };
        _window.SizeChanged += (_, _) => Place();
        _window.MouseEnter += (_, _) => _timer.Stop();
        _window.MouseLeave += (_, _) => { if (_timer.Interval > TimeSpan.Zero) _timer.Start(); };
        _timer.Tick += (_, _) => Hide();
    }

    public void Show(string title, string detail = "", params ToastButton[] buttons)
    {
        _bar = null;
        _card.Child = Message(title, detail, null, buttons, Hide);
        Appear();
        _timer.Interval = TimeSpan.FromSeconds(buttons.Length > 0 ? 9 : 5);
        _timer.Start();
    }

    /// <summary>Stays up until the next message.</summary>
    /// <param name="fraction">0 to 1, or null while there is nothing to measure.</param>
    public void ShowProgress(string title, double? fraction, Action? cancel)
    {
        // Only move the bar when just the number changed, so Cancel is not rebuilt under the mouse.
        if (_bar is null || _progressTitle != title)
        {
            _bar = new ProgressBar { Height = 4, Maximum = 1, Margin = new Thickness(0, 10, 0, 0), Foreground = Theme.Accent, Background = Theme.Blade, BorderThickness = default };
            _progressTitle = title;
            _card.Child = Message(title, "", _bar, cancel is null ? [] : [new ToastButton("Cancel", cancel)], Hide);
            Appear();
        }

        _bar.IsIndeterminate = fraction is null;
        _bar.Value = fraction ?? 0;
        _timer.Stop();
        _timer.Interval = TimeSpan.Zero;
    }

    /// <summary>The inside of a message. Separate from the window so tests can draw it.</summary>
    internal static StackPanel Message(string title, string detail, ProgressBar? bar, IReadOnlyList<ToastButton> buttons, Action? clicked = null)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Theme.Text, TextWrapping = TextWrapping.Wrap });
        if (detail.Length > 0)
            panel.Children.Add(new TextBlock { Text = detail, FontSize = 12.5, Foreground = Theme.TextSoft, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
        if (bar is not null) panel.Children.Add(bar);
        if (buttons.Count == 0) return panel;

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 11, 0, 0) };
        foreach (var button in buttons) row.Children.Add(MakeButton(button, clicked));
        panel.Children.Add(row);
        return panel;
    }

    private void Appear()
    {
        _card.Background = Theme.Plate;
        if (!_window.IsVisible) _window.Show();
        Place();
    }

    private void Hide()
    {
        _timer.Stop();
        _bar = null;
        _window.Hide();
    }

    private static Button MakeButton(ToastButton button, Action? clicked)
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, Theme.Blade);
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        border.SetValue(Border.PaddingProperty, new Thickness(12, 5, 12, 6));
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));

        var made = new Button
        {
            Content = button.Label,
            // The highlight colour is hard to read as text on a light background.
            Foreground = Theme.IsLight ? Theme.Text : Theme.Accent,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 8, 0),
            Cursor = System.Windows.Input.Cursors.Hand,
            Template = new ControlTemplate(typeof(Button)) { VisualTree = border },
        };
        made.Click += (_, _) => { clicked?.Invoke(); button.Click(); };
        return made;
    }

    private void Place()
    {
        var area = SystemParameters.WorkArea;
        _window.Left = area.Right - _window.ActualWidth;
        _window.Top = area.Bottom - _window.ActualHeight;
    }
}
