using Whirlkit.Core;
using Whirlkit.Ui;
using Whirlkit.Wheel;

namespace Whirlkit.Tests;

public sealed class WheelDrawingTests
{
    private static readonly Selection Photos = new(@"C:\Trip", [@"C:\Trip\beach.jpg", @"C:\Trip\boat.png"], []);
    private static readonly HubText Hub = new("2 items", "7.1 MB");

    public static TheoryData<string> Scenes => [.. All.Keys];

    private static readonly Dictionary<string, (Selection Selection, Surface Surface, Action<WheelState> Setup)> All = new()
    {
        ["closed"] = (Photos, Surface.Aubergine, _ => { }),
        ["compress"] = (Photos, Surface.Aubergine, state => state.PointAt(new WheelHit(WheelZone.Slice, 0))),
        ["reduce"] = (Photos, Surface.Aubergine, state => { state.PressNumber(2); state.Turn(1); }),
        ["convert"] = (Photos, Surface.Aubergine, state => { state.PressNumber(3); state.Turn(1); state.Turn(1); }),
        ["organize"] = (Photos, Surface.Ink, state => state.PointAt(new WheelHit(WheelZone.Slice, 4))),
        ["video"] = (new(@"C:\Trip", [@"C:\Trip\goa.mov"], []), Surface.Cream, state => { state.PressNumber(3); state.Turn(1); }),
        ["pack"] = (Photos, Surface.Ink, state => state.PressNumber(6)),
        ["clipboard"] = (Photos, Surface.Cream, state => state.PointAt(new WheelHit(WheelZone.Slice, 6))),
        ["tools"] = (Selection.Empty, Surface.Cream, state => state.PressNumber(8)),
    };

    [Theory]
    [MemberData(nameof(Scenes))]
    public void Every_state_draws(string scene)
    {
        var (selection, surface, setup) = All[scene];
        var picture = UiThread.Run(() =>
        {
            Theme.Apply(surface, Palette.Marigold);
            var state = new WheelState(WheelMenu.Build(selection, new DateTime(2026, 12, 25)));
            setup(state);
            return Pictures.Draw(new WheelView(state, Hub));
        });
        Pictures.Check("wheel-" + scene, picture, atLeast: 10_000);
    }
}
