using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Whirlkit.Core;
using Whirlkit.Wheel;

namespace Whirlkit.Tests;

public sealed class WheelTests
{
    private static readonly Selection Photos = new("/p", ["/p/a.jpg", "/p/b.png"], []);

    private static WheelWindow Open(double scale = 1) => new(WheelMenu.Build(Photos, new DateTime(2026, 12, 26)), new HubText("2 items", "7.1 MB"), scale);

    [Theory]
    [InlineData(Surface.Aubergine)]
    [InlineData(Surface.Ink)]
    [InlineData(Surface.Cream)]
    public Task It_is_drawn_with_its_options(Surface surface) => Screen.Shoot($"wheel-{surface}", surface, () => Open(), window =>
    {
        window.KeyPress(Key.D3, RawInputModifiers.None, PhysicalKey.Digit3, "3");
        window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
        window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
        Thread.Sleep(250);
    });

    [Fact]
    public Task The_plain_wheel_says_what_is_selected() => Screen.Shoot("wheel-plain", Surface.Aubergine, () => Open(), _ => Thread.Sleep(250));

    [Theory]
    [InlineData(1)]
    [InlineData(0.7)]
    [InlineData(1.3)]
    public Task Clicking_a_slice_and_then_an_option_runs_it_at_every_size(double scale) => Screen.Run(async () =>
    {
        var commands = new List<WheelCommand?>();
        var window = Open(scale);
        window.Finished += commands.Add;
        window.Show();
        Screen.Picture(window);

        // Compress is the slice at the top, and "Best" its first option.
        Click(WheelGeometry.PointAt(0, 125));
        Assert.Empty(commands);
        Screen.Picture(window);
        Click(WheelGeometry.PointAt(WheelGeometry.OptionCentre(0, 8, 0, 4), 227));
        await Task.Yield();
        Assert.Equal([new WheelCommand.Compress(CompressLevel.Best)], commands);
        Assert.False(window.IsVisible);
        return true;

        void Click((double X, double Y) from)
        {
            var place = new Point((WheelView.Diameter / 2 + from.X) * scale, (WheelView.Diameter / 2 + from.Y) * scale);
            window.MouseMove(place);
            window.MouseDown(place, MouseButton.Left);
            window.MouseUp(place, MouseButton.Left);
        }
    });

    [Fact]
    public Task Escape_goes_back_first_and_then_closes() => Screen.Run(async () =>
    {
        var commands = new List<WheelCommand?>();
        var window = Open();
        window.Finished += commands.Add;
        window.Show();
        window.KeyPress(Key.D1, RawInputModifiers.None, PhysicalKey.Digit1, "1");
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Assert.True(window.IsVisible);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Task.Yield();
        Assert.Equal([null], commands);
        return true;
    });
}
