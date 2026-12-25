using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Whirlkit.Core;
using Whirlkit.Ui;

namespace Whirlkit.Photo;

internal enum EditTool { None, Crop, Arrow, Box, Pen, Text }

/// <summary>Shows the photo and turns mouse movements into a crop frame or a mark.</summary>
internal sealed class PhotoSurface : FrameworkElement
{
    /// <summary>Drawing a huge photo again for every mouse movement would be slow, and nobody can see the difference.</summary>
    private const int ShownSide = 2200;

    private const double Room = 14;

    private BitmapSource _photo = null!;
    private BitmapSource _shown = null!;
    private List<Point> _points = [];
    private EditTool _tool;

    public PhotoSurface()
    {
        ClipToBounds = true;
        Focusable = false;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    /// <summary>A mark was finished.</summary>
    public event Action<Mark>? Drawn;

    /// <summary>The user clicked where text should go: from 0 to 1 on the photo, and the place on this element.</summary>
    public event Action<Point, Point>? TextWanted;

    public Color Colour { get; set; }

    /// <summary>See <see cref="Mark"/>.</summary>
    public double LineSize { get; set; }

    public CropFrame? Frame { get; private set; }

    public BitmapSource Photo
    {
        get => _photo;
        set
        {
            _photo = value;
            var scale = Math.Min(1, (double)ShownSide / Math.Max(value.PixelWidth, value.PixelHeight));
            _shown = scale < 1 ? new WriteableBitmap(new TransformedBitmap(value, new ScaleTransform(scale, scale))) : value;
            if (_shown.CanFreeze) _shown.Freeze();
            // The old frame belongs to the old shape.
            Tool = _tool;
        }
    }

    public EditTool Tool
    {
        get => _tool;
        set
        {
            _tool = value;
            _points = [];
            Frame = value == EditTool.Crop ? new CropFrame(_photo.PixelWidth, _photo.PixelHeight) : null;
            Cursor = value is EditTool.None or EditTool.Crop ? Cursors.Arrow : value == EditTool.Text ? Cursors.IBeam : Cursors.Cross;
            InvalidateVisual();
        }
    }

    public void SetRatio(double? ratio)
    {
        Frame?.SetRatio(ratio);
        InvalidateVisual();
    }

    /// <summary>Where the photo is on this element.</summary>
    public Rect Area
    {
        get
        {
            var scale = Math.Min((RenderSize.Width - 2 * Room) / _photo.PixelWidth, (RenderSize.Height - 2 * Room) / _photo.PixelHeight);
            // A tiny picture is not blown up more than a little.
            scale = Math.Clamp(scale, 0.001, 3);
            var size = new Size(_photo.PixelWidth * scale, _photo.PixelHeight * scale);
            return new Rect(new Point((RenderSize.Width - size.Width) / 2, (RenderSize.Height - size.Height) / 2), size);
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        // Also makes the empty space around the photo take part in mouse movements.
        dc.DrawRectangle(Theme.BladeOff, null, new Rect(RenderSize));
        var area = Area;
        dc.DrawImage(_shown, area);
        if (Frame is { } frame) DrawFrame(dc, area, frame);
        else if (Current() is { } mark) mark.Draw(dc, area);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var place = e.GetPosition(this);
        if (_tool == EditTool.None) return;
        e.Handled = true;
        if (_tool == EditTool.Text)
        {
            if (Area.Contains(place)) TextWanted?.Invoke(OnPhoto(place), place);
            return;
        }

        CaptureMouse();
        if (Frame is { } frame)
        {
            var (x, y) = InPixels(place);
            frame.Begin(frame.Hit(x, y, Reach), x, y);
            return;
        }

        _points = [OnPhoto(place)];
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var place = e.GetPosition(this);
        if (Frame is { } frame)
        {
            var (x, y) = InPixels(place);
            if (IsMouseCaptured)
            {
                frame.DragTo(x, y);
                InvalidateVisual();
            }
            else
            {
                Cursor = frame.Hit(x, y, Reach) switch
                {
                    CropGrip.Inside => Cursors.SizeAll,
                    CropGrip.Left or CropGrip.Right => Cursors.SizeWE,
                    CropGrip.Top or CropGrip.Bottom => Cursors.SizeNS,
                    CropGrip.Left | CropGrip.Top or CropGrip.Right | CropGrip.Bottom => Cursors.SizeNWSE,
                    CropGrip.None => Cursors.Arrow,
                    _ => Cursors.SizeNESW,
                };
            }

            return;
        }

        if (!IsMouseCaptured || _points.Count == 0) return;
        var point = OnPhoto(place);
        if (_tool == EditTool.Pen) _points.Add(point);
        else _points = [_points[0], point];
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!IsMouseCaptured) return;
        ReleaseMouseCapture();
        if (Frame is not null) return;
        var mark = Current();
        _points = [];
        InvalidateVisual();
        // Without a drag there is no arrow or box.
        if (mark is null || (mark.Kind != MarkKind.Pen && (mark.Points.Count < 2 || (mark.Points[0] - mark.Points[1]).Length < 0.005))) return;
        Drawn?.Invoke(mark);
    }

    private double Reach => 12 / (Area.Width / _photo.PixelWidth);

    private Mark? Current() => _points.Count == 0 ? null : new Mark(_tool switch
    {
        EditTool.Arrow => MarkKind.Arrow,
        EditTool.Box => MarkKind.Box,
        _ => MarkKind.Pen,
    }, [.. _points], Colour, LineSize);

    private Point OnPhoto(Point place)
    {
        var area = Area;
        return new Point(Math.Clamp((place.X - area.X) / area.Width, 0, 1), Math.Clamp((place.Y - area.Y) / area.Height, 0, 1));
    }

    private (double X, double Y) InPixels(Point place)
    {
        var area = Area;
        return ((place.X - area.X) / area.Width * _photo.PixelWidth, (place.Y - area.Y) / area.Height * _photo.PixelHeight);
    }

    private void DrawFrame(DrawingContext dc, Rect area, CropFrame frame)
    {
        var scale = area.Width / _photo.PixelWidth;
        var kept = new Rect(area.X + frame.Left * scale, area.Y + frame.Top * scale, (frame.Right - frame.Left) * scale, (frame.Bottom - frame.Top) * scale);
        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)), null,
            new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(area), new RectangleGeometry(kept)));

        // Thirds help to place a face or the horizon.
        var thin = new Pen(new SolidColorBrush(Color.FromArgb(110, 255, 255, 255)), 1);
        foreach (var third in new[] { 1 / 3.0, 2 / 3.0 })
        {
            dc.DrawLine(thin, new Point(kept.X + kept.Width * third, kept.Top), new Point(kept.X + kept.Width * third, kept.Bottom));
            dc.DrawLine(thin, new Point(kept.Left, kept.Y + kept.Height * third), new Point(kept.Right, kept.Y + kept.Height * third));
        }

        dc.DrawRectangle(null, new Pen(Brushes.White, 1.5), kept);
        foreach (var x in new[] { kept.Left, kept.Left + kept.Width / 2, kept.Right })
            foreach (var y in new[] { kept.Top, kept.Top + kept.Height / 2, kept.Bottom })
                if (x != kept.Left + kept.Width / 2 || y != kept.Top + kept.Height / 2)
                    dc.DrawEllipse(Theme.Accent, new Pen(Brushes.White, 1.5), new Point(x, y), 6, 6);
    }
}
