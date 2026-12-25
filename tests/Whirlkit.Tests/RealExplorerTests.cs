using System.Diagnostics;
using System.Runtime.InteropServices;
using Whirlkit.Core;
using Whirlkit.Shell;

namespace Whirlkit.Tests;

/// <summary>
/// Opens a real File Explorer window, so it only runs when asked for:
/// Whirlkit.Tests.exe -explicit only
/// </summary>
public sealed class RealExplorerTests
{
    [Fact(Explicit = true)]
    public void Reads_the_selection_of_an_open_folder()
    {
        using var temp = new TempFolder();
        var photo = temp.File("a photo.jpg");
        temp.File("not selected.txt");
        var folder = Directory.CreateDirectory(Path.Combine(temp.Path, "sub folder")).FullName;

        var (selection, unknown) = UiThread.Run(() =>
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{temp.Path}\"") { UseShellExecute = true })?.Dispose();
            dynamic window = WaitForWindow(temp.Path);
            try
            {
                foreach (dynamic item in window.Document.Folder.Items())
                {
                    const int select = 1;
                    if ((string)item.Path == photo || (string)item.Path == folder) window.Document.SelectItem(item, select);
                }

                return (ExplorerSelection.Read((nint)(long)window.HWND), ExplorerSelection.Read(0));
            }
            finally
            {
                window.Quit();
            }
        });

        Assert.Equal(temp.Path, selection.Folder);
        Assert.Equal([photo], selection.Files);
        Assert.Equal([folder], selection.Folders);
        Assert.Same(Selection.Empty, unknown);
    }

    private static object WaitForWindow(string folder)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        for (var attempt = 0; attempt < 100; attempt++)
        {
            foreach (object? found in shell.Windows())
            {
                if (found is null) continue;
                dynamic window = found;
                try
                {
                    if (window.Document?.Folder?.Self?.Path == folder && (int)window.ReadyState == 4) return found;
                }
                catch (Exception e) when (e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
            }

            Thread.Sleep(100);
        }

        throw new TimeoutException("File Explorer did not open");
    }
}
