namespace Whirlkit.Core.Tests;

/// <summary>Moves a pretend mouse over the wheel, one report every 8 ms, like a real one.</summary>
public sealed class WheelPointerTests
{
    private const int ReportEvery = 8;
    private readonly WheelState _state = new(WheelMenu.Build(new Selection(@"C:\p", [@"C:\p\a.jpg", @"C:\p\b.png"], []), new DateTime(2026, 12, 25)));
    private readonly WheelPointer _pointer;
    private (double X, double Y) _at;
    private long _now = 1000;

    public WheelPointerTests() => _pointer = new WheelPointer(_state);

    private void Go((double X, double Y) to, int milliseconds)
    {
        var (from, steps) = (_at, Math.Max(1, milliseconds / ReportEvery));
        for (var step = 1; step <= steps; step++)
        {
            _now += ReportEvery;
            _at = (from.X + (to.X - from.X) * step / steps, from.Y + (to.Y - from.Y) * step / steps);
            _pointer.Move(_at.X, _at.Y, _now);
        }
    }

    private void Rest(int milliseconds)
    {
        for (var waited = 0; waited < milliseconds; waited += 15) _pointer.Tick(_now += 15);
    }

    private (double, double) Middle(int slice) => WheelGeometry.PointAt(WheelGeometry.SliceCentre(slice, _state.Slices.Count), 125);

    private (double, double) Middle(int slice, int option) =>
        WheelGeometry.PointAt(WheelGeometry.OptionCentre(slice, _state.Slices.Count, option, _state.Slices[slice].Options.Count), 227);

    public static TheoryData<int> Speeds => [80, 150, 300, 500, 800, 1200];

    [Theory]
    [MemberData(nameof(Speeds))]
    public void Every_option_can_be_reached_in_a_straight_line_across_other_slices(int milliseconds)
    {
        for (var slice = 0; slice < _state.Slices.Count; slice++)
        {
            for (var option = 0; option < _state.Slices[slice].Options.Count; option++)
            {
                _state.Close();
                _pointer.Reset();
                _at = (0, 0);
                Go(Middle(slice), 200);
                Go(Middle(slice, option), milliseconds);
                Assert.Equal((slice, option), (_state.Slice, _state.Option));
            }
        }
    }

    [Fact]
    public void Another_slice_lights_up_at_once_and_opens_almost_at_once()
    {
        Go(Middle(0), 200);
        Go(Middle(1), 80);
        Assert.Equal((0, 1), (_state.Slice, _state.Lit));
        Rest(WheelPointer.Patience);
        Assert.Equal((1, 1), (_state.Slice, _state.Lit));
    }

    [Fact]
    public void Going_round_the_wheel_without_stopping_keeps_opening_slices()
    {
        Go(Middle(0), 200);
        var opened = new HashSet<int>();
        // A whole turn in one second and a half, as when looking at what there is.
        for (var degrees = 0; degrees <= 360; degrees += 2)
        {
            Go(WheelGeometry.PointAt(degrees, 125), 8);
            opened.Add(_state.Slice);
            // Never more than one slice behind the mouse.
            var behind = (_state.Lit - _state.Slice + _state.Slices.Count) % _state.Slices.Count;
            Assert.InRange(behind, 0, 1);
        }

        Assert.Equal(_state.Slices.Count, opened.Count);
    }

    [Fact]
    public void Passing_over_a_slice_on_the_way_to_an_option_gives_the_colour_back()
    {
        Go(Middle(2), 200);
        Go(Middle(2, 0), 400);
        Assert.Equal((2, 2, 0), (_state.Slice, _state.Lit, _state.Option));
    }

    [Fact]
    public void Before_anything_is_open_slices_light_up_at_once()
    {
        Go(Middle(4), 100);
        Assert.Equal(4, _state.Slice);
        // Clipboard has no options, so there is nothing to protect.
        _state.Close();
        _at = Middle(6);
        Go(_at, 8);
        Assert.Equal(6, _state.Slice);
        Go(Middle(5), 100);
        Assert.Equal(5, _state.Slice);
    }

    [Fact]
    public void A_clicked_slice_stays_open_until_another_one_is_clicked()
    {
        Go(Middle(0), 200);
        _state.Click(new WheelHit(WheelZone.Slice, 0));
        Go(Middle(2), 400);
        Rest(3000);
        Go((0, 0), 300);
        Rest(3000);
        Assert.Equal((0, true), (_state.Slice, _state.Pinned));

        _state.Click(new WheelHit(WheelZone.Slice, 2));
        Assert.Equal((2, true), (_state.Slice, _state.Pinned));
        Go(Middle(2, 5), 600);
        Assert.Equal((2, 5), (_state.Slice, _state.Option));
    }

    [Fact]
    public void Closing_the_options_gives_the_plain_wheel_back()
    {
        _state.Click(new WheelHit(WheelZone.Slice, 1));
        _state.Close();
        Assert.Equal((-1, false, false), (_state.Slice, _state.Pinned, _state.InOptions));
        Go(Middle(4), 200);
        Assert.Equal(4, _state.Slice);
    }
}
