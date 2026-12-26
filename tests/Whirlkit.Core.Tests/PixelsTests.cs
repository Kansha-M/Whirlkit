namespace Whirlkit.Core.Tests;

public sealed class PixelsTests
{
    /// <summary>Three wide and two high. Every pixel is its own number: 1 2 3 above 4 5 6.</summary>
    private static readonly Pixels Six = new(3, 2, [.. Enumerable.Range(1, 6).SelectMany(number => new[] { (byte)number, (byte)0, (byte)0, (byte)255 })]);

    private static string Read(Pixels photo) => string.Join(" / ", photo.Bgra.Chunk(4).Select(pixel => pixel[0]).Chunk(photo.Width).Select(row => string.Join(' ', row)));

    [Fact]
    public void Turning_right_puts_the_left_column_on_top() => Assert.Equal("4 1 / 5 2 / 6 3", Read(Six.Turn(right: true)));

    [Fact]
    public void Turning_left_puts_the_right_column_on_top() => Assert.Equal("3 6 / 2 5 / 1 4", Read(Six.Turn(right: false)));

    [Fact]
    public void Turning_both_ways_changes_nothing() => Assert.Equal(Six.Bgra, Six.Turn(true).Turn(false).Bgra);

    [Fact]
    public void Mirroring_swaps_left_and_right() => Assert.Equal("3 2 1 / 6 5 4", Read(Six.Flip()));

    [Theory]
    [InlineData(0, 0, 1, 1, "1 2 3 / 4 5 6")]
    [InlineData(1 / 3.0, 0, 2 / 3.0, 0.5, "2 3")]
    [InlineData(1, 1, 0, 0, "6")]
    public void Cropping_keeps_the_part_and_never_nothing(double left, double top, double width, double height, string kept) =>
        Assert.Equal(kept, Read(Six.Crop(left, top, width, height)));
}
