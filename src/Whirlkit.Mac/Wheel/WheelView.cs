using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Whirlkit.Core;
using Whirlkit.Ui;

namespace Whirlkit.Wheel;

/// <summary>Draws the wheel. It holds no rules of its own: <see cref="WheelState"/> decides what is open.</summary>
internal sealed class WheelView : Control
{
    public const double Diameter = 2 * (WheelGeometry.OptionOuter + 16);

    private readonly HubText _hub;

    /// <summary>Both go from 0 to 1: while the wheel turns into place, and while options slide out.</summary>
    private double _spin = 1, _reveal = 1;

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private (double Start, double Length)? _spinning, _revealing;
    private bool _moving;

    public WheelView(WheelState state, HubText hub)
    {
        State = state;
        _hub = hub;
        Width = Height = Diameter;
    }

    public WheelState State { get; }

    /// <summary>Off when the user asked the Mac for less motion.</summary>
    public bool Animated { get; init; } = true;

    public void AnimateOpen() => Animate(ref _spinning, 180);

    public void AnimateOptions() => Animate(ref _revealing, 90);

    public WheelHit HitTest(Point point) => WheelGeometry.HitTest(
        point.X - Diameter / 2, point.Y - Diameter / 2, State.Slices.Count, State.Slice, State.Options.Count);

    public override void Render(DrawingContext dc)
    {
        const double centre = Diameter / 2;
        // Makes the see-through parts take part in mouse movements too.
        dc.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        var size = 0.86 + 0.14 * _spin;
        using (dc.PushOpacity(Math.Min(1, _spin * 1.4)))
        using (dc.PushTransform(Matrix.CreateScale(size, size) * Matrix.CreateRotation(-24 * (1 - _spin) * Math.PI / 180) * Matrix.CreateTranslation(centre, centre)))
        {
            if (State.Options.Count > 0) DrawOptions(dc);
            DrawShadow(dc);
            dc.DrawEllipse(Paint.Plate, null, default, WheelGeometry.SliceOuter + 6, WheelGeometry.SliceOuter + 6);
            for (var i = 0; i < State.Slices.Count; i++) DrawSlice(dc, i);
            DrawHub(dc);
        }
    }

    private static void DrawShadow(DrawingContext dc)
    {
        const double radius = WheelGeometry.SliceOuter + 22;
        const double edge = (WheelGeometry.SliceOuter - 4) / radius;
        var brush = new RadialGradientBrush
        {
            GradientStops = { new GradientStop(Color.FromArgb(90, 0, 0, 0), edge), new GradientStop(Color.FromArgb(0, 0, 0, 0), 1) },
        };
        dc.DrawEllipse(brush, null, new Point(0, 3), radius, radius);
    }

    private void DrawSlice(DrawingContext dc, int index)
    {
        var slice = State.Slices[index];
        var count = State.Slices.Count;
        var middle = WheelGeometry.SliceCentre(index, count);
        var half = 180.0 / count;
        // With a slice clicked open, that one keeps its colour and the one under the mouse only gets a hint of it.
        var active = slice.Enabled && index == (State.Pinned ? State.Slice : State.Lit);
        var passing = slice.Enabled && State.Pinned && index == State.Lit && !active;

        var fill = active ? Paint.Accent : passing ? Paint.BladeLit : slice.Enabled ? Paint.Blade : Paint.BladeOff;
        DrawBlade(dc, fill, middle - half, middle + half, WheelGeometry.SliceInner, WheelGeometry.SliceOuter);

        var ink = active ? Paint.OnAccent : slice.Enabled ? Paint.Text : Paint.TextOff;
        var (x, y) = WheelGeometry.PointAt(middle, (WheelGeometry.SliceInner + WheelGeometry.SliceOuter) / 2 + 2);
        Icons.Draw(dc, Icons.Of(slice.Icon), x, y - 12, 23, ink);
        DrawText(dc, slice.Label, x, y + 14, 13.5, ink, FontWeight.SemiBold);
    }

    private void DrawOptions(DrawingContext dc)
    {
        var options = State.Options;
        var slide = -14 * (1 - _reveal);
        var half = WheelGeometry.OptionSpan(options.Count) / 2;
        using var fading = dc.PushOpacity(_reveal);

        double Centre(int option) => WheelGeometry.OptionCentre(State.Slice, State.Slices.Count, option, options.Count);

        DrawBlade(dc, Paint.Plate, Centre(0) - half - 1.5, Centre(options.Count - 1) + half + 1.5,
            WheelGeometry.SliceOuter - 12 + slide, WheelGeometry.OptionOuter + 6 + slide, gap: 0);

        for (var i = 0; i < options.Count; i++)
        {
            var enabled = options[i].Enabled;
            var active = i == State.Option && enabled;
            var (x, y) = WheelGeometry.PointAt(Centre(i), (WheelGeometry.OptionInner + WheelGeometry.OptionOuter) / 2 + slide);
            DrawBlade(dc, active ? Paint.Accent : enabled ? Paint.Blade : Paint.BladeOff, Centre(i) - half, Centre(i) + half,
                WheelGeometry.OptionInner + slide, WheelGeometry.OptionOuter + slide);
            var ink = active ? Paint.OnAccent : enabled ? Paint.Text : Paint.TextOff;
            var soft = active ? Paint.OnAccent : enabled ? Paint.TextSoft : Paint.TextOff;
            DrawText(dc, options[i].Label, x, y - 8, 13.5, ink, FontWeight.SemiBold);
            DrawText(dc, options[i].Detail, x, y + 9, 11, soft);
        }
    }

