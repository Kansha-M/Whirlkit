using ImageMagick;

namespace Whirlkit.Core.Tests;

public sealed class ConvertTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Theory]
    [InlineData("a.png", PhotoFormat.Jpg, "a.jpg", MagickFormat.Jpeg)]
    [InlineData("a.jpg", PhotoFormat.Png, "a.png", MagickFormat.Png)]
    [InlineData("a.jpg", PhotoFormat.WebP, "a.webp", MagickFormat.WebP)]
    [InlineData("a.webp", PhotoFormat.Jpg, "a.jpg", MagickFormat.Jpeg)]
    [InlineData("a.bmp", PhotoFormat.Png, "a.png", MagickFormat.Png)]
    [InlineData("a.tiff", PhotoFormat.Jpg, "a.jpg", MagickFormat.Jpeg)]
    [InlineData("a.avif", PhotoFormat.Jpg, "a.jpg", MagickFormat.Jpeg)]
    [InlineData("a.gif", PhotoFormat.Png, "a.png", MagickFormat.Png)]
    [InlineData("a.psd", PhotoFormat.Jpg, "a.jpg", MagickFormat.Jpeg)]
    [InlineData("a.png", PhotoFormat.Gif, "a.gif", MagickFormat.Gif)]
    public void Converts(string from, PhotoFormat to, string made, MagickFormat format)
    {
        var photo = _temp.Photo(from, 300, 200);
        var result = ImageTools.Convert(photo, to, ConvertQuality.High);
        Assert.Equal((OutcomeKind.Done, null), (result.Kind, result.Reason));
        Assert.Equal(new[] { from, made }.Order(), _temp.Names());
        using var after = new MagickImage(result.Output!);
        Assert.Equal((format, 300u, 200u), (after.Format, after.Width, after.Height));
    }

    [Fact]
    public void Lower_quality_gives_smaller_files()
    {
        var photo = _temp.Photo("a.png", 600, 400);
        var sizes = Enum.GetValues<ConvertQuality>().Select(quality => ImageTools.Convert(photo, PhotoFormat.Jpg, quality).BytesAfter).ToArray();
        Assert.True(sizes[0] > sizes[1] && sizes[1] > sizes[2], string.Join(", ", sizes));
    }

    [Fact]
    public void Transparent_parts_become_white_in_a_jpg()
    {
        var logo = Path.Combine(_temp.Path, "logo.png");
        using (var image = new MagickImage(MagickColors.Transparent, 50, 50)) image.Write(logo);
        using var after = new MagickImage(ImageTools.Convert(logo, PhotoFormat.Jpg, ConvertQuality.High).Output!);
        using var pixels = after.GetPixels();
        Assert.Equal((255, 255, 255), (pixels.GetPixel(5, 5).ToColor()!.R, pixels.GetPixel(5, 5).ToColor()!.G, pixels.GetPixel(5, 5).ToColor()!.B));
    }

    [Fact]
    public void A_sideways_phone_photo_comes_out_upright_and_is_not_turned_twice()
    {
        var photo = _temp.Photo("a.jpg", 300, 200, edit: TempFolder.Sideways);
        using var after = new MagickImage(ImageTools.Convert(photo, PhotoFormat.WebP, ConvertQuality.High).Output!);
        Assert.Equal((200u, 300u), (after.Width, after.Height));
        Assert.True(after.Orientation is Orientation.TopLeft or Orientation.Undefined, after.Orientation.ToString());
    }

    [Fact]
    public void An_icon_is_square_and_holds_several_sizes()
    {
        var result = ImageTools.Convert(_temp.Photo("a.png", 600, 300), PhotoFormat.Ico, ConvertQuality.High);
        using var sizes = new MagickImageCollection(result.Output!);
        Assert.Equal([16u, 32u, 48u, 64u, 256u], sizes.Select(size => size.Width).Order());
        Assert.All(sizes, size => Assert.Equal(size.Width, size.Height));

        using var back = new MagickImage(ImageTools.Convert(result.Output!, PhotoFormat.Png, ConvertQuality.High).Output!);
        Assert.Equal(256u, back.Width);
    }

    [Fact]
    public void The_same_format_is_skipped()
    {
        var result = ImageTools.Convert(_temp.Photo("a.jpg", 100, 100), PhotoFormat.Jpg, ConvertQuality.High);
        Assert.Equal((OutcomeKind.Skipped, "Already JPG"), (result.Kind, result.Reason));
    }

    [Fact]
    public void An_existing_file_with_that_name_is_kept()
    {
        var photo = _temp.Photo("a.png", 100, 100);
        _temp.File("a.jpg", "mine");
        ImageTools.Convert(photo, PhotoFormat.Jpg, ConvertQuality.High);
        Assert.Equal(["a (2).jpg", "a.jpg", "a.png"], _temp.Names());
        Assert.Equal("mine", File.ReadAllText(Path.Combine(_temp.Path, "a.jpg")));
    }
}
