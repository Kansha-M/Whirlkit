using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Whirlkit.Core;

namespace Whirlkit.Shell;

/// <summary>Adds what the user copies to a <see cref="ClipboardLog"/>, except things marked as private.</summary>
internal sealed class ClipboardWatcher : IDisposable
{
    private readonly HwndSource _window;
    private readonly ClipboardLog _log;

    public ClipboardWatcher(ClipboardLog log)
    {
        const int messageOnly = -3;
        _log = log;
        _window = new HwndSource(new HwndSourceParameters("Whirlkit clipboard") { ParentWindow = messageOnly, WindowStyle = 0 });
        _window.AddHook(OnMessage);
        Native.AddClipboardFormatListener(_window.Handle);
        // Whatever was copied last, before Whirlkit started.
        _ = ReadSoonAsync(CopySource.Unknown);
    }

    public void Dispose()
    {
        Native.RemoveClipboardFormatListener(_window.Handle);
        _window.Dispose();
    }

    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == Native.WmClipboardUpdate) _ = ReadSoonAsync(CopySource.Now());
        return 0;
    }

    private async Task ReadSoonAsync(CopySource source)
    {
        // The program that copied may still be busy with the clipboard.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            await Task.Delay(60);
            try
            {
                if (await SystemClipboard.UnpackAsync(Clipboard.GetDataObject(), source) is { } entry && !_window.IsDisposed) _log.Add(entry);
                return;
            }
            catch (Exception e) when (e is COMException or NotSupportedException or FileFormatException)
            {
                // Busy, or a picture in a form nothing here can read.
            }
        }
    }
}
