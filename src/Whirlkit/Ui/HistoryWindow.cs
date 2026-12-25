using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Whirlkit.Core;
using Whirlkit.Shell;

namespace Whirlkit.Ui;

/// <summary>Lists what was copied: text, pictures and files. Picking one pastes it where the user was.</summary>
internal sealed class HistoryWindow : AppWindow
{
    private const int PictureWidth = 64, PictureHeight = 44;

    private readonly ClipboardLog _log;
    private readonly Action<ClipboardEntry> _pick;
    private readonly TextBox _search = new();
    private readonly ListBox _list = new() { Height = 400, HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Theme.BladeOff, BorderThickness = default };
    private readonly TextBlock _empty;
    private readonly StackPanel _full;
    private bool _picked;

    /// <param name="pick">Called once this window is out of the way.</param>
    public HistoryWindow(ClipboardLog log, bool recording, Action<ClipboardEntry> pick) : base("Clipboard", 520)
    {
        _log = log;
        _pick = pick;
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        // Move by distance, not from one entry to the next.
        ScrollViewer.SetCanContentScroll(_list, false);
        Scrolling.Calm(_list);
        _empty = Note(recording
            ? "Nothing here yet. Copy some text, a picture or files and they will show up."
            : "Clipboard history is off. You can turn it on in Settings.");
        _list.ItemContainerStyle = RowStyle();
        var hint = Note("Click one to paste it where you were.");
        hint.VerticalAlignment = VerticalAlignment.Center;
        var deleteAll = DeleteAllButton();
        DockPanel.SetDock(deleteAll, Dock.Right);
        _full = Column(Field("Search", _search), _list, new DockPanel { Margin = new Thickness(0, 12, 0, 0), Children = { deleteAll, hint } });
        Page = new Border { Padding = new Thickness(24, 20, 24, 22), Child = Column(_empty, _full) };

        _search.TextChanged += (_, _) => Fill();
        _search.PreviewKeyDown += (_, e) =>
        {
            if (_list.Items.Count == 0 || e.Key is not (Key.Down or Key.Enter)) return;
            e.Handled = true;
            var first = (ListBoxItem)_list.Items[0]!;
            if (e.Key == Key.Enter)
            {
                Choose((ClipboardEntry)first.Tag);
                return;
            }

            _list.SelectedIndex = 0;
            first.Focus();
        };
        _list.KeyDown += (_, e) =>
        {
            if (_list.SelectedItem is not ListBoxItem { Tag: ClipboardEntry entry } item) return;
            if (e.Key == Key.Enter) Choose(entry);
            else if (e.Key == Key.Delete) Delete(item);
        };
        _log.Changed += Fill;
        Closed += (_, _) => _log.Changed -= Fill;
        Loaded += (_, _) => _search.Focus();

        // Going to another program closes this, as with Windows' own Win+V. Staying open would leave it
        // pasting into the program from before.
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
        foreach (var entry in _log.Entries.Where(entry => entry.Preview.Contains(_search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)))
        {
            var item = new ListBoxItem { Tag = entry };
            item.Content = Line(entry, loading, () => Delete(item));
            item.PreviewMouseLeftButtonUp += (_, e) =>
            {
                if (!IsOnButton(e.OriginalSource)) Choose(entry);
            };
            _list.Items.Add(item);
        }

        PicturesLoaded = Task.WhenAll(loading);
        ShowEmptyOrFull();
    }

    private void ShowEmptyOrFull()
    {
        var any = _log.Entries.Count > 0;
        _full.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        _empty.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
    }

    private static bool IsOnButton(object source)
    {
        for (var part = source as DependencyObject; part is not null and not ListBoxItem; part = VisualTreeHelper.GetParent(part))
            if (part is Button) return true;
        return false;
    }

