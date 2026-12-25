
namespace Whirlkit.Core.Tests;

public sealed class WheelTests
{
    private static readonly Selection Photos = new(@"C:\p", [@"C:\p\a.jpg", @"C:\p\b.png"], []);

    private static WheelState Open(Selection? selection = null) =>
        new(WheelMenu.Build(selection ?? Photos, new DateTime(2026, 12, 25)));

    private static string[] EnabledIn(WheelState wheel) =>
        [.. wheel.Slices.Where(slice => slice.Enabled).Select(slice => slice.Label)];

    private static string[] EnabledIn(WheelState wheel, string slice) =>
        [.. wheel.Slices.Single(item => item.Label == slice).Options.Where(option => option.Enabled).Select(option => option.Label)];

    [Fact]
    public void The_middle_of_every_slice_and_option_hits_itself()
    {
        var slices = Open().Slices;
        for (var slice = 0; slice < slices.Count; slice++)
        {
            foreach (var radius in new[] { WheelGeometry.SliceInner + 1, 125, WheelGeometry.SliceOuter - 1 })
            {
                var (x, y) = WheelGeometry.PointAt(WheelGeometry.SliceCentre(slice, slices.Count), radius);
                Assert.Equal(new WheelHit(WheelZone.Slice, slice), WheelGeometry.HitTest(x, y, slices.Count, -1, 0));
            }

            var options = slices[slice].Options.Count;
            for (var option = 0; option < options; option++)
            {
                var (x, y) = WheelGeometry.PointAt(WheelGeometry.OptionCentre(slice, slices.Count, option, options), 227);
                Assert.Equal(new WheelHit(WheelZone.Option, option), WheelGeometry.HitTest(x, y, slices.Count, slice, options));
            }
        }
    }

    [Fact]
    public void The_centre_is_the_hub_and_far_away_is_outside()
    {
        Assert.Equal(WheelZone.Hub, WheelGeometry.HitTest(0, 0, 8, -1, 0).Zone);
        Assert.Equal(WheelZone.Outside, WheelGeometry.HitTest(400, 0, 8, 1, 4).Zone);
        Assert.Equal(WheelZone.Outside, WheelGeometry.HitTest(0, 227, 8, 0, 3).Zone);
    }

    [Fact]
    public void Number_keys_pick_a_slice_then_an_option()
    {
        var wheel = Open();
        Assert.Null(wheel.PressNumber(2));
        Assert.True(wheel.InOptions);
        Assert.Equal(new WheelCommand.Reduce(ReduceTarget.Px1280), wheel.PressNumber(3));
    }

    [Fact]
    public void Number_keys_still_mean_slices_while_the_mouse_only_hovers()
    {
        var wheel = Open();
        wheel.PointAt(new WheelHit(WheelZone.Slice, 0));
        Assert.Equal(new WheelCommand.History(), wheel.PressNumber(7));
        Assert.Null(wheel.PressNumber(9));
    }

    [Fact]
    public void Clicking_an_option_runs_it()
    {
        var wheel = Open();
        Assert.Null(wheel.Click(new WheelHit(WheelZone.Slice, 2)));
        Assert.Equal(new WheelCommand.Convert(PhotoFormat.Png), wheel.Click(new WheelHit(WheelZone.Option, 1)));
    }

    [Fact]
    public void A_disabled_option_does_nothing()
    {
        var wheel = Open();
        wheel.PressNumber(6);
        Assert.Null(wheel.PressNumber(3));
        Assert.Equal(new WheelCommand.Zip(), wheel.PressNumber(1));
    }

    [Fact]
    public void Back_leaves_the_options_first()
    {
        var wheel = Open();
        wheel.PressNumber(1);
        Assert.True(wheel.Back());
        Assert.False(wheel.InOptions);
        Assert.False(wheel.Back());
    }

    [Fact]
    public void Arrows_wrap_around()
    {
        var wheel = Open();
        wheel.Turn(-1);
        Assert.Equal(7, wheel.Slice);
        wheel.Turn(1);
        Assert.Equal(0, wheel.Slice);
    }

    [Fact]
    public void With_nothing_selected_the_other_tools_still_work()
    {
        var wheel = Open(new Selection(@"C:\p", [], []));
        Assert.Equal(["Clipboard", "Tools"], EnabledIn(wheel));
        Assert.Equal(["Screen text", "Video", "Settings", "Help"], EnabledIn(wheel, "Tools"));
        Assert.Null(wheel.PressNumber(1));
        Assert.False(wheel.InOptions);
    }

    [Theory]
    [InlineData("a.mov", "MP4, WebM, GIF, MP3, M4A, WAV")]
    [InlineData("a.flac", "MP3, M4A, WAV, FLAC, OGG")]
    [InlineData("a.heic", "JPG, PNG, WebP, PDF, GIF, ICO")]
    public void Convert_offers_what_fits_the_file(string file, string options)
    {
        var wheel = Open(new Selection(@"C:\p", [$@"C:\p\{file}"], []));
        Assert.Equal(options.Split(", "), EnabledIn(wheel, "Convert"));
    }

    [Fact]
    public void Edit_takes_one_photo()
    {
        Assert.DoesNotContain("Edit", EnabledIn(Open()));
        var one = Open(new Selection(@"C:\p", [@"C:\p\a.jpg", @"C:\p\b.pdf"], []));
        Assert.Equal(new WheelCommand.Edit(), one.PressNumber(4));
    }

    [Fact]
    public void Each_kind_of_file_gets_its_own_tools()
    {
        var pdfs = Open(new Selection(@"C:\p", [@"C:\p\a.pdf", @"C:\p\b.PDF"], []));
        Assert.Equal(["Organize", "ZIP · PDF", "Clipboard", "Tools"], EnabledIn(pdfs));
        Assert.Equal(["Make ZIP", "Join PDFs", "Split PDF"], EnabledIn(pdfs, "ZIP · PDF"));

        var zip = Open(new Selection(@"C:\p", [@"C:\p\a.zip"], []));
        Assert.Equal(["Make ZIP", "Open ZIP"], EnabledIn(zip, "ZIP · PDF"));

        var folder = Open(new Selection(@"C:\p", [], [@"C:\p\sub"]));
        Assert.Equal(["ZIP · PDF", "Clipboard", "Tools"], EnabledIn(folder));
    }

    [Fact]
    public void Everything_on_the_wheel_is_explained_in_the_help()
    {
        const string media = "Convert, for video and sound";
        Assert.Equal(
            Open().Slices.Select(slice => (slice.Label, slice.Icon, string.Join(", ", slice.Options.Select(option => option.Label)))),
            HelpText.Topics.Where(topic => topic.Label != media).Select(topic => (topic.Label, topic.Icon, string.Join(", ", topic.Options.Select(option => option.Label)))));

        var explained = HelpText.Topics.Single(topic => topic.Label == media).Options.Select(option => option.Label);
        var offered = new[] { "a.mp4", "a.mp3" }.SelectMany(name => Open(new Selection(@"C:\p", [name], [])).Slices[2].Options.Select(option => option.Label));
        Assert.Equal(offered.Distinct().Order(), explained.Order());
    }
}
