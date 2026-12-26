using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Whirlkit.Core;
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
        var brush = Paint.Solid(Colour);
        var pen = new Pen(brush, thickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        var points = Points.Select(point => new Point(photo.X + point.X * photo.Width, photo.Y + point.Y * photo.Height)).ToList();
        var (first, last) = (points[0], points[^1]);

        switch (Kind)
        {
            case MarkKind.Box:
                dc.DrawRectangle(null, pen, new Rect(first, last).Normalize());
                break;
            case MarkKind.Pen when points.Count == 1:
                // A single click still leaves a dot.
                dc.DrawEllipse(brush, null, first, thickness / 2, thickness / 2);
                break;
            case MarkKind.Pen:
                var line = new StreamGeometry();
                using (var path = line.Open())
                {
                    path.BeginFigure(first, isFilled: false);
                    foreach (var point in points.Skip(1)) path.LineTo(point);
                    path.EndFigure(isClosed: false);
                }

                dc.DrawGeometry(null, pen, line);
                break;
            case MarkKind.Arrow:
                DrawArrow(dc, brush, pen, first, last, thickness);
                break;
            case MarkKind.Text:
                dc.DrawText(new FormattedText(Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface(Paint.Font, weight: FontWeight.Bold), thickness * TextHeight, brush), first);
                break;
        }
    }

    /// <summary>Text is this much higher than a line of the same size is thick.</summary>
    public const double TextHeight = 6;

    private static void DrawArrow(DrawingContext dc, IBrush brush, Pen pen, Point from, Point to, double thickness)
    {
        Vector way = to - from;
        var length = way.Length;
        if (length < 1) return;
        way /= length;
        var side = new Vector(-way.Y, way.X);
        var head = thickness * 4.5;
        var neck = to - way * head;
        // The line stops inside the head, or its round end would stick out at the tip.
        if (length > head) dc.DrawLine(pen, from, neck + way * thickness * 0.5);
        var tip = new StreamGeometry();
        using (var path = tip.Open())
        {
            path.BeginFigure(to, isFilled: true);
            path.LineTo(neck + side * head * 0.55);
            path.LineTo(neck - side * head * 0.55);
            path.EndFigure(isClosed: true);
        }

        dc.DrawGeometry(brush, new Pen(brush, thickness * 0.4, lineJoin: PenLineJoin.Round), tip);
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

    public static Pixels Apply(Pixels photo, IEnumerable<EditStep> steps) => steps.Aggregate(photo, (current, step) => step.Apply(current));

    public Pixels Apply(Pixels photo) => this switch
    {
        Turn(var right) => photo.Turn(right),
        Flip => photo.Flip(),
        Crop(var part) => photo.Crop(part.X, part.Y, part.Width, part.Height),
        Add(var mark) => PhotoBitmap.Paint(photo, mark.Draw),
        _ => photo,
    };
}
