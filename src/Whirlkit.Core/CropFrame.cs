namespace Whirlkit.Core;

[Flags]
public enum CropGrip
{
    None = 0,
    Left = 1,
    Top = 2,
    Right = 4,
    Bottom = 8,
    /// <summary>The inside: moves the whole frame.</summary>
    Inside = 16,
}

/// <summary>The rectangle that says what stays when a photo is cropped. Works in the photo's own pixels.</summary>
public sealed class CropFrame
{
    private const double Smallest = 16;
    private readonly double _width;
    private readonly double _height;
    private (double X, double Y, double Left, double Top, double Right, double Bottom) _start;
    private CropGrip _grip;

    public CropFrame(double width, double height) => (_width, _height, Right, Bottom) = (width, height, width, height);

    public double Left { get; private set; }
    public double Top { get; private set; }
    public double Right { get; private set; }
    public double Bottom { get; private set; }

    /// <summary>Width divided by height, or null for any shape.</summary>
    public double? Ratio { get; private set; }

    public bool IsWhole => Left <= 0.5 && Top <= 0.5 && Right >= _width - 0.5 && Bottom >= _height - 0.5;

    /// <summary>Takes the biggest frame of this shape, in the middle of the photo.</summary>
    public void SetRatio(double? ratio)
    {
        Ratio = ratio;
        var (w, h) = (_width, _height);
        if (ratio is { } shape) (w, h) = _width / _height > shape ? (_height * shape, _height) : (_width, _width / shape);
        (Left, Top) = ((_width - w) / 2, (_height - h) / 2);
        (Right, Bottom) = (Left + w, Top + h);
    }

    /// <param name="reach">How far beside an edge still counts as on it.</param>
    public CropGrip Hit(double x, double y, double reach)
    {
        if (x < Left - reach || x > Right + reach || y < Top - reach || y > Bottom + reach) return CropGrip.None;
        var grip = CropGrip.None;
        // In a very small frame both edges are near. Take the closer one.
        if (Math.Abs(x - Left) <= reach || Math.Abs(x - Right) <= reach)
            grip |= Math.Abs(x - Left) < Math.Abs(x - Right) ? CropGrip.Left : CropGrip.Right;
        if (Math.Abs(y - Top) <= reach || Math.Abs(y - Bottom) <= reach)
            grip |= Math.Abs(y - Top) < Math.Abs(y - Bottom) ? CropGrip.Top : CropGrip.Bottom;
        return grip == CropGrip.None ? CropGrip.Inside : grip;
    }

    public void Begin(CropGrip grip, double x, double y)
    {
        _grip = grip;
        _start = (x, y, Left, Top, Right, Bottom);
    }

    public void DragTo(double x, double y)
    {
        if (_grip == CropGrip.None) return;
        if (_grip == CropGrip.Inside)
        {
            var (w, h) = (_start.Right - _start.Left, _start.Bottom - _start.Top);
            Left = Math.Clamp(_start.Left + x - _start.X, 0, _width - w);
            Top = Math.Clamp(_start.Top + y - _start.Y, 0, _height - h);
            (Right, Bottom) = (Left + w, Top + h);
            return;
        }

        if (Ratio is { } ratio)
        {
            DragWithRatio(x, y, ratio);
            return;
        }

        if (_grip.HasFlag(CropGrip.Left)) Left = Math.Clamp(x, 0, _start.Right - Smallest);
        if (_grip.HasFlag(CropGrip.Right)) Right = Math.Clamp(x, _start.Left + Smallest, _width);
        if (_grip.HasFlag(CropGrip.Top)) Top = Math.Clamp(y, 0, _start.Bottom - Smallest);
        if (_grip.HasFlag(CropGrip.Bottom)) Bottom = Math.Clamp(y, _start.Top + Smallest, _height);
    }

    /// <summary>The opposite corner stays put. When only one side is pulled, the other two grow evenly.</summary>
    private void DragWithRatio(double x, double y, double ratio)
    {
        bool left = _grip.HasFlag(CropGrip.Left), right = _grip.HasFlag(CropGrip.Right), top = _grip.HasFlag(CropGrip.Top), bottom = _grip.HasFlag(CropGrip.Bottom);
        var (middleX, middleY) = ((_start.Left + _start.Right) / 2, (_start.Top + _start.Bottom) / 2);

        // The room there is, and the size that was asked for, in each direction.
        var roomX = left ? _start.Right : right ? _width - _start.Left : 2 * Math.Min(middleX, _width - middleX);
        var roomY = top ? _start.Bottom : bottom ? _height - _start.Top : 2 * Math.Min(middleY, _height - middleY);
        var askedX = left ? _start.Right - x : right ? x - _start.Left : 0;
        var askedY = top ? _start.Bottom - y : bottom ? y - _start.Top : 0;

        var w = Math.Max(askedX, askedY * ratio);
        w = Math.Min(w, Math.Min(roomX, roomY * ratio));
        w = Math.Max(w, Math.Max(Smallest, Smallest * ratio));
        var h = w / ratio;
        (Left, Right) = left ? (_start.Right - w, _start.Right) : right ? (_start.Left, _start.Left + w) : (middleX - w / 2, middleX + w / 2);
        (Top, Bottom) = top ? (_start.Bottom - h, _start.Bottom) : bottom ? (_start.Top, _start.Top + h) : (middleY - h / 2, middleY + h / 2);
    }
}
