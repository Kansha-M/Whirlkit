using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace Whirlkit.Core;

/// <summary>
/// Finds a name for a copied picture. The picture on the clipboard has none of its own, but the web page or
/// the window it came from often gives it away.
/// </summary>
public static partial class PictureName
{
    private const string Extensions = "jpe?g|jfif|png|webp|gif|bmp|tiff?|heic|heif|avif|svg|ico|psd";

    /// <summary>Also on a Mac, so the picture can be passed on to a PC.</summary>
    private const string NotInNames = "\\/:*?\"<>|";

    /// <param name="html">The page part a browser puts next to a copied picture.</param>
    /// <param name="windowTitle">The window it was copied in. Picture viewers show the file name there.</param>
    /// <param name="screenshot">Whether a screenshot tool made it. The window behind then says nothing.</param>
    /// <returns>A name without extension that every system accepts.</returns>
    public static string Guess(string? html, string? windowTitle, bool screenshot, DateTime copied) =>
        FromHtml(html)
        ?? (screenshot ? null : FromTitle(windowTitle))
        ?? string.Create(CultureInfo.InvariantCulture, $"{(screenshot ? "Screenshot" : "Picture")} {copied:yyyy-MM-dd HHmmss}");

    private static string? FromHtml(string? html)
    {
        // With several pictures there is no telling which one this is.
        if (html is null || ImageTag().Matches(html) is not [var tag]) return null;

        var source = WebUtility.HtmlDecode(Source().Match(tag.Value).Groups[1].Value);
        if (Uri.TryCreate(source, UriKind.Absolute, out var url) && url.Scheme is "http" or "https" or "file"
            && FileName().Match(Uri.UnescapeDataString(url.Segments[^1])) is { Success: true } file
            && Clean(file.Groups[1].Value) is { } name)
            return name;

        var description = Clean(WebUtility.HtmlDecode(Description().Match(tag.Value).Groups[1].Value));
        return description?.Length >= 3 ? description : null;
    }

    private static string? FromTitle(string? title)
    {
        if (FileName().Match(title ?? "") is not { Success: true } file) return null;
        var name = file.Groups[1].Value;
        // Some viewers put their own name first: "Photos - beach.jpg".
        return Clean(name.StartsWith("Photos - ", StringComparison.OrdinalIgnoreCase) ? name["Photos - ".Length..] : name);
    }

    /// <summary>Null if nothing useful is left.</summary>
    private static string? Clean(string name)
    {
        var allowed = string.Concat(name.Select(letter => char.IsControl(letter) || char.GetUnicodeCategory(letter) == UnicodeCategory.Format
            || NotInNames.Contains(letter) ? ' ' : letter));
        var tidy = string.Join(' ', allowed.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim('*', '●', '.', ' ');
        if (tidy.Length > 80) tidy = tidy[..80].TrimEnd('.', ' ');
        return tidy.Any(char.IsLetterOrDigit) ? tidy : null;
    }

    [GeneratedRegex(@"<img\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex ImageTag();

    [GeneratedRegex(@"\bsrc\s*=\s*[""']([^""']*)", RegexOptions.IgnoreCase)]
    private static partial Regex Source();

    [GeneratedRegex(@"\balt\s*=\s*[""']([^""']*)", RegexOptions.IgnoreCase)]
    private static partial Regex Description();

    [GeneratedRegex(@"([^\\/:*?""<>|]+)\.(?:" + Extensions + @")(?![\p{L}\p{N}])", RegexOptions.IgnoreCase)]
    private static partial Regex FileName();
}
