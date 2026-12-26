using System.Globalization;

namespace Whirlkit.Core;

public enum Surface { Aubergine, Ink, Cream }

public readonly record struct Rgb(byte R, byte G, byte B)
{
    /// <summary>Reads "#RRGGBB". Null for anything else.</summary>
    public static Rgb? TryParse(string? text)
    {
        var hex = text?.Trim().TrimStart('#') ?? "";
        return hex.Length == 6 && uint.TryParse(hex, NumberStyles.HexNumber, null, out var rgb) ? new Rgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb) : null;
    }

    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";
}

/// <param name="Plate">Behind everything.</param>
/// <param name="BladeLit">A blade with a little of the highlight colour in it.</param>
/// <param name="OnAccent">Text on top of <paramref name="Accent"/>.</param>
public sealed record Palette(bool IsLight, Rgb Plate, Rgb Blade, Rgb BladeOff, Rgb BladeLit, Rgb Text, Rgb TextSoft, Rgb TextOff, Rgb Danger, Rgb Accent, Rgb OnAccent)
{
    public const string Marigold = "#FFB32C";

    /// <summary>Offered in Settings. Any other colour can be typed.</summary>
    public static IReadOnlyList<string> Accents { get; } = [Marigold, "#FF8A5C", "#F58FB4", "#A99BFF", "#6FC3FF", "#7FD6A2"];

    public static Palette For(Surface surface, string accent)
    {
        var (plate, blade, off, text, soft, faint, danger) = surface switch
        {
            Surface.Ink => ("#16181D", "#2A2E37", "#1D2026", "#F2F4F7", "#A7AEBA", "#666D79", "#FF7A66"),
            Surface.Cream => ("#EDE3D1", "#FFFCF6", "#F3EBDC", "#2B2233", "#6A5F72", "#A79CA6", "#D8452F"),
            _ => ("#24192E", "#3A2B48", "#2C2037", "#F8F0E3", "#BDADC4", "#7C6B88", "#FF7A66"),
        };
        var chosen = Rgb.TryParse(accent) ?? Parse(Marigold);
        var plain = Parse(blade);
        var lit = new Rgb(Mix(plain.R, chosen.R), Mix(plain.G, chosen.G), Mix(plain.B, chosen.B));
        return new Palette(surface == Surface.Cream, Parse(plate), plain, Parse(off), lit, Parse(text), Parse(soft), Parse(faint), Parse(danger), chosen, ReadableOn(chosen));

        static byte Mix(byte from, byte to) => (byte)(from + (to - from) * 0.28);
    }

    private static Rgb Parse(string text) => Rgb.TryParse(text)!.Value;

    /// <summary>Dark or light text, whichever stands out more.</summary>
    private static Rgb ReadableOn(Rgb background)
    {
        var light = 0.2126 * Linear(background.R) + 0.7152 * Linear(background.G) + 0.0722 * Linear(background.B);
        // Above this, near-black has the better contrast ratio of the two.
        return Parse(light > 0.18 ? "#1C1324" : "#FFFFFF");

        static double Linear(byte channel)
        {
            var value = channel / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
    }
}
