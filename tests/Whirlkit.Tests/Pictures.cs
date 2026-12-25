using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Whirlkit.Tests;

/// <summary>Turns what WPF draws into PNGs. Set WHIRLKIT_SHOTS to a folder to keep them and look at them.</summary>
internal static class Pictures
{
    private const double Scale = 1.5;

    public static void Check(string name, byte[] png, int atLeast = 5_000)
    {
        if (Environment.GetEnvironmentVariable("WHIRLKIT_SHOTS") is { Length: > 0 } folder)
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), png);
        Assert.True(png.Length > atLeast, $"{name} is only {png.Length} bytes: probably blank");
    }

    public static byte[] Draw(FrameworkElement element, Brush? background = null)
    {
        element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        element.Arrange(new Rect(element.DesiredSize));
        element.UpdateLayout();
        return Render(element, element.RenderSize, background);
    }

    /// <summary>Opens a window far off screen, draws it, and closes it.</summary>
    public static byte[] Draw(Window window)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = window.Top = -20_000;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.Show();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        var content = (FrameworkElement)window.Content;
        var png = Render(content, new Size(window.ActualWidth - 14, window.ActualHeight - 37), window.Background);
        window.Close();
        return png;
    }

    private static byte[] Render(Visual visual, Size size, Brush? background)
    {
        var bitmap = new RenderTargetBitmap((int)(size.Width * Scale), (int)(size.Height * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        if (background is not null)
        {
            var back = new DrawingVisual();
            using (var dc = back.RenderOpen()) dc.DrawRectangle(background, null, new Rect(size));
            bitmap.Render(back);
        }

        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
