using ImageMagick;

namespace Whirlkit.Core.Tests;

/// <summary>A folder that is deleted when the test ends.</summary>
public sealed class TempFolder : IDisposable
{
    /// <summary>Drawing this is slow, so every test cuts its photo out of the same one.</summary>
    private static readonly Lazy<MagickImage> Scene = new(() =>
    {
        var image = new MagickImage("plasma:tomato-steelblue", new MagickReadSettings { Width = 1600, Height = 1600 });
        image.AddNoise(NoiseType.Gaussian, 0.3);
        return image;
    });

    public string Path { get; } = Directory.CreateTempSubdirectory("whirlkit-test-").FullName;

    public string File(string name, string content = "x")
    {
        var path = System.IO.Path.Combine(Path, name);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    /// <summary>A photo-like image: smooth colour with some noise, so compression has something to do.</summary>
    public string Photo(string name, uint width = 1600, uint height = 1000, uint quality = 97, Action<IMagickImage<byte>>? edit = null)
    {
        var path = System.IO.Path.Combine(Path, name);
        using var image = Scene.Value.CloneArea(new MagickGeometry(width, height));
        image.ResetPage();
        image.Quality = quality;
        edit?.Invoke(image);
        image.Write(path);
        return path;
    }

    /// <summary>Marks a photo the way a phone held upright does: the pixels lie sideways and a flag says so.</summary>
    public static void Sideways(IMagickImage<byte> image)
    {
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Orientation, (ushort)Orientation.RightTop);
        exif.SetValue(ExifTag.DateTimeOriginal, "2024:03:09 10:20:30");
        image.SetProfile(exif);
        image.Orientation = Orientation.RightTop;
    }

    /// <summary>With "\\" between folder and file on every system.</summary>
    public string[] Names() => [.. Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories)
        .Select(file => System.IO.Path.GetRelativePath(Path, file).Replace('/', '\\')).Order(StringComparer.Ordinal)];

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
