using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using ImageMagick;
using Whirlkit.Core;
using Whirlkit.Ui;

namespace Whirlkit.Tests;

/// <summary>A pretend screen. Windows on it are really drawn, so their pictures can be looked at.</summary>
internal static class Screen
{
    private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(Screen));

    /// <summary>The session looks for this by name.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().UseHarfBuzz()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    public static Task Run(Action action) => Session.Dispatch(() => { action(); return true; }, CancellationToken.None);

    public static Task<T> Run<T>(Func<Task<T>> action) => Session.Dispatch(action, CancellationToken.None);

    /// <summary>
    /// Shows a window, checks that something was drawn on it, and saves the picture if WHIRLKIT_SHOTS names a folder.
    /// </summary>
    public static Task Shoot(string name, Surface surface, Func<Window> open, Action<Window>? use = null) => Run(() =>
    {
        Paint.Apply(surface, Palette.Marigold);
        var window = open();
        window.Show();
        use?.Invoke(window);
        Check(name, Picture(window));
        window.Close();
    });

    public static byte[] Picture(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("Nothing was drawn");
        using var stream = new MemoryStream();
        frame.Save(stream, new PngBitmapEncoderOptions());
        return stream.ToArray();
    }

    public static void Check(string name, byte[] png)
    {
        if (Environment.GetEnvironmentVariable("WHIRLKIT_SHOTS") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, $"mac-{name}.png"), png);
        }

        using var image = new MagickImage(png);
        Assert.True(image.TotalColors > 50, $"{name} looks empty: only {image.TotalColors} colours");
    }
}
