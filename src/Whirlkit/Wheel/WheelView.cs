using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Whirlkit.Core;
using Whirlkit.Ui;

namespace Whirlkit.Wheel;

/// <summary>What the hub says while nothing is highlighted.</summary>
internal sealed record HubText(string Title, string Detail);

/// <summary>Draws the wheel. It holds no rules of its own: <see cref="WheelState"/> decides what is open.</summary>
internal sealed class WheelView : FrameworkElement
{
    public const double Diameter = 2 * (WheelGeometry.OptionOuter + 16);

    private static readonly DependencyProperty SpinProperty = Progress(nameof(Spin));
    private static readonly DependencyProperty RevealProperty = Progress(nameof(Reveal));

    private readonly HubText _hub;

    public WheelView(WheelState state, HubText hub)
    {
        State = state;
        _hub = hub;
        Width = Height = Diameter;
    }

    public WheelState State { get; }

    /// <summary>0 to 1 while the wheel turns into place.</summary>
    private double Spin => (double)GetValue(SpinProperty);

    /// <summary>0 to 1 while options slide out.</summary>
    private double Reveal => (double)GetValue(RevealProperty);

    public void AnimateOpen() => Animate(SpinProperty, 180);

    public void AnimateOptions() => Animate(RevealProperty, 90);

    public WheelHit HitTest(Point point) => WheelGeometry.HitTest(
        point.X - Diameter / 2, point.Y - Diameter / 2, State.Slices.Count, State.Slice, State.Options.Count);

    protected override void OnRender(DrawingContext dc)
    {
        const double centre = Diameter / 2;
        dc.PushOpacity(Math.Min(1, Spin * 1.4));
        dc.PushTransform(new TranslateTransform(centre, centre));
        dc.PushTransform(new RotateTransform(-24 * (1 - Spin)));
        dc.PushTransform(new ScaleTransform(0.86 + 0.14 * Spin, 0.86 + 0.14 * Spin));

        if (State.Options.Count > 0) DrawOptions(dc);
        DrawShadow(dc);
        dc.DrawEllipse(Theme.Plate, null, default, WheelGeometry.SliceOuter + 6, WheelGeometry.SliceOuter + 6);
        for (var i = 0; i < State.Slices.Count; i++) DrawSlice(dc, i);
        DrawHub(dc);

        for (var i = 0; i < 4; i++) dc.Pop();
    }

    private static void DrawShadow(DrawingContext dc)
    {
        const double radius = WheelGeometry.SliceOuter + 22;
        const double edge = (WheelGeometry.SliceOuter - 4) / radius;
        var brush = new RadialGradientBrush(
            [new(Color.FromArgb(90, 0, 0, 0), edge), new(Color.FromArgb(0, 0, 0, 0), 1)]);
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

        var fill = active ? Theme.Accent : passing ? Theme.BladeLit : slice.Enabled ? Theme.Blade : Theme.BladeOff;
        DrawBlade(dc, fill, middle - half, middle + half, WheelGeometry.SliceInner, WheelGeometry.SliceOuter);

        var ink = active ? Theme.OnAccent : slice.Enabled ? Theme.Text : Theme.TextOff;
        var (x, y) = WheelGeometry.PointAt(middle, (WheelGeometry.SliceInner + WheelGeometry.SliceOuter) / 2 + 2);
        DrawIcon(dc, this, slice.Icon, x, y - 12, ink);
        DrawText(dc, slice.Label, x, y + 14, 13.5, ink, FontWeights.SemiBold);
    }

    private void DrawOptions(DrawingContext dc)
    {
        var options = State.Options;
        var slide = -14 * (1 - Reveal);
        var half = WheelGeometry.OptionSpan(options.Count) / 2;
        dc.PushOpacity(Reveal);

        double Centre(int option) => WheelGeometry.OptionCentre(State.Slice, State.Slices.Count, option, options.Count);

        DrawBlade(dc, Theme.Plate, Centre(0) - half - 1.5, Centre(options.Count - 1) + half + 1.5,
            WheelGeometry.SliceOuter - 12 + slide, WheelGeometry.OptionOuter + 6 + slide, gap: 0);

        for (var i = 0; i < options.Count; i++)
        {
            var enabled = options[i].Enabled;
            var active = i == State.Option && enabled;
            var (x, y) = WheelGeometry.PointAt(Centre(i), (WheelGeometry.OptionInner + WheelGeometry.OptionOuter) / 2 + slide);
            DrawBlade(dc, active ? Theme.Accent : enabled ? Theme.Blade : Theme.BladeOff, Centre(i) - half, Centre(i) + half,
                WheelGeometry.OptionInner + slide, WheelGeometry.OptionOuter + slide);
            var ink = active ? Theme.OnAccent : enabled ? Theme.Text : Theme.TextOff;
            var soft = active ? Theme.OnAccent : enabled ? Theme.TextSoft : Theme.TextOff;
            DrawText(dc, options[i].Label, x, y - 8, 13.5, ink, FontWeights.SemiBold);
            DrawText(dc, options[i].Detail, x, y + 9, 11, soft);
        }

        dc.Pop();
    }

