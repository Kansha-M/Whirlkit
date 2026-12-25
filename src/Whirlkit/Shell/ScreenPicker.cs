using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Shapes = System.Windows.Shapes;
using Whirlkit.Ui;

namespace Whirlkit.Shell;

/// <summary>
/// Freezes the screen the mouse is on and lets the user drag a box around part of it.
/// The picture never leaves memory.
/// </summary>
internal sealed class ScreenPicker : Window
{
    private readonly byte[] _screen;
    private readonly TaskCompletionSource<(byte[] Png, Int32Rect Area)?> _done = new();
    private readonly Shapes.Path _shade = new() { Fill = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)) };
    private readonly Shapes.Rectangle _frame = new() { Stroke = Theme.Accent, StrokeThickness = 2, Visibility = Visibility.Collapsed };
    private readonly Native.Rect _bounds;
    private Point? _from;

    private ScreenPicker(Native.Rect bounds, byte[] screen)
    {
        _bounds = bounds;
        _screen = screen;
        Title = "Whirlkit: drag over the text";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Cursor = Cursors.Cross;
        WindowStartupLocation = WindowStartupLocation.Manual;

        var picture = new BitmapImage();
        picture.BeginInit();
        picture.CacheOption = BitmapCacheOption.OnLoad;
        picture.StreamSource = new MemoryStream(screen);
        picture.EndInit();

        var canvas = new Canvas { Children = { _shade, _frame } };
        var hint = new Border
        {
            Background = Theme.Plate, CornerRadius = new CornerRadius(10), Padding = new Thickness(18, 10, 18, 11), Margin = new Thickness(0, 40, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
            Child = new TextBlock { Text = "Drag over the text you want. Esc to cancel.", Foreground = Theme.Text, FontFamily = Theme.Font, FontSize = 15 },
        };
        Content = new Grid { Children = { new Image { Source = picture, Stretch = Stretch.Fill }, canvas, hint } };

        SizeChanged += (_, _) => Draw(null);
        MouseLeftButtonDown += (_, e) => { _from = e.GetPosition(this); hint.Visibility = Visibility.Collapsed; CaptureMouse(); };
        MouseMove += (_, e) => { if (_from is { } from) Draw(new Rect(from, e.GetPosition(this))); };
        MouseLeftButtonUp += (_, e) => { if (_from is { } from) Finish(new Rect(from, e.GetPosition(this))); };
        MouseRightButtonUp += (_, _) => Finish(null);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Finish(null); };
        Deactivated += (_, _) => Finish(null);
        Closed += (_, _) => _done.TrySetResult(null);
    }

    /// <summary>The whole screen as PNG and the chosen part of it in pixels. Null if the user backed out.</summary>
    public static Task<(byte[] Png, Int32Rect Area)?> PickAsync()
    {
        Native.GetCursorPos(out var cursor);
        var bounds = Native.ScreenAt(cursor);
        var picker = new ScreenPicker(bounds, Capture(bounds));
        var handle = new WindowInteropHelper(picker).EnsureHandle();
        Native.Place(handle, bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
        picker.Show();
        Native.Place(handle, bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
        Native.BringToFront(handle);
        picker.Activate();
        return picker._done.Task;
    }

    private static byte[] Capture(Native.Rect bounds)
    {
        const uint copy = 0x00CC0020;
        var (width, height) = (bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
        var screen = GetDC(0);
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, width, height);
        try
        {
            var before = SelectObject(memory, bitmap);
            BitBlt(memory, 0, 0, width, height, screen, bounds.Left, bounds.Top, copy);
            SelectObject(memory, before);
            var picture = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
            using var stream = new MemoryStream();
            encoder.Save(stream);
            return stream.ToArray();
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            _ = ReleaseDC(0, screen);
        }
    }

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint window, nint context);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleDC(nint context);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleBitmap(nint context, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint context, nint thing);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(nint to, int x, int y, int width, int height, nint from, int fromX, int fromY, uint operation);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint thing);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint context);

    private void Draw(Rect? chosen)
    {
        var all = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
        _shade.Data = chosen is { } hole ? new CombinedGeometry(GeometryCombineMode.Exclude, all, new RectangleGeometry(hole)) : all;
        _frame.Visibility = chosen is null ? Visibility.Collapsed : Visibility.Visible;
        if (chosen is not { } area) return;
        Canvas.SetLeft(_frame, area.X);
        Canvas.SetTop(_frame, area.Y);
        _frame.Width = area.Width;
        _frame.Height = area.Height;
    }

    private void Finish(Rect? chosen)
    {
        (byte[], Int32Rect)? result = null;
        // A tiny box is a click by mistake.
        if (chosen is { Width: >= 6, Height: >= 6 } area) result = (_screen, ToPixels(area, RenderSize, _bounds.Right - _bounds.Left, _bounds.Bottom - _bounds.Top));
        if (!_done.TrySetResult(result)) return;
        Close();
    }

    /// <summary>
    /// From where the mouse was in the window to the pixels of the picture. They differ on screens set to
    /// 125% and so on.
    /// </summary>
    internal static Int32Rect ToPixels(Rect area, Size window, int width, int height)
    {
        double scaleX = width / window.Width, scaleY = height / window.Height;
        var left = Math.Clamp((int)Math.Floor(area.Left * scaleX), 0, width - 1);
        var top = Math.Clamp((int)Math.Floor(area.Top * scaleY), 0, height - 1);
        return new Int32Rect(left, top,
            Math.Clamp((int)Math.Ceiling(area.Width * scaleX), 1, width - left), Math.Clamp((int)Math.Ceiling(area.Height * scaleY), 1, height - top));
    }
}
