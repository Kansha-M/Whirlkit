namespace Whirlkit.Core.Tests;

public sealed class CropFrameTests
{
    private readonly CropFrame _frame = new(1000, 600);

    private (double, double, double, double) Edges => (Math.Round(_frame.Left, 2), Math.Round(_frame.Top, 2), Math.Round(_frame.Right, 2), Math.Round(_frame.Bottom, 2));

    private void Drag(CropGrip grip, double fromX, double fromY, double toX, double toY)
    {
        _frame.Begin(grip, fromX, fromY);
        _frame.DragTo(toX, toY);
    }

    [Fact]
    public void Edges_and_corners_can_be_pulled_in_and_the_inside_moved()
    {
        Assert.True(_frame.IsWhole);
        Drag(CropGrip.Left | CropGrip.Top, 0, 0, 100, 50);
        Drag(CropGrip.Right, 1000, 300, 700, 300);
        Assert.Equal((100, 50, 700, 600), Edges);
        Drag(CropGrip.Bottom, 400, 600, 400, 250);
        Drag(CropGrip.Inside, 200, 100, 350, 180);
        Assert.Equal((250, 130, 850, 330), Edges);
        Assert.False(_frame.IsWhole);
    }

    [Fact]
    public void It_never_leaves_the_photo_or_turns_inside_out()
    {
        Drag(CropGrip.Right | CropGrip.Bottom, 1000, 600, 5000, 5000);
        Assert.Equal((0, 0, 1000, 600), Edges);
        Drag(CropGrip.Left, 0, 300, 5000, 300);
        Assert.Equal((984, 0, 1000, 600), Edges);
        Drag(CropGrip.Inside, 990, 300, -900, -900);
        Assert.Equal((0, 0, 16, 600), Edges);
    }

    [Theory]
    [InlineData(1.0, 200, 0, 800, 600)]
    [InlineData(16.0 / 9, 0, 18.75, 1000, 581.25)]
    [InlineData(35.0 / 45, 266.67, 0, 733.33, 600)]
    public void A_shape_starts_as_big_as_fits(double ratio, double left, double top, double right, double bottom)
    {
        _frame.SetRatio(ratio);
        Assert.Equal((left, top, right, bottom), Edges);
    }

    [Theory]
    [InlineData(CropGrip.Left | CropGrip.Top)]
    [InlineData(CropGrip.Right | CropGrip.Bottom)]
    [InlineData(CropGrip.Right | CropGrip.Top)]
    [InlineData(CropGrip.Left)]
    [InlineData(CropGrip.Bottom)]
    public void A_shape_is_kept_wherever_it_is_pulled(CropGrip grip)
    {
        _frame.SetRatio(35.0 / 45);
        foreach (var (x, y) in new[] { (400.0, 200.0), (-500, -500), (2000, 2000), (500, 300), (10, 590) })
        {
            Drag(grip, 0, 0, x, y);
            Assert.Equal(35.0 / 45, (_frame.Right - _frame.Left) / (_frame.Bottom - _frame.Top), 0.001);
            Assert.True(_frame.Left >= -0.01 && _frame.Top >= -0.01 && _frame.Right <= 1000.01 && _frame.Bottom <= 600.01, Edges.ToString());
        }
    }

    [Fact]
    public void The_grip_under_the_mouse_is_found()
    {
        Assert.Equal(CropGrip.Left | CropGrip.Top, _frame.Hit(5, 5, 10));
        Assert.Equal(CropGrip.Right, _frame.Hit(995, 300, 10));
        Assert.Equal(CropGrip.Inside, _frame.Hit(500, 300, 10));
        Assert.Equal(CropGrip.None, _frame.Hit(1100, 300, 10));
    }
}
