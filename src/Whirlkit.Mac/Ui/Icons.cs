using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Whirlkit.Core;

namespace Whirlkit.Ui;

internal enum Sign { Compress, Reduce, Convert, Pencil, Folder, Box, Clipboard, Wrench, Back, Trash, Text, File, Undo, Crop, TurnLeft, TurnRight, Mirror, Arrow, Square, Pen }

/// <summary>Line drawings on a 24 by 24 field. All but Compress and Pen are from Lucide (ISC licence, see the README).</summary>
internal static class Icons
{
    private static readonly Dictionary<Sign, Geometry> Shapes = [];

    public static Sign Of(WheelIcon icon) => icon switch
    {
        WheelIcon.Compress => Sign.Compress,
        WheelIcon.Reduce => Sign.Reduce,
        WheelIcon.Convert => Sign.Convert,
        WheelIcon.Edit => Sign.Pencil,
        WheelIcon.Organize => Sign.Folder,
        WheelIcon.Pack => Sign.Box,
        WheelIcon.Clipboard => Sign.Clipboard,
        _ => Sign.Wrench,
    };

    /// <param name="x">The middle of the icon.</param>
    public static void Draw(DrawingContext dc, Sign icon, double x, double y, double size, IBrush ink)
    {
        var scale = size / 24;
        var pen = new Pen(ink, 1.7, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        using (dc.PushTransform(Matrix.CreateTranslation(-12, -12) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y)))
            dc.DrawGeometry(null, pen, Shape(icon));
    }

    private static Geometry Shape(Sign icon)
    {
        if (!Shapes.TryGetValue(icon, out var shape)) Shapes[icon] = shape = Geometry.Parse(PathOf(icon));
        return shape;
    }

    private static string PathOf(Sign icon) => icon switch
    {
        // Two arrows pressing on a line.
        Sign.Compress => "M2.5 12h19 M12 1v7.5 M8.5 5 12 8.5 15.5 5 M12 23v-7.5 M8.5 19 12 15.5 15.5 19",
        Sign.Reduce => "M4 14h6v6 M20 10h-6V4 M14 10l7-7 M3 21l7-7",
        Sign.Convert => "M8 3 4 7l4 4 M4 7h16 M16 21l4-4-4-4 M20 17H4",
        Sign.Pencil => "M21.174 6.812a1 1 0 0 0-3.986-3.987L3.842 16.174a2 2 0 0 0-.5.83l-1.321 4.352a.5.5 0 0 0 .623.622l4.353-1.32a2 2 0 0 0 .83-.497z M15 5l4 4",
        Sign.Folder => "M20 20a2 2 0 0 0 2-2V8a2 2 0 0 0-2-2h-7.9a2 2 0 0 1-1.69-.9L9.6 3.9A2 2 0 0 0 7.93 3H4a2 2 0 0 0-2 2v13a2 2 0 0 0 2 2z",
        Sign.Box => "M3 3h18a1 1 0 0 1 1 1v3a1 1 0 0 1-1 1H3a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1z M4 8v11a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8 M10 12h4",
        Sign.Clipboard => "M9 2h6a1 1 0 0 1 1 1v2a1 1 0 0 1-1 1H9a1 1 0 0 1-1-1V3a1 1 0 0 1 1-1z M16 4h2a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2",
        Sign.Wrench => "M14.7 6.3a1 1 0 0 0 0 1.4l1.6 1.6a1 1 0 0 0 1.4 0l3.77-3.77a6 6 0 0 1-7.94 7.94l-6.91 6.91a2.12 2.12 0 0 1-3-3l6.91-6.91a6 6 0 0 1 7.94-7.94l-3.76 3.76z",
        Sign.Back => "M15 18l-6-6 6-6",
        Sign.Trash => "M3 6h18 M19 6v14c0 1-1 2-2 2H7c-1 0-2-1-2-2V6 M8 6V4c0-1 1-2 2-2h4c1 0 2 1 2 2v2 M10 11v6 M14 11v6",
        Sign.Text => "M12 4v16 M4 7V5a1 1 0 0 1 1-1h14a1 1 0 0 1 1 1v2 M9 20h6",
        Sign.File => "M15 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7z M14 2v4a2 2 0 0 0 2 2h4",
        Sign.Undo => "M9 14 4 9l5-5 M4 9h10.5a5.5 5.5 0 0 1 0 11H11",
        Sign.Crop => "M6 2v14a2 2 0 0 0 2 2h14 M18 22V8a2 2 0 0 0-2-2H2",
        Sign.TurnLeft => "M3 12a9 9 0 1 0 9-9 9.75 9.75 0 0 0-6.74 2.74L3 8 M3 3v5h5",
        Sign.TurnRight => "M21 12a9 9 0 1 1-9-9c2.52 0 4.93 1 6.74 2.74L21 8 M21 3v5h-5",
        Sign.Mirror => "M3 7l5 5-5 5V7 M21 7l-5 5 5 5V7 M12 20v2 M12 14v2 M12 8v2 M12 2v2",
        Sign.Arrow => "M7 7h10v10 M7 17 17 7",
        Sign.Square => "M5 3h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z",
        _ => "M3 17c3-9 6-9 6-4s3 5 5 1 4-5 7-4",
    };
}

/// <summary>An icon as part of a window.</summary>
internal sealed class IconView : Control
{
    public static readonly StyledProperty<IBrush> InkProperty = AvaloniaProperty.Register<IconView, IBrush>(nameof(Ink), Paint.Text);

    private readonly Sign _icon;

    static IconView() => AffectsRender<IconView>(InkProperty);

    public IconView(Sign icon, double size, IBrush? ink = null)
    {
        _icon = icon;
        Width = Height = size;
        Ink = ink ?? Paint.Text;
    }

    public IBrush Ink
    {
        get => GetValue(InkProperty);
        set => SetValue(InkProperty, value);
    }

    public override void Render(DrawingContext dc) => Icons.Draw(dc, _icon, Bounds.Width / 2, Bounds.Height / 2, Math.Min(Bounds.Width, Bounds.Height), Ink);
}