    private void DrawHub(DrawingContext dc)
    {
        const double width = 2 * WheelGeometry.HubRadius - 24;
        if (State.Lit >= 0)
        {
            DrawText(dc, State.Slices[State.Lit].Hint, 0, State.Pinned ? -8 : 0, 13, Paint.Text, FontWeight.SemiBold, width, State.Pinned ? 3 : 4);
            if (State.Pinned) DrawText(dc, "← Back", 0, 38, 12.5, Paint.TextSoft, FontWeight.SemiBold);
            return;
        }

        DrawText(dc, _hub.Title, 0, -9, 13.5, Paint.Text, FontWeight.SemiBold, width, 2);
        DrawText(dc, _hub.Detail, 0, 20, 11, Paint.TextSoft, width: width);
    }

    /// <summary>One curved cell. The round pen softens the corners.</summary>
    private static void DrawBlade(DrawingContext dc, IBrush fill, double from, double to, double inner, double outer, double gap = 5)
    {
        const double corner = 5;
        inner += corner;
        outer -= corner;
        var shape = new StreamGeometry();
        using (var path = shape.Open())
        {
            path.BeginFigure(Edge(from, inner, 1), isFilled: true);
            foreach (var point in Side(from, inner, outer, 1).Concat(Rim(outer, 1)).Concat(Side(to, outer, inner, -1)).Concat(Rim(inner, -1)))
                path.LineTo(point);
            path.EndFigure(isClosed: true);
        }

        dc.DrawGeometry(fill, new Pen(fill, corner * 2, lineJoin: PenLineJoin.Round), shape);

        Point Edge(double degrees, double radius, int inward)
        {
            var (x, y) = WheelGeometry.PointAt(degrees + inward * (gap / 2 + corner) / radius * 180 / Math.PI, radius);
            return new Point(x, y);
        }

        IEnumerable<Point> Side(double degrees, double start, double end, int inward) =>
            Enumerable.Range(0, 9).Select(i => Edge(degrees, start + (end - start) * i / 8, inward));

        IEnumerable<Point> Rim(double radius, int direction)
        {
            var (start, end) = direction > 0 ? (from, to) : (to, from);
            var inset = direction * (gap / 2 + corner) / radius * 180 / Math.PI;
            // A point every two degrees looks round, however long the rim is.
            var steps = Math.Max(1, (int)Math.Ceiling(Math.Abs(end - start) / 2));
            for (var i = 0; i <= steps; i++)
            {
                var (x, y) = WheelGeometry.PointAt(start + inset + (end - start - 2 * inset) * i / steps, radius);
                yield return new Point(x, y);
            }
        }
    }

    private static void DrawText(DrawingContext dc, string text, double x, double y, double size, IBrush brush,
        FontWeight weight = FontWeight.Normal, double width = 0, int lines = 1)
    {
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(Paint.Font, weight: weight), size, brush);
        if (width > 0)
        {
            formatted.TextAlignment = TextAlignment.Center;
            formatted.MaxTextWidth = width;
            formatted.MaxLineCount = lines;
            formatted.Trimming = TextTrimming.CharacterEllipsis;
            dc.DrawText(formatted, new Point(x - width / 2, y - formatted.Height / 2));
        }
        else
        {
            dc.DrawText(formatted, new Point(x - formatted.Width / 2, y - formatted.Height / 2));
        }
    }

    private void Animate(ref (double, double)? motion, double milliseconds)
    {
        if (!Animated) return;
        motion = (_clock.Elapsed.TotalMilliseconds, milliseconds);
        Move();
        if (!_moving) NextFrame();
    }

    private void NextFrame()
    {
        _moving = _spinning is not null || _revealing is not null;
        if (!_moving) return;
        if (TopLevel.GetTopLevel(this) is { } window) window.RequestAnimationFrame(_ => { Move(); NextFrame(); });
        else
        {
            _spinning = _revealing = null;
            Move();
            _moving = false;
        }
    }

    private void Move()
    {
        var now = _clock.Elapsed.TotalMilliseconds;
        _spin = Progress(ref _spinning);
        _reveal = Progress(ref _revealing);
        InvalidateVisual();

        double Progress(ref (double Start, double Length)? motion)
        {
            if (motion is not { } going) return 1;
            var part = (now - going.Start) / going.Length;
            if (part >= 1) motion = null;
            // Fast at first, gentle at the end.
            return part >= 1 ? 1 : 1 - Math.Pow(1 - part, 3);
        }
    }
}
