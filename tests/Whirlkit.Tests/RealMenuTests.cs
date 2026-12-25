using System.Runtime.InteropServices;
using Whirlkit.Shell;

namespace Whirlkit.Tests;

/// <summary>
/// Puts a test line in the real right-click menu for a moment and picks it, so it only runs with
/// Whirlkit.Tests.exe -explicit only
/// </summary>
public sealed class RealMenuTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact(Explicit = true)]
    public async Task Picking_it_hands_over_every_selected_file_at_once()
    {
        var expected = Enumerable.Range(1, 40).Select(number => _temp.File($"file {number:00}.txt")).Append(Directory.CreateDirectory(Path.Combine(_temp.Path, "folder")).FullName).Order().ToArray();
        var handler = Guid.NewGuid().ToString("B").ToUpperInvariant();
        var calls = new List<IReadOnlyList<string>>();

        await UiThread.RunAsync(async () =>
        {
            var menu = new RightClickMenu(Environment.ProcessPath!, "WhirlkitTest", handler);
            using var server = new MenuServer(calls.Add, handler);
            menu.Enabled = true;
            try
            {
                await StaThread.Run(() =>
                {
                    dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
                    dynamic items = shell.NameSpace(_temp.Path).Items();
                    // What Explorer does when the line is clicked with all of these selected.
                    items.InvokeVerbEx("WhirlkitTest");
                    Marshal.FinalReleaseComObject((object)items);
                    return true;
                });
                for (var waited = 0; waited < 5000 && calls.Count == 0; waited += 50) await Task.Delay(50);
                await Task.Delay(300);
            }
            finally
            {
                menu.Enabled = false;
            }

            return true;
        });

        Assert.Equal(expected, Assert.Single(calls).Order());
    }
}
