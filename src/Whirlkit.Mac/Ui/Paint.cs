using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Whirlkit.Core;

namespace Whirlkit.Ui;

/// <summary>The colours in use. Everything that draws asks here, so a change shows the next time it draws.</summary>
internal static class Paint
{
    static Paint() => Read(Palette.For(Surface.Aubergine, Palette.Marigold));

    /// <summary>The Mac's own letters. Tests on other systems take what is there.</summary>
    public static FontFamily Font { get; } = OperatingSystem.IsMacOS() ? new FontFamily(".AppleSystemUIFont, Helvetica Neue") : FontFamily.Default;

    public static bool IsLight { get; private set; }
    public static IImmutableSolidColorBrush Plate { get; private set; } = null!;
    public static IImmutableSolidColorBrush Blade { get; private set; } = null!;
    public static IImmutableSolidColorBrush BladeOff { get; private set; } = null!;
    public static IImmutableSolidColorBrush BladeLit { get; private set; } = null!;
    public static IImmutableSolidColorBrush Text { get; private set; } = null!;
    public static IImmutableSolidColorBrush TextSoft { get; private set; } = null!;
    public static IImmutableSolidColorBrush TextOff { get; private set; } = null!;
    public static IImmutableSolidColorBrush Danger { get; private set; } = null!;
    public static IImmutableSolidColorBrush Accent { get; private set; } = null!;
    public static IImmutableSolidColorBrush OnAccent { get; private set; } = null!;

    public static ThemeVariant Variant => IsLight ? ThemeVariant.Light : ThemeVariant.Dark;

    public static void Apply(Surface surface, string accent)
    {
        Read(Palette.For(surface, accent));
        if (Application.Current is not { } app) return;

        app.RequestedThemeVariant = Variant;
        // Buttons, ticks and so on come from Avalonia's Fluent look. Give them our colours.
        foreach (var fluent in app.Styles.OfType<FluentTheme>())
        {
            fluent.Palettes[Variant] = new ColorPaletteResources
            {
                Accent = Accent.Color, RegionColor = Plate.Color, AltHigh = Plate.Color, BaseHigh = Text.Color,
                ChromeMedium = Blade.Color, ChromeMediumLow = Blade.Color, ChromeLow = BladeOff.Color,
            };
        }

        foreach (var state in new[] { "", "PointerOver", "Pressed" })
        {
            app.Resources[$"CheckBoxCheckGlyphForegroundChecked{state}"] = OnAccent;
            app.Resources[$"RadioButtonCheckGlyphFill{state}"] = OnAccent;
            app.Resources[$"AccentButtonForeground{state}"] = OnAccent;
        }
    }

    public static IImmutableSolidColorBrush Solid(Color colour) => new ImmutableSolidColorBrush(colour);

    private static void Read(Palette colours)
    {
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

    private static ImmutableSolidColorBrush Solid(Rgb colour) => new(Color.FromRgb(colour.R, colour.G, colour.B));
}
