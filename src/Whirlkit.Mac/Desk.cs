using Whirlkit.Core;
using Whirlkit.Shell;
using Whirlkit.Ui;

namespace Whirlkit;

/// <summary>Gives the shared tools what they need from the Mac.</summary>
internal sealed class Desk(Toast toast) : IDesk
{
    public string BinName => "Trash";

    public void Show(string title, string detail = "", params MessageButton[] buttons) => toast.Show(title, detail, buttons);

    public void ShowProgress(string title, double? fraction, Action? cancel) => toast.ShowProgress(title, fraction, cancel);

    public Task<bool> ThrowAwayAsync(IReadOnlyList<string> paths) => MacFiles.TrashAsync(paths);

    public void ShowInFolder(string path) => Mac.Open(path, "-R");

    public bool CopyText(string text) => SystemClipboard.Shared.Put(new ClipboardEntry.Text(text));

    public Task<string> ReadPhotoAsync(string path) => PictureText.ReadPhotoAsync(path);

    public Task<string?> ReadScreenAsync() => PictureText.ReadScreenAsync();
}
