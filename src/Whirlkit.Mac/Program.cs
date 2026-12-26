using Avalonia;
using Avalonia.Controls;

namespace Whirlkit;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args) => AppBuilder.Configure<App>()
        .UseAvaloniaNative()
        .UseSkia()
        .UseHarfBuzz()
        // Whirlkit lives in the menu bar and has no icon in the Dock.
        .With(new MacOSPlatformOptions { ShowInDock = false, DisableDefaultApplicationMenuItems = true })
        .StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
}
