using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Whirlkit.Core;

namespace Whirlkit.Ui;

/// <summary>Asks for a link and what to save.</summary>
internal sealed class VideoWindow : AppWindow
{
    private readonly TextBox _link;
    private readonly TextBlock _where = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly RadioButton _video = new() { Content = "Video (MP4, up to 1080p)", IsChecked = true, Margin = new Thickness(0, 0, 20, 0) };
    private readonly RadioButton _sound = new() { Content = "Sound only (MP3)" };
    private readonly Button _go;
    private string _folder;

    public VideoWindow(string link, string folder, Action<VideoRequest> start) : base("Get a video", 520)
    {
        _folder = folder;
        _where.Text = folder;
        _link = new TextBox { Text = link };
        _link.TextChanged += (_, _) => Check();
        _go = Button("Download", () =>
        {
            if (VideoDownload.ParseLink(_link.Text) is not { } url) return;
            Close();
            start(new VideoRequest(url, _folder, _video.IsChecked == true ? VideoKind.Video : VideoKind.Audio));
        }, primary: true);
        _go.HorizontalAlignment = HorizontalAlignment.Left;

        var change = Button("Change…", ChooseFolder);
        change.Margin = new Thickness(12, 0, 0, 0);
        DockPanel.SetDock(change, Dock.Right);
        var saveIn = new DockPanel { Children = { change, _where } };

        var kinds = Row(_video, _sound);
        kinds.Margin = new Thickness(0, 0, 0, 14);
        var rules = Note("Only save videos that are yours or that you are allowed to keep. Some sites forbid downloads in their rules.");
        rules.Margin = new Thickness(0, 14, 0, 0);
        Page = new Border
        {
            Padding = new Thickness(24, 20, 24, 22),
            Child = Column(Field("Link", _link), kinds, Field("Save in", saveIn), _go, rules),
        };
        Opened += (_, _) => { _link.Focus(); _link.SelectAll(); };
        Check();
    }

    private async void ChooseFolder()
    {
        var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Save videos in", SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(_folder),
        });
        if (picked is [var folder] && folder.TryGetLocalPath() is { } path) _where.Text = _folder = path;
    }

    private void Check() => _go.IsEnabled = VideoDownload.ParseLink(_link.Text) is not null;
}
