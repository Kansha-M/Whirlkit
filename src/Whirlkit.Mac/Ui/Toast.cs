using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Whirlkit.Core;
using Whirlkit.Shell;

namespace Whirlkit.Ui;

/// <summary>One small message at the bottom right of the screen. A new message replaces the old one.</summary>
internal sealed class Toast
{
    private readonly DispatcherTimer _timer = new();
    private readonly Border _card = new() { CornerRadius = new CornerRadius(12), Padding = new Thickness(18, 14), Margin = new Thickness(12) };
    private readonly Window _window;
    private ProgressBar? _bar;
    private string _progressTitle = "";

    public Toast()
    {
        _window = new Window
        {
            Title = "Whirlkit message",
            WindowDecorations = WindowDecorations.None,
            CanResize = false,
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            ShowActivated = false,
            Topmost = true,
            Width = 360,
            SizeToContent = SizeToContent.Height,
            FontFamily = Paint.Font,
            Content = _card,
        };
        _window.SizeChanged += (_, _) => Place();
        _window.PointerEntered += (_, _) => _timer.Stop();
        _window.PointerExited += (_, _) => { if (_timer.Interval > TimeSpan.Zero) _timer.Start(); };
        _timer.Tick += (_, _) => Hide();
    }

    /// <summary>For the Mac's own window to choose files, which has to belong to one of ours.</summary>
    public Avalonia.Platform.Storage.IStorageProvider Files => _window.StorageProvider;

    public void Show(string title, string detail = "", params MessageButton[] buttons)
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
            _bar = new ProgressBar { Height = 4, MinHeight = 4, MinWidth = 0, Maximum = 1, Margin = new Thickness(0, 10, 0, 0), Foreground = Paint.Accent, Background = Paint.Blade };
            _progressTitle = title;
            _card.Child = Message(title, "", _bar, cancel is null ? [] : [new MessageButton("Cancel", cancel)], Hide);
            Appear();
        }

        _bar.IsIndeterminate = fraction is null;
        _bar.Value = fraction ?? 0;
        _timer.Stop();
        _timer.Interval = TimeSpan.Zero;
    }

    /// <summary>The inside of a message. Separate from the window so tests can draw it.</summary>
    internal static StackPanel Message(string title, string detail, ProgressBar? bar, IReadOnlyList<MessageButton> buttons, Action? clicked = null)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Paint.Text, TextWrapping = TextWrapping.Wrap });
        if (detail.Length > 0)
            panel.Children.Add(new TextBlock { Text = detail, FontSize = 12.5, Foreground = Paint.TextSoft, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
        if (bar is not null) panel.Children.Add(bar);
        if (buttons.Count == 0) return panel;

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 11, 0, 0) };
        foreach (var button in buttons) row.Children.Add(MakeButton(button, clicked));
        panel.Children.Add(row);
        return panel;
    }

    private void Appear()
    {
        _card.Background = Paint.Plate;
        if (!_window.IsVisible)
        {
            _window.Show();
            Mac.FloatOverEverything(_window);
        }

        Place();
    }

    private void Hide()
    {
        _timer.Stop();
        _bar = null;
        _window.Hide();
    }

    private static Button MakeButton(MessageButton button, Action? clicked)
    {
        // The highlight colour is hard to read as text on a light background.
        var words = new TextBlock { Text = button.Label, Foreground = Paint.IsLight ? Paint.Text : Paint.Accent, FontSize = 12.5, FontWeight = FontWeight.SemiBold };
        var made = new Button
        {
            Content = words, Margin = new Thickness(0, 0, 8, 0), Cursor = new Cursor(StandardCursorType.Hand),
            Template = new FuncControlTemplate<Button>((owner, _) => new Border
            {
                Background = Paint.Blade, CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 5, 12, 6), Child = new ContentPresenter { Content = owner.Content },
            }),
        };
        made.Click += (_, _) => { clicked?.Invoke(); button.Click(); };
        return made;
    }

    private void Place()
    {
        if (_window.Screens.Primary?.WorkingArea is not { } area) return;
        _window.Position = new PixelPoint((int)(area.Right - _window.Bounds.Width), (int)(area.Bottom - _window.Bounds.Height));
    }
}
