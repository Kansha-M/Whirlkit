using ImageMagick;

namespace Whirlkit.Core.Tests;

public sealed class CompressTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Theory]
    [InlineData("a.jpg")]
    [InlineData("a.png")]
    [InlineData("a.webp")]
    public void Compress_makes_a_smaller_copy_and_leaves_the_original_alone(string name)
    {
        var photo = _temp.Photo(name);
        var original = File.ReadAllBytes(photo);

        var result = ImageTools.Compress(photo, CompressLevel.Balanced);

        Assert.Equal(OutcomeKind.Done, result.Kind);
        Assert.True(result.BytesAfter < result.BytesBefore);
        Assert.Equal(original, File.ReadAllBytes(photo));
        using var before = new MagickImage(photo);
        using var after = new MagickImage(result.Output!);
        Assert.Equal(before.Format, after.Format);
        Assert.Equal((before.Width, before.Height), (after.Width, after.Height));
        Assert.Equal(2, _temp.Names().Length);
    }

    [Fact]
    public void Lower_levels_give_smaller_files()
    {
        var photo = _temp.Photo("a.jpg");
        var sizes = Enum.GetValues<CompressLevel>().Select(level => ImageTools.Compress(photo, level).BytesAfter).ToArray();
        Assert.True(sizes[0] > sizes[1] && sizes[1] > sizes[2], string.Join(", ", sizes));
    }

    [Fact]
    public void Compress_keeps_transparency()
    {
        var logo = Path.Combine(_temp.Path, "logo.png");
        using (var image = new MagickImage(MagickColors.Transparent, 400, 400))
        {
            using var photo = new MagickImage(_temp.Photo("p.png", 200, 200));
            image.Composite(photo, 100, 100, CompositeOperator.Over);
            image.Write(logo);
        }

        var result = ImageTools.Compress(logo, CompressLevel.Smallest);

        using var after = new MagickImage(result.Output!);
        using var pixels = after.GetPixels();
        Assert.Equal(0, pixels.GetPixel(5, 5).ToColor()!.A);
        Assert.Equal(255, pixels.GetPixel(200, 200).ToColor()!.A);
    }

    [Fact]
    public void An_already_small_photo_is_skipped_and_leaves_nothing_behind()
    {
        var photo = _temp.Photo("a.jpg", quality: 30);
        Assert.Equal(OutcomeKind.Skipped, ImageTools.Compress(photo, CompressLevel.Best).Kind);
        Assert.Equal(["a.jpg"], _temp.Names());
    }

    [Fact]
    public void Animations_are_skipped_rather_than_flattened()
    {
        var path = Path.Combine(_temp.Path, "anim.webp");
        using (var frames = new MagickImageCollection())
        {
            frames.Add(new MagickImage(MagickColors.Red, 300, 300));
            frames.Add(new MagickImage(MagickColors.Blue, 300, 300));
            frames.Write(path, MagickFormat.WebP);
        }

        Assert.Equal(OutcomeKind.Skipped, ImageTools.Reduce(path, ReduceTarget.Half).Kind);
        Assert.Equal(OutcomeKind.Skipped, ImageTools.Compress(path, CompressLevel.Smallest).Kind);
    }

    [Fact]
    public void A_file_that_is_not_really_a_photo_fails_politely()
    {
        var fake = _temp.File("fake.jpg", "this is text");
        Assert.Equal(OutcomeKind.Failed, ImageTools.Compress(fake, CompressLevel.Best).Kind);
        Assert.Equal(["fake.jpg"], _temp.Names());
    }
}
