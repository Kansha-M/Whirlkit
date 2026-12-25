using System.Windows.Media;

namespace Whirlkit.Ui;

internal enum Surface { Aubergine, Ink, Cream }

/// <summary>The colours in use. Everything that draws asks here, so a change shows the next time it draws.</summary>
internal static class Theme
{
    public const string Marigold = "#FFB32C";

    /// <summary>Offered in Settings. Any other colour can be typed.</summary>
    public static readonly string[] Accents = [Marigold, "#FF8A5C", "#F58FB4", "#A99BFF", "#6FC3FF", "#7FD6A2"];

    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    static Theme() => Apply(Surface.Aubergine, Marigold);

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
        var (plate, blade, off, text, soft, faint, danger) = surface switch
        {
            Surface.Ink => ("#16181D", "#2A2E37", "#1D2026", "#F2F4F7", "#A7AEBA", "#666D79", "#FF7A66"),
            Surface.Cream => ("#EDE3D1", "#FFFCF6", "#F3EBDC", "#2B2233", "#6A5F72", "#A79CA6", "#D8452F"),
            _ => ("#24192E", "#3A2B48", "#2C2037", "#F8F0E3", "#BDADC4", "#7C6B88", "#FF7A66"),
        };

        IsLight = surface == Surface.Cream;
        Plate = Solid(Parse(plate));
        Blade = Solid(Parse(blade));
        BladeOff = Solid(Parse(off));
        Text = Solid(Parse(text));
        TextSoft = Solid(Parse(soft));
        TextOff = Solid(Parse(faint));
        Danger = Solid(Parse(danger));
        var chosen = TryParse(accent) ?? Parse(Marigold);
        Accent = Solid(chosen);
        OnAccent = ReadableOn(chosen);
        var plain = Parse(blade);
        BladeLit = Solid(Color.FromRgb(Mix(plain.R, chosen.R), Mix(plain.G, chosen.G), Mix(plain.B, chosen.B)));

        static byte Mix(byte from, byte to) => (byte)(from + (to - from) * 0.28);
    }

    /// <summary>Reads "#RRGGBB". Null for anything else.</summary>
    public static Color? TryParse(string? text)
    {
        var hex = text?.Trim().TrimStart('#') ?? "";
        return hex.Length == 6 && uint.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var rgb)
            ? Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)
            : null;
    }

    private static Color Parse(string text) => TryParse(text)!.Value;

    /// <summary>Dark or light text, whichever stands out more.</summary>
    private static Brush ReadableOn(Color background)
    {
        var light = 0.2126 * Linear(background.R) + 0.7152 * Linear(background.G) + 0.0722 * Linear(background.B);
        // Above this, near-black has the better contrast ratio of the two.
        return light > 0.18 ? Solid(Parse("#1C1324")) : Solid(Colors.White);

        static double Linear(byte channel)
        {
            var value = channel / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
    }

    private static SolidColorBrush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
