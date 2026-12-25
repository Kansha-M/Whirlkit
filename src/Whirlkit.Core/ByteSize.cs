using System.Globalization;

namespace Whirlkit.Core;

public static class ByteSize
{
    /// <summary>A file size, counted the way Windows does (1024 bytes to a KB).</summary>
    public static string Format(long bytes) => Text(bytes, 1024);

    /// <summary>A limit the user chose, back in the words they used: 200000 is "200 KB".</summary>
    public static string FormatLimit(long bytes) => Text(bytes, 1000);

    /// <summary>
    /// Reads "200 KB", "1.5mb" or "300" (which means KB). Counts 1000 bytes to a KB, so the result also
    /// passes on websites that count 1024. Returns null if it makes no sense.
    /// </summary>
    public static long? Parse(string? text)
    {
        var trimmed = (text ?? "").Trim().ToUpperInvariant().Replace(" ", "");
        var unit = trimmed.EndsWith("MB") || trimmed.EndsWith('M') ? 1_000_000 : 1_000;
        var number = trimmed.TrimEnd('B').TrimEnd('K', 'M').Replace(',', '.');
        return double.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
               && value * unit is >= 5_000 and <= 1e9
            ? (long)(value * unit)
            : null;
    }

    private static string Text(long bytes, double step)
    {
        if (bytes < step) return $"{bytes} B";
        if (bytes < step * step) return string.Create(CultureInfo.InvariantCulture, $"{bytes / step:0} KB");
        if (bytes < step * step * step)
        {
            var megabytes = bytes / (step * step);
            return megabytes.ToString(megabytes < 10 ? "0.##" : megabytes < 100 ? "0.#" : "0", CultureInfo.InvariantCulture) + " MB";
        }

        return string.Create(CultureInfo.InvariantCulture, $"{bytes / (step * step * step):0.0} GB");
    }
}
