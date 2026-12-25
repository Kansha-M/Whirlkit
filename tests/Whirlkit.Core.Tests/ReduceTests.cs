using ImageMagick;

namespace Whirlkit.Core.Tests;

public sealed class ReduceTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Theory]
    [InlineData(ReduceTarget.Half, 800, 500)]
    [InlineData(ReduceTarget.Px1280, 1280, 800)]
    [InlineData(ReduceTarget.Px800, 800, 500)]
    public void Reduce_keeps_the_shape(ReduceTarget target, uint width, uint height)
    {
        var result = ImageTools.Reduce(_temp.Photo("a.jpg"), target);
        using var after = new MagickImage(result.Output!);
        Assert.Equal((width, height), (after.Width, after.Height));
    }

    [Fact]
    public void Reduce_uses_the_longest_side_for_portrait_photos()
    {
        var result = ImageTools.Reduce(_temp.Photo("a.jpg", 1000, 1600), ReduceTarget.Px800);
        using var after = new MagickImage(result.Output!);
        Assert.Equal((500u, 800u), (after.Width, after.Height));
    }

    [Fact]
    public void Reduce_never_enlarges()
    {
        var result = ImageTools.Reduce(_temp.Photo("a.jpg", 640, 480), ReduceTarget.Px800);
        Assert.Equal(OutcomeKind.Skipped, result.Kind);
        Assert.Equal("The photo is only 640 px, not more than 800 px", result.Reason);
        Assert.Equal(["a.jpg"], _temp.Names());
    }

    [Fact]
    public void Reduce_keeps_the_rotation_flag_and_date_of_a_phone_photo()
    {
        var photo = _temp.Photo("a.jpg", edit: TempFolder.Sideways);
        using (var before = new MagickImage(photo))
            Assert.Equal((ushort)6, before.GetExifProfile()!.GetValue(ExifTag.Orientation)!.Value);

        using var after = new MagickImage(ImageTools.Reduce(photo, ReduceTarget.Px800).Output!);

        var kept = after.GetExifProfile()!;
        Assert.Equal((ushort)6, kept.GetValue(ExifTag.Orientation)!.Value);
        Assert.Equal("2024:03:09 10:20:30", kept.GetValue(ExifTag.DateTimeOriginal)!.Value);
    }

    [Fact]
    public void Running_twice_never_overwrites_the_first_result()
    {
        var photo = _temp.Photo("a.jpg");
        ImageTools.Reduce(photo, ReduceTarget.Half);
        ImageTools.Reduce(photo, ReduceTarget.Half);
        Assert.Equal(["a (half size) (2).jpg", "a (half size).jpg", "a.jpg"], _temp.Names());
    }
}
