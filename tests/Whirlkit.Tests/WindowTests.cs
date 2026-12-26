using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Whirlkit.Core;
using Whirlkit.Ui;

namespace Whirlkit.Tests;

/// <summary>Opens each window with real content, to catch anything that breaks when it is shown.</summary>
public sealed class WindowTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private static void Shoot(string name, Surface surface, Func<Window> open) => Pictures.Check(name, UiThread.Run(() =>
    {
        Theme.Apply(surface, Palette.Marigold);
        return Pictures.Draw(open());
    }));

    [Theory]
    [InlineData(Surface.Aubergine)]
    [InlineData(Surface.Ink)]
    [InlineData(Surface.Cream)]
    internal void Settings_opens(Surface surface) => Shoot($"settings-{surface}", surface, () =>
    {
        var settings = new Settings { Surface = surface };
        return new SettingsWindow(new SettingsWindow.Host(() => settings, changed => settings = changed, () => settings.Hotkey, _ => true, CanUpdate: true, () => Task.FromResult("")));
    });

    [Theory]
    [InlineData(Surface.Aubergine)]
    [InlineData(Surface.Cream)]
    internal void Help_opens(Surface surface) => Shoot($"help-{surface}", surface, () => new HelpWindow("Ctrl+Alt+W") { Back = () => { } });

    [Fact]
    public void Settings_opens_before_there_is_a_place_for_updates() => Shoot("settings-no-updates", Surface.Cream, () =>
        new SettingsWindow(new SettingsWindow.Host(() => new Settings { Surface = Surface.Cream }, _ => { }, () => "Ctrl+Alt+W", _ => true, CanUpdate: false, () => Task.FromResult(""))));

    [Fact]
    public void Size_limit_opens() => Shoot("limit", Surface.Aubergine, () => new LimitWindow(3, "200 KB", (_, _) => { }));

    [Fact]
    public void Rename_opens_and_shows_the_new_names()
    {
        string[] files = [_temp.File("IMG_1.jpg"), _temp.File("IMG_2.jpg"), _temp.File("IMG_10.jpg")];
        Shoot("rename", Surface.Aubergine, () => new RenameWindow(files, _ => { }));
    }

    [Fact]
    public void Video_opens() => Shoot("video", Surface.Aubergine, () => new VideoWindow("https://example.com/video", @"C:\Users\me\Videos", _ => { }));

    [Fact]
    public async Task History_shows_text_pictures_and_files()
    {
        var shot = _temp.Photo("shot.png", 640, 360);
        var log = new ClipboardLog();
        log.Add(new ClipboardEntry.Text("12, Gandhi Road, Chennai 600001"));
        log.Add(new ClipboardEntry.Files([_temp.Photo("beach.jpg", 600, 400)]));
        log.Add(new ClipboardEntry.Files([_temp.File("bill.pdf", "%PDF-1.4")]));
        log.Add(new ClipboardEntry.Files([_temp.File("a.txt"), _temp.File("b.txt")]));
        log.Add(new ClipboardEntry.Files([@"C:\gone\deleted.docx"]));
        log.Add(new ClipboardEntry.Picture(File.ReadAllBytes(shot), 640, 360, "Business card"));
        Pictures.Check("history", await UiThread.RunAsync(async () =>
        {
            Theme.Apply(Surface.Aubergine, Palette.Marigold);
            var window = new HistoryWindow(log, recording: true, _ => { });
            await window.PicturesLoaded;
            return Pictures.Draw(window);
        }));
        Shoot("history-empty", Surface.Cream, () => new HistoryWindow(new ClipboardLog(), recording: true, _ => { }));
    }

    [Fact]
    public void Back_closes_the_window_and_returns_to_the_wheel()
    {
        var (closed, went) = UiThread.Run(() =>
        {
            var went = 0;
            var window = new HelpWindow("Ctrl+Alt+W") { Back = () => went++, Left = -20_000, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual };
            window.Show();
            Find<Button>(window).Single(button => AutomationProperties.GetName(button) == "Back to the wheel").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            return (!window.IsVisible, went);
        });
        Assert.True(closed);
        Assert.Equal(1, went);
    }

    [Theory]
    [InlineData(1, -120)]
    [InlineData(40, -3)]
    public void A_touchpad_swipe_scrolls_no_further_than_one_turn_of_the_wheel(int reports, int delta)
    {
        var offset = UiThread.Run(() =>
        {
            var window = new HelpWindow("Ctrl+Alt+W") { Left = -20_000, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual };
            window.Show();
            var viewer = Find<ScrollViewer>(window).First(item => item.ScrollableHeight > 200);
            for (var i = 0; i < reports; i++)
                viewer.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta) { RoutedEvent = UIElement.PreviewMouseWheelEvent });
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            var reached = viewer.VerticalOffset;
            window.Close();
            return reached;
        });
        Assert.Equal(48, offset, 0.5);
    }

    [Fact]
    public void The_bin_deletes_one_entry_and_does_not_paste_it()
    {
        var log = new ClipboardLog();
        foreach (var text in new[] { "keep", "secret", "newest" }) log.Add(new ClipboardEntry.Text(text));
        var (picked, rows) = UiThread.Run(() =>
        {
            var picked = 0;
            var window = new HistoryWindow(log, recording: true, _ => picked++) { Left = -20_000, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual };
            window.Show();
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Find<Button>(window).Single(button => AutomationProperties.GetName(button) == "Delete secret").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var rows = Find<ListBox>(window).Single().Items.Count;
            window.Close();
            return (picked, rows);
        });
        Assert.Equal((0, 2), (picked, rows));
        Assert.Equal(["newest", "keep"], log.Entries.Select(entry => entry.Preview));
    }

    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject =>
        Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root)).Select(index => VisualTreeHelper.GetChild(root, index))
            .SelectMany(child => child is T found ? Find<T>(child).Prepend(found) : Find<T>(child));
}
