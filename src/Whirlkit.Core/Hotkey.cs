namespace Whirlkit.Core;

/// <summary>A global shortcut such as "Ctrl+Alt+W", in the form Windows' RegisterHotKey wants.</summary>
public sealed record Hotkey(uint Modifiers, uint VirtualKey, string Text)
{
    private const uint Alt = 1, Control = 2, Shift = 4, Win = 8;

    public static Hotkey Default { get; } = Parse("Ctrl+Alt+W")!;

    /// <summary>The same shortcut in the words on a Mac's keyboard, such as "Control+Option+W".</summary>
    public string MacText => string.Join('+', Text.Split('+').Select(part => part switch { "Ctrl" => "Control", "Alt" => "Option", "Win" => "Command", _ => part }));

    /// <summary>Returns null when the text is not a usable shortcut.</summary>
    public static Hotkey? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        uint modifiers = 0, key = 0;
        var keyName = "";
        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries))
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL" or "CONTROL": modifiers |= Control; break;
                case "ALT": modifiers |= Alt; break;
                case "SHIFT": modifiers |= Shift; break;
                case "WIN": modifiers |= Win; break;
                case var name when key == 0 && KeyCode(name) is { } code:
                    key = code;
                    keyName = name == "SPACE" ? "Space" : name;
                    break;
                default: return null;
            }
        }

        // Shift alone would swallow ordinary typing.
        if (key == 0 || (modifiers & (Control | Alt | Win)) == 0) return null;

        var names = new List<string>();
        if ((modifiers & Control) != 0) names.Add("Ctrl");
        if ((modifiers & Alt) != 0) names.Add("Alt");
        if ((modifiers & Shift) != 0) names.Add("Shift");
        if ((modifiers & Win) != 0) names.Add("Win");
        names.Add(keyName);
        return new Hotkey(modifiers, key, string.Join('+', names));
    }

    private static uint? KeyCode(string name)
    {
        if (name.Length == 1 && name[0] is (>= 'A' and <= 'Z') or (>= '0' and <= '9')) return name[0];
        if (name == "SPACE") return 0x20;
        if (name.StartsWith('F') && uint.TryParse(name.AsSpan(1), out var number) && number is >= 1 and <= 24)
            return 0x6F + number;
        return null;
    }
}
