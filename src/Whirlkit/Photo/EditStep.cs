using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Whirlkit.Ui;

namespace Whirlkit.Photo;

internal enum MarkKind { Arrow, Box, Pen, Text }

/// <summary>Something drawn on a photo.</summary>
/// <param name="Points">Places on the photo from 0 to 1, so they fit a photo of any size.</param>
/// <param name="Size">The line's thickness as a part of the photo's longest side.</param>
internal sealed record Mark(MarkKind Kind, IReadOnlyList<Point> Points, Color Colour, double Size, string Text = "")
{
    /// <summary>Draws it over a photo that fills <paramref name="photo"/>. The same code draws the preview and the saved file.</summary>
    public void Draw(DrawingContext dc, Rect photo)
    {
        if (Points.Count == 0) return;
        var thickness = Math.Max(1, Size * Math.Max(photo.Width, photo.Height));
        var brush = new SolidColorBrush(Colour);
        var pen = new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        var points = Points.Select(point => new Point(photo.X + point.X * photo.Width, photo.Y + point.Y * photo.Height)).ToList();
        var (first, last) = (points[0], points[^1]);

        switch (Kind)
        {
            case MarkKind.Box:
                dc.DrawRectangle(null, pen, new Rect(first, last));
                break;
            case MarkKind.Pen:
                var line = new StreamGeometry();
                using (var path = line.Open())
                {
                    path.BeginFigure(first, isFilled: false, isClosed: false);
                    // A single click still leaves a dot.
                    path.PolyLineTo(points.Count == 1 ? [first] : points.Skip(1).ToList(), isStroked: true, isSmoothJoin: true);
                }

                dc.DrawGeometry(null, pen, line);
                break;
            case MarkKind.Arrow:
                DrawArrow(dc, brush, pen, first, last, thickness);
                break;
            case MarkKind.Text:
                dc.DrawText(Words(thickness, brush), first);
                break;
        }
    }

    /// <summary>Text is this much higher than a line of the same size is thick.</summary>
    public const double TextHeight = 6;

    private FormattedText Words(double thickness, Brush brush) => new(Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface(Theme.Font, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), thickness * TextHeight, brush, 1);

    private static void DrawArrow(DrawingContext dc, Brush brush, Pen pen, Point from, Point to, double thickness)
    {
        var way = to - from;
        if (way.Length < 1) return;
        way.Normalize();
        var side = new Vector(-way.Y, way.X);
        var head = thickness * 4.5;
        var neck = to - way * head;
        // The line stops inside the head, or its round end would stick out at the tip.
        if ((to - from).Length > head) dc.DrawLine(pen, from, neck + way * thickness * 0.5);
        var tip = new StreamGeometry();
        using (var path = tip.Open())
        {
            path.BeginFigure(to, isFilled: true, isClosed: true);
            path.LineTo(neck + side * head * 0.55, true, true);
            path.LineTo(neck - side * head * 0.55, true, true);
        }

        dc.DrawGeometry(brush, new Pen(brush, thickness * 0.4) { LineJoin = PenLineJoin.Round }, tip);
    }
}

/// <summary>One change to a photo. A photo is edited by doing these in order; undo leaves out the last one.</summary>
internal abstract record EditStep
{
    public sealed record Turn(bool Right) : EditStep;

    public sealed record Flip : EditStep;

    /// <param name="Part">What stays, from 0 to 1.</param>
    public sealed record Crop(Rect Part) : EditStep;

    public sealed record Add(Mark Mark) : EditStep;

    public static BitmapSource Apply(BitmapSource photo, IEnumerable<EditStep> steps)
    {
        foreach (var step in steps) photo = step.Apply(photo);
        return photo;
    }

    public BitmapSource Apply(BitmapSource photo)
    {
        BitmapSource changed = this switch
        {
            Turn(var right) => new TransformedBitmap(photo, new RotateTransform(right ? 90 : -90)),
            Flip => new TransformedBitmap(photo, new ScaleTransform(-1, 1)),
            Crop(var part) => new CroppedBitmap(photo, Pixels(part, photo.PixelWidth, photo.PixelHeight)),
            Add(var mark) => Paint(photo, mark),
            _ => photo,
        };
        // Work the pixels out now. Otherwise every step would be done again each time the photo is shown.
        var done = changed as RenderTargetBitmap ?? (BitmapSource)new WriteableBitmap(changed);
        done.Freeze();
        return done;
    }

    internal static Int32Rect Pixels(Rect part, int width, int height)
    {
        var left = Math.Clamp((int)Math.Round(part.Left * width), 0, width - 1);
        var top = Math.Clamp((int)Math.Round(part.Top * height), 0, height - 1);
        return new Int32Rect(left, top,
            Math.Clamp((int)Math.Round(part.Width * width), 1, width - left), Math.Clamp((int)Math.Round(part.Height * height), 1, height - top));
    }

    private static RenderTargetBitmap Paint(BitmapSource photo, Mark mark)
    {
        var area = new Rect(0, 0, photo.PixelWidth, photo.PixelHeight);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(photo, area);
            mark.Draw(dc, area);
        }

        var painted = new RenderTargetBitmap(photo.PixelWidth, photo.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        painted.Render(visual);
        return painted;
    }
}
