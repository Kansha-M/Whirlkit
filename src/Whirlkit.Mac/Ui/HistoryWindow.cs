using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Whirlkit.Core;
using Whirlkit.Photo;

namespace Whirlkit.Ui;

/// <summary>Lists what was copied: text, pictures and files. Picking one pastes it where the user was.</summary>
internal sealed class HistoryWindow : AppWindow
{
    private const int PictureWidth = 64, PictureHeight = 44;

    private readonly ClipboardLog _log;
    private readonly Action<ClipboardEntry> _pick;
    private readonly TextBox _search = new();
    private readonly ListBox _list = new() { Height = 400, Background = Paint.BladeOff, BorderThickness = default, CornerRadius = new CornerRadius(8), Padding = new Thickness(0, 2) };
    private readonly TextBlock _empty;
    private readonly StackPanel _full;
    private bool _picked;

    /// <param name="pick">Called once this window is out of the way.</param>
    public HistoryWindow(ClipboardLog log, bool recording, Action<ClipboardEntry> pick) : base("Clipboard", 520)
    {
        _log = log;
        _pick = pick;
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        _empty = Note(recording
            ? "Nothing here yet. Copy some text, a picture or files and they will show up."
            : "Clipboard history is off. You can turn it on in Settings.");
        AddRowStyles();
        var hint = Note("Click one to paste it where you were.");
        hint.VerticalAlignment = VerticalAlignment.Center;
        var deleteAll = DeleteAllButton();
        DockPanel.SetDock(deleteAll, Dock.Right);
        _full = Column(Field("Search", _search), _list, new DockPanel { Margin = new Thickness(0, 12, 0, 0), Children = { deleteAll, hint } });
        Page = new Border { Padding = new Thickness(24, 20, 24, 22), Child = Column(_empty, _full) };

        _search.TextChanged += (_, _) => Fill();
        _search.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (_list.Items.Count == 0 || e.Key is not (Key.Down or Key.Enter)) return;
            e.Handled = true;
            var first = (ListBoxItem)_list.Items[0]!;
            if (e.Key == Key.Enter)
            {
                Choose((ClipboardEntry)first.Tag!);
                return;
            }

            _list.SelectedIndex = 0;
            first.Focus();
        }, RoutingStrategies.Tunnel);
        _list.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (_list.SelectedItem is not ListBoxItem { Tag: ClipboardEntry entry } item) return;
            if (e.Key == Key.Enter) Choose(entry);
            // The big key above Return, which other systems call Backspace.
            else if (e.Key is Key.Delete or Key.Back) Delete(item);
            else return;
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        _log.Changed += Fill;
        Closed += (_, _) => _log.Changed -= Fill;
        Opened += (_, _) => _search.Focus();

        // Staying open after a change to another program would leave it pasting into the one from before.
        var closing = false;
        Closing += (_, _) => closing = true;
        Deactivated += (_, _) => { if (!closing && !_picked) Close(); };
        Fill();
    }

    /// <summary>Completes when every small picture has been looked up. Only tests need to wait for it.</summary>
    internal Task PicturesLoaded { get; private set; } = Task.CompletedTask;

    private void Fill()
    {
        _list.Items.Clear();
        var loading = new List<Task>();
        foreach (var entry in _log.Entries.Where(entry => entry.Preview.Contains((_search.Text ?? "").Trim(), StringComparison.CurrentCultureIgnoreCase)))
        {
            var item = new ListBoxItem { Tag = entry, Cursor = new Cursor(StandardCursorType.Hand) };
            item.Content = Line(entry, loading, () => Delete(item));
            item.AddHandler(PointerReleasedEvent, (_, e) =>
            {
                if (e.InitialPressMouseButton == MouseButton.Left && (e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is null) Choose(entry);
            }, RoutingStrategies.Tunnel);
            _list.Items.Add(item);
        }

        PicturesLoaded = Task.WhenAll(loading);
        ShowEmptyOrFull();
    }

    private void ShowEmptyOrFull()
    {
        _full.IsVisible = _log.Entries.Count > 0;
        _empty.IsVisible = !_full.IsVisible;
    }

    /// <summary>Takes out just this row, so the list does not jump back to the top.</summary>
    private void Delete(ListBoxItem item)
    {
        var index = _list.Items.IndexOf(item);
        var selected = item.IsSelected;
        _log.Changed -= Fill;
        _log.Remove((ClipboardEntry)item.Tag!);
        _log.Changed += Fill;
        _list.Items.Remove(item);
        ShowEmptyOrFull();
        if (!selected || _list.Items.Count == 0) return;
        _list.SelectedIndex = Math.Min(index, _list.Items.Count - 1);
        ((ListBoxItem)_list.SelectedItem!).Focus();
    }

    /// <summary>Asks once more before everything goes: there is no way to get it back.</summary>
    private Button DeleteAllButton()
    {
        var sure = false;
        Button button = null!;
        button = Button("Delete all", () =>
        {
            if (sure) _log.Clear();
            else button.Content = "Press again to delete all";
            sure = !sure;
        });
        button.Margin = default;
        button.LostFocus += (_, _) => { sure = false; button.Content = "Delete all"; };
        return button;
    }

    /// <summary>A quiet highlight. The usual one would fill the row with the highlight colour and make the small text unreadable.</summary>
    private void AddRowStyles()
    {
        _list.Styles.Add(new Style(row => row.OfType<ListBoxItem>())
        {
            Setters =
            {
                new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<ListBoxItem>((owner, _) => new Border
                {
                    Name = "row", CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 7, 2, 7), Margin = new Thickness(4, 2), Background = Brushes.Transparent,
                    Child = new ContentPresenter { Name = "PART_ContentPresenter", Content = owner.Content },
                })),
            },
        });
        foreach (var state in new[] { ":pointerover", ":selected" })
            _list.Styles.Add(new Style(row => row.OfType<ListBoxItem>().Class(state).Template().OfType<Border>()) { Setters = { new Setter(Border.BackgroundProperty, Paint.BladeLit) } });
    }

    private static DockPanel Line(ClipboardEntry entry, List<Task> loading, Action delete)
    {
        var picture = new Image { MaxWidth = PictureWidth, MaxHeight = PictureHeight, Stretch = Stretch.Uniform };
        var sign = new IconView(entry is ClipboardEntry.Text ? Sign.Text : Sign.File, 20, Paint.TextSoft) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var frame = new Panel { Width = PictureWidth, Height = PictureHeight, Margin = new Thickness(0, 0, 12, 0), Children = { sign, picture } };
        if (entry is not ClipboardEntry.Text) loading.Add(ShowPictureAsync(entry, picture, sign));

        var detail = entry switch
        {
            ClipboardEntry.Files { Paths: var paths } => Path.GetDirectoryName(paths[0]) ?? "",
            ClipboardEntry.Picture shot => $"{shot.Width} × {shot.Height} · {ByteSize.Format(shot.Png.Length)}",
            _ => "",
        };
        var words = Column(new TextBlock { Text = entry.Preview, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Paint.Text });
        if (detail.Length > 0)
            words.Children.Add(new TextBlock { Text = detail, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Paint.TextSoft, Margin = new Thickness(0, 2, 0, 0) });
        words.VerticalAlignment = VerticalAlignment.Center;

        var bin = new IconView(Sign.Trash, 17, Paint.TextSoft);
        var remove = Bare(new Border { Width = 40, Height = PictureHeight, Child = bin }, $"Delete {entry.Preview}", delete);
        remove.IsTabStop = false;
        ToolTip.SetTip(remove, "Delete");
        remove.PointerEntered += (_, _) => bin.Ink = Paint.Danger;
        remove.PointerExited += (_, _) => bin.Ink = Paint.TextSoft;
        DockPanel.SetDock(remove, Dock.Right);
        DockPanel.SetDock(frame, Dock.Left);
        // The background makes the empty space in a row clickable too.
        return new DockPanel { Background = Brushes.Transparent, Children = { remove, frame, words } };
    }

    private static async Task ShowPictureAsync(ClipboardEntry entry, Image picture, IconView sign)
    {
        // Twice the shown size, for the sharp screens Macs have.
        var source = entry switch
        {
            ClipboardEntry.Picture shot => await Task.Run(() => PhotoBitmap.Small(shot.Png, PictureHeight * 2)),
            ClipboardEntry.Files { Paths: [var first, ..] } when ImageTools.CanRead(first) => await Task.Run(() => PhotoBitmap.Small(first, PictureHeight * 2)),
            _ => null,
        };
        if (source is null) return;
        picture.Source = source;
        sign.IsVisible = false;
    }

    private void Choose(ClipboardEntry entry)
    {
        if (_picked) return;
        _picked = true;
        Close();
        _pick(entry);
    }
}
