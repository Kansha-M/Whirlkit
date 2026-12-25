using ImageMagick;

namespace Whirlkit.Core.Tests;

public sealed class SizeLimitTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Theory]
    [InlineData("a.jpg", 200_000)]
    [InlineData("a.jpg", 20_000)]
    [InlineData("a.png", 200_000)]
    [InlineData("a.webp", 50_000)]
    public void The_result_is_never_over_the_limit(string name, long limit)
    {
        var photo = _temp.Photo(name, 1200, 800);
        var result = ImageTools.CompressTo(photo, limit);
        Assert.Equal(OutcomeKind.Done, result.Kind);
        Assert.InRange(new FileInfo(result.Output!).Length, 1, limit);
        using var after = new MagickImage(result.Output!);
        Assert.Equal(1.5, (double)after.Width / after.Height, 0.02);
    }

    [Fact]
    public void It_uses_the_room_it_is_given()
    {
        var result = ImageTools.CompressTo(_temp.Photo("a.jpg", 1200, 800), 200_000);
        Assert.InRange(result.BytesAfter, 120_000, 200_000);
        using var after = new MagickImage(result.Output!);
        Assert.Equal(1200u, after.Width);
    }

    [Fact]
    public void A_small_enough_photo_is_left_alone()
    {
        var result = ImageTools.CompressTo(_temp.Photo("a.jpg", 100, 100), 2_000_000);
        Assert.Equal((OutcomeKind.Skipped, "Already under 2 MB"), (result.Kind, result.Reason));
    }

    [Fact]
    public void A_sideways_phone_photo_comes_out_upright()
    {
        var photo = _temp.Photo("a.jpg", 1200, 800, edit: TempFolder.Sideways);
        using var after = new MagickImage(ImageTools.CompressTo(photo, 100_000).Output!);
        Assert.True(after.Height > after.Width);
    }

    [Theory]
    [InlineData("200 KB", 200_000L)]
    [InlineData("200", 200_000L)]
    [InlineData("1.5mb", 1_500_000L)]
    [InlineData("1,5 MB", 1_500_000L)]
    [InlineData("2m", 2_000_000L)]
    [InlineData("4 KB", null)]
    [InlineData("-3 MB", null)]
    [InlineData("lots", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Reads_sizes_as_people_type_them(string? text, long? bytes) => Assert.Equal(bytes, ByteSize.Parse(text));

    [Theory]
    [InlineData(999, "999 B")]
    [InlineData(5208652, "4.97 MB")]
    [InlineData(1048576, "1 MB")]
    [InlineData(204800, "200 KB")]
    public void Writes_sizes_like_Windows(long bytes, string text) => Assert.Equal(text, ByteSize.Format(bytes));
}
