using System.Diagnostics;
using Whirlkit.Core;
using Whirlkit.Shell;
using Whirlkit.Ui;

namespace Whirlkit;

/// <summary>Gives the shared tools what they need from Windows.</summary>
internal sealed class Desk(Toast toast) : IDesk
{
    public string BinName => "Recycle Bin";

    public void Show(string title, string detail = "", params MessageButton[] buttons) => toast.Show(title, detail, buttons);

    public void ShowProgress(string title, double? fraction, Action? cancel) => toast.ShowProgress(title, fraction, cancel);

    public Task<bool> ThrowAwayAsync(IReadOnlyList<string> paths) => ShellFiles.RecycleAsync(paths);

    public void ShowInFolder(string path) => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true })?.Dispose();

    public bool CopyText(string text) => SystemClipboard.CopyText(text);

    public Task<string> ReadPhotoAsync(string path) => PictureText.ReadPhotoAsync(path);

    public async Task<string?> ReadScreenAsync() => await ScreenPicker.PickAsync() is { } picked ? await PictureText.ReadPartAsync(picked.Png, picked.Area) : null;
}
