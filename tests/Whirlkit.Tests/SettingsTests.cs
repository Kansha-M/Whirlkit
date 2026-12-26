using System.Windows.Media;
using Whirlkit.Core;
using Whirlkit.Ui;

namespace Whirlkit.Tests;

public sealed class SettingsTests
{
    [Theory]
    [InlineData("#FFB32C", true)]
    [InlineData("ffb32c", true)]
    [InlineData("#FFF", false)]
    [InlineData("orange", false)]
    [InlineData(null, false)]
    public void Reads_colours(string? text, bool valid) => Assert.Equal(valid, Rgb.TryParse(text) is not null);

    [Theory]
    [InlineData("#FFB32C", "#FF1C1324")]
    [InlineData("#FFFFFF", "#FF1C1324")]
    [InlineData("#1B3A8A", "#FFFFFFFF")]
    [InlineData("nonsense", "#FF1C1324")]
    public void Text_on_the_highlight_colour_stays_readable(string accent, string text) => UiThread.Run(() =>
    {
        Theme.Apply(Surface.Ink, accent);
        Assert.Equal(text, ((SolidColorBrush)Theme.OnAccent).Color.ToString());
        return true;
    });

    [Theory]
    [InlineData(100, 1.0)]
    [InlineData(5, 0.7)]
    [InlineData(9999, 1.3)]
    public void A_wild_wheel_size_in_the_file_is_kept_sensible(int percent, double scale) =>
        Assert.Equal(scale, new Settings { WheelSize = percent }.WheelScale);
}
