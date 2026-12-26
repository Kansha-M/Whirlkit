using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Whirlkit.Core;
using Whirlkit.Ui;

namespace Whirlkit.Photo;

internal enum EditTool { None, Crop, Arrow, Box, Pen, Text }

/// <summary>Shows the photo and turns mouse movements into a crop frame or a mark.</summary>
internal sealed class PhotoSurface : Control
{
    /// <summary>Drawing a huge photo again for every mouse movement would be slow, and nobody can see the difference.</summary>
    private const int ShownSide = 2600;

    private const double Room = 14;

    private Pixels _photo = null!;
    private Bitmap _shown = null!;
    private List<Point> _points = [];
    private EditTool _tool;
    private bool _dragging;

    public PhotoSurface()
    {
        ClipToBounds = true;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);
    }

    /// <summary>A mark was finished.</summary>
    public event Action<Mark>? Drawn;

    /// <summary>The user clicked where text should go: from 0 to 1 on the photo, and the place on this element.</summary>
    public event Action<Point, Point>? TextWanted;

    public Color Colour { get; set; }

    /// <summary>See <see cref="Mark"/>.</summary>
    public double LineSize { get; set; }

    public CropFrame? Frame { get; private set; }

    public Pixels Photo
    {
        get => _photo;
        set
        {
            _photo = value;
            var whole = PhotoBitmap.Show(value);
            var scale = Math.Min(1, (double)ShownSide / Math.Max(value.Width, value.Height));
            if (scale < 1)
            {
                _shown = whole.CreateScaledBitmap(new PixelSize(Math.Max(1, (int)(value.Width * scale)), Math.Max(1, (int)(value.Height * scale))), BitmapInterpolationMode.HighQuality);
                whole.Dispose();
            }
            else
            {
                _shown = whole;
            }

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
            Frame = value == EditTool.Crop ? new CropFrame(_photo.Width, _photo.Height) : null;
            Cursor = new Cursor(value is EditTool.None or EditTool.Crop ? StandardCursorType.Arrow : value == EditTool.Text ? StandardCursorType.Ibeam : StandardCursorType.Cross);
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
            var scale = Math.Min((Bounds.Width - 2 * Room) / _photo.Width, (Bounds.Height - 2 * Room) / _photo.Height);
            // A tiny picture is not blown up more than a little.
            scale = Math.Clamp(scale, 0.001, 3);
            var size = new Size(_photo.Width * scale, _photo.Height * scale);
            return new Rect(new Point((Bounds.Width - size.Width) / 2, (Bounds.Height - size.Height) / 2), size);
        }
    }

    public override void Render(DrawingContext dc)
    {
        // Also makes the empty space around the photo take part in mouse movements.
        dc.FillRectangle(Paint.BladeOff, new Rect(Bounds.Size));
        var area = Area;
        dc.DrawImage(_shown, area);
        if (Frame is { } frame) DrawFrame(dc, area, frame);
        else if (Current() is { } mark) mark.Draw(dc, area);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var place = e.GetPosition(this);
        if (_tool == EditTool.None || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        if (_tool == EditTool.Text)
        {
            if (Area.Contains(place)) TextWanted?.Invoke(OnPhoto(place), place);
            return;
        }

        _dragging = true;
        e.Pointer.Capture(this);
        if (Frame is { } frame)
        {
            var (x, y) = InPixels(place);
            frame.Begin(frame.Hit(x, y, Reach), x, y);
            return;
        }

        _points = [OnPhoto(place)];
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var place = e.GetPosition(this);
        if (Frame is { } frame)
        {
            var (x, y) = InPixels(place);
            if (_dragging)
            {
                frame.DragTo(x, y);
                InvalidateVisual();
            }
            else
            {
                Cursor = new Cursor(frame.Hit(x, y, Reach) switch
                {
                    CropGrip.Inside => StandardCursorType.SizeAll,
                    CropGrip.Left or CropGrip.Right => StandardCursorType.SizeWestEast,
                    CropGrip.Top or CropGrip.Bottom => StandardCursorType.SizeNorthSouth,
                    CropGrip.Left | CropGrip.Top => StandardCursorType.TopLeftCorner,
                    CropGrip.Right | CropGrip.Bottom => StandardCursorType.BottomRightCorner,
                    CropGrip.Right | CropGrip.Top => StandardCursorType.TopRightCorner,
                    CropGrip.Left | CropGrip.Bottom => StandardCursorType.BottomLeftCorner,
                    _ => StandardCursorType.Arrow,
                });
            }

            return;
        }

        if (!_dragging || _points.Count == 0) return;
        var point = OnPhoto(place);
        if (_tool == EditTool.Pen) _points.Add(point);
        else _points = [_points[0], point];
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragging) return;
        _dragging = false;
        e.Pointer.Capture(null);
        if (Frame is not null) return;
        var mark = Current();
        _points = [];
        InvalidateVisual();
        // Without a drag there is no arrow or box.
        if (mark is null || (mark.Kind != MarkKind.Pen && (mark.Points.Count < 2 || ((Vector)(mark.Points[0] - mark.Points[1])).Length < 0.005))) return;
        Drawn?.Invoke(mark);
    }

    private double Reach => 12 / (Area.Width / _photo.Width);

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
        return ((place.X - area.X) / area.Width * _photo.Width, (place.Y - area.Y) / area.Height * _photo.Height);
    }

    private void DrawFrame(DrawingContext dc, Rect area, CropFrame frame)
    {
        var scale = area.Width / _photo.Width;
        var kept = new Rect(area.X + frame.Left * scale, area.Y + frame.Top * scale, (frame.Right - frame.Left) * scale, (frame.Bottom - frame.Top) * scale);
        var shade = Paint.Solid(Color.FromArgb(150, 0, 0, 0));
        dc.FillRectangle(shade, new Rect(area.X, area.Y, area.Width, kept.Y - area.Y));
        dc.FillRectangle(shade, new Rect(area.X, kept.Bottom, area.Width, area.Bottom - kept.Bottom));
        dc.FillRectangle(shade, new Rect(area.X, kept.Y, kept.X - area.X, kept.Height));
        dc.FillRectangle(shade, new Rect(kept.Right, kept.Y, area.Right - kept.Right, kept.Height));

        // Thirds help to place a face or the horizon.
        var thin = new Pen(Paint.Solid(Color.FromArgb(110, 255, 255, 255)), 1);
        foreach (var third in new[] { 1 / 3.0, 2 / 3.0 })
        {
            dc.DrawLine(thin, new Point(kept.X + kept.Width * third, kept.Top), new Point(kept.X + kept.Width * third, kept.Bottom));
            dc.DrawLine(thin, new Point(kept.Left, kept.Y + kept.Height * third), new Point(kept.Right, kept.Y + kept.Height * third));
        }

        var white = new Pen(Brushes.White, 1.5);
        dc.DrawRectangle(null, white, kept);
        foreach (var x in new[] { 0, 0.5, 1 })
            foreach (var y in new[] { 0, 0.5, 1 })
                if (x != 0.5 || y != 0.5)
                    dc.DrawEllipse(Paint.Accent, white, new Point(kept.X + kept.Width * x, kept.Y + kept.Height * y), 6, 6);
    }
}
