using System.Windows.Media;
using Whirlkit.Core;

namespace Whirlkit.Ui;

/// <summary>The colours in use. Everything that draws asks here, so a change shows the next time it draws.</summary>
internal static class Theme
{
    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    static Theme() => Apply(Surface.Aubergine, Palette.Marigold);

    public static bool IsLight { get; private set; }

    /// <summary>Behind everything.</summary>
    public static Brush Plate { get; private set; } = null!;
    public static Brush Blade { get; private set; } = null!;
    public static Brush BladeOff { get; private set; } = null!;

    /// <summary>A blade with a little of the highlight colour in it.</summary>
    public static Brush BladeLit { get; private set; } = null!;
    public static Brush Text { get; private set; } = null!;
    public static Brush TextSoft { get; private set; } = null!;
    public static Brush TextOff { get; private set; } = null!;
    public static Brush Danger { get; private set; } = null!;
    public static Brush Accent { get; private set; } = null!;

    /// <summary>Text on top of <see cref="Accent"/>.</summary>
    public static Brush OnAccent { get; private set; } = null!;

    public static void Apply(Surface surface, string accent)
    {
        var colours = Palette.For(surface, accent);
        IsLight = colours.IsLight;
        Plate = Solid(colours.Plate);
        Blade = Solid(colours.Blade);
        BladeOff = Solid(colours.BladeOff);
        BladeLit = Solid(colours.BladeLit);
        Text = Solid(colours.Text);
        TextSoft = Solid(colours.TextSoft);
        TextOff = Solid(colours.TextOff);
        Danger = Solid(colours.Danger);
        Accent = Solid(colours.Accent);
        OnAccent = Solid(colours.OnAccent);
    }

    private static SolidColorBrush Solid(Rgb colour)
    {
        var brush = new SolidColorBrush(Color.FromRgb(colour.R, colour.G, colour.B));
        brush.Freeze();
        return brush;
    }
}