    /// <summary>Takes out just this row, so the list does not jump back to the top.</summary>
    private void Delete(ListBoxItem item)
    {
        var index = _list.Items.IndexOf(item);
        _log.Changed -= Fill;
        _log.Remove((ClipboardEntry)item.Tag);
        _log.Changed += Fill;
        _list.Items.Remove(item);
        ShowEmptyOrFull();
        if (!item.IsSelected || _list.Items.Count == 0) return;
        _list.SelectedIndex = Math.Min(index, _list.Items.Count - 1);
        ((ListBoxItem)_list.SelectedItem).Focus();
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

    private static Button DeleteButton(ClipboardEntry entry, Action delete)
    {
        var icon = new FrameworkElementFactory(typeof(TextBlock), "icon");
        icon.SetValue(TextBlock.TextProperty, "\uE74D");
        icon.SetValue(TextBlock.FontFamilyProperty, Theme.IconFont);
        icon.SetValue(TextBlock.FontSizeProperty, 15.0);
        icon.SetValue(TextBlock.ForegroundProperty, Theme.TextSoft);
        icon.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        icon.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        var area = new FrameworkElementFactory(typeof(Border));
        area.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        area.AppendChild(icon);

        var button = new Button
        {
            Width = 40, Height = PictureHeight, MinWidth = 0, Cursor = Cursors.Hand, ToolTip = "Delete", IsTabStop = false,
            Template = new ControlTemplate(typeof(Button))
            {
                VisualTree = area,
                Triggers = { new Trigger { Property = IsMouseOverProperty, Value = true, Setters = { new Setter(TextBlock.ForegroundProperty, Theme.Danger, "icon") } } },
            },
        };
        AutomationProperties.SetName(button, $"Delete {entry.Preview}");
        button.Click += (_, _) => delete();
        return button;
    }

    /// <summary>A quiet highlight. The Windows look would fill the row with the highlight colour and make the small text unreadable.</summary>
    private static Style RowStyle()
    {
        var row = new FrameworkElementFactory(typeof(Border), "row");
        row.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        row.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        row.SetValue(Border.PaddingProperty, new Thickness(8, 7, 2, 7));
        row.SetValue(MarginProperty, new Thickness(4, 2, 4, 2));
        row.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var template = new ControlTemplate(typeof(ListBoxItem)) { VisualTree = row };
        foreach (var property in new[] { IsMouseOverProperty, ListBoxItem.IsSelectedProperty })
            template.Triggers.Add(new Trigger { Property = property, Value = true, Setters = { new Setter(Border.BackgroundProperty, Theme.BladeLit, "row") } });
        return new Style(typeof(ListBoxItem)) { Setters = { new Setter(TemplateProperty, template), new Setter(CursorProperty, Cursors.Hand), new Setter(FocusVisualStyleProperty, null) } };
    }

    private static DockPanel Line(ClipboardEntry entry, List<Task> loading, Action delete)
    {
        var picture = new Image { MaxWidth = PictureWidth, MaxHeight = PictureHeight, Stretch = Stretch.Uniform };
        var glyph = new TextBlock
        {
            Text = entry is ClipboardEntry.Text ? "\uE8D2" : "\uE7C3", FontFamily = Theme.IconFont, FontSize = 18, Foreground = Theme.TextSoft,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var frame = new Grid { Width = PictureWidth, Height = PictureHeight, Margin = new Thickness(0, 0, 12, 0), Children = { glyph, picture } };
        if (entry is not ClipboardEntry.Text) loading.Add(ShowPictureAsync(entry, picture, glyph));

        var detail = entry switch
        {
            ClipboardEntry.Files { Paths: [var only] } => Path.GetDirectoryName(only) ?? "",
            ClipboardEntry.Files { Paths: var paths } => Path.GetDirectoryName(paths[0]) ?? "",
            ClipboardEntry.Picture shot => $"{shot.Width} × {shot.Height} · {ByteSize.Format(shot.Png.Length)}",
            _ => "",
        };
        var words = Column(new TextBlock { Text = entry.Preview, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Theme.Text });
        if (detail.Length > 0)
            words.Children.Add(new TextBlock { Text = detail, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Theme.TextSoft, Margin = new Thickness(0, 2, 0, 0) });
        words.VerticalAlignment = VerticalAlignment.Center;

        var remove = DeleteButton(entry, delete);
        DockPanel.SetDock(remove, Dock.Right);
        DockPanel.SetDock(frame, Dock.Left);
        // The background makes the empty space in a row clickable too.
        return new DockPanel { Background = Brushes.Transparent, Children = { remove, frame, words } };
    }

    private static async Task ShowPictureAsync(ClipboardEntry entry, Image picture, TextBlock glyph)
    {
        try
        {
            // Twice the shown size, so it stays sharp on screens set to 200%.
            var source = entry switch
            {
                ClipboardEntry.Picture shot => await Task.Run(() => SystemClipboard.Decode(shot.Png, PictureHeight * 2)),
                ClipboardEntry.Files files => await FilePicture.LoadAsync(files.Paths[0], PictureWidth * 2),
                _ => null,
            };
            if (source is null) return;
            picture.Source = source;
            glyph.Visibility = Visibility.Collapsed;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or NotSupportedException or FileFormatException or IOException)
        {
            // The plain icon stays.
        }
    }

    private async void Choose(ClipboardEntry entry)
    {
        if (_picked) return;
        _picked = true;
        // This window catches the end of the key press or click; see Paster.
        await Paster.KeysUpAsync();
        Close();
        _pick(entry);
    }
}