    private void DrawHub(DrawingContext dc)
    {
        const double width = 2 * WheelGeometry.HubRadius - 24;
        if (State.Lit >= 0)
        {
            DrawText(dc, State.Slices[State.Lit].Hint, 0, State.Pinned ? -8 : 0, 13, Theme.Text, FontWeights.SemiBold, width: width, lines: State.Pinned ? 3 : 4);
            if (State.Pinned) DrawText(dc, "← Back", 0, 38, 12.5, Theme.TextSoft, FontWeights.SemiBold);
            return;
        }

        DrawText(dc, _hub.Title, 0, -9, 13.5, Theme.Text, FontWeights.SemiBold, width: width, lines: 2);
        DrawText(dc, _hub.Detail, 0, 20, 11, Theme.TextSoft, width: width, lines: 1);
    }

    /// <summary>One curved cell. The round pen softens the corners.</summary>
    private static void DrawBlade(DrawingContext dc, Brush fill, double from, double to, double inner, double outer, double gap = 5)
    {
        const double corner = 5;
        inner += corner;
        outer -= corner;
        var shape = new StreamGeometry();
        using (var path = shape.Open())
        {
            path.BeginFigure(Edge(from, inner, 1), isFilled: true, isClosed: true);
            path.PolyLineTo([.. Side(from, inner, outer, 1), .. Rim(outer, 1), .. Side(to, outer, inner, -1), .. Rim(inner, -1)],
                isStroked: true, isSmoothJoin: true);
        }

        shape.Freeze();
        var pen = new Pen(fill, corner * 2) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        // A translucent fill would show the pen overlapping it, so draw the outline as one shape instead.
        var solid = Geometry.Combine(shape, shape.GetWidenedPathGeometry(pen), GeometryCombineMode.Union, null);
        dc.DrawGeometry(fill, null, solid);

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

    private void DrawText(DrawingContext dc, string text, double x, double y, double size, Brush brush,
        FontWeight? weight = null, FontFamily? font = null, double width = 0, int lines = 1) =>
        DrawText(dc, text, x, y, size, brush, this, weight, font, width, lines);

    private static void DrawText(DrawingContext dc, string text, double x, double y, double size, Brush brush, Visual owner,
        FontWeight? weight = null, FontFamily? font = null, double width = 0, int lines = 1)
    {
        var face = new Typeface(font ?? Theme.Font, FontStyles.Normal, weight ?? FontWeights.Normal, FontStretches.Normal);
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, size, brush,
            VisualTreeHelper.GetDpi(owner).PixelsPerDip)
        {
            TextAlignment = TextAlignment.Center,
            MaxLineCount = lines,
            Trimming = TextTrimming.CharacterEllipsis,
        };
        if (width > 0) formatted.MaxTextWidth = width;
        dc.DrawText(formatted, new Point(x - width / 2, y - formatted.Height / 2));
    }

    /// <param name="owner">What the icon is drawn on, for the sharpness of the screen it is on.</param>
    internal static void DrawIcon(DrawingContext dc, Visual owner, WheelIcon icon, double x, double y, Brush ink)
    {
        if (icon == WheelIcon.Compress)
        {
            // The icon font has no "squeeze" sign: two arrows pressing on a line.
            var pen = new Pen(ink, 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            dc.DrawLine(pen, new Point(x - 9, y), new Point(x + 9, y));
            foreach (var side in new[] { -1, 1 })
            {
                var tip = new Point(x, y + side * 3.5);
                dc.DrawLine(pen, new Point(x, y + side * 10.5), tip);
                dc.DrawLine(pen, new Point(x - 3.5, y + side * 7), tip);
                dc.DrawLine(pen, new Point(x + 3.5, y + side * 7), tip);
            }

            return;
        }

        var glyph = icon switch
        {
            WheelIcon.Reduce => "\uE73F",
            WheelIcon.Convert => "\uE8AB",
            WheelIcon.Edit => "\uE70F",
            WheelIcon.Organize => "\uE8B7",
            WheelIcon.Pack => "\uE7B8",
            WheelIcon.Clipboard => "\uE77F",
            _ => "\uE90F",
        };
        DrawText(dc, glyph, x, y, 22, ink, owner, font: Theme.IconFont);
    }

    private void Animate(DependencyProperty property, int milliseconds)
    {
        // Respect "Animation effects" being off in Windows accessibility settings.
        if (!SystemParameters.ClientAreaAnimation) return;
        BeginAnimation(property, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop,
        });
    }

    private static DependencyProperty Progress(string name) => DependencyProperty.Register(
        name, typeof(double), typeof(WheelView), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
}
