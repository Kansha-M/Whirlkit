namespace Whirlkit.Core.Tests;

public sealed class PictureNameTests
{
    private static readonly DateTime Copied = new(2026, 12, 26, 0, 15, 32);

    private static string Guess(string? html = null, string? title = null, bool screenshot = false) => PictureName.Guess(html, title, screenshot, Copied);

    [Theory]
    [InlineData("<img src=\"https://shop.example/img/Business%20Card.jpg?w=800&amp;h=600\">", "Business Card")]
    [InlineData("<html><body><!--StartFragment--><img src='https://x.test/a/logo-final.png' alt='Our logo'/><!--EndFragment--></body></html>", "logo-final")]
    [InlineData("<IMG alt=\"Sunset over Marina Beach\" SRC=\"https://x.test/image?id=77\">", "Sunset over Marina Beach")]
    [InlineData("<img alt=\"What? A/B: test\" src=\"data:image/png;base64,AAAA\">", "What A B test")]
    [InlineData("<img src=\"https://x.test/%E0%AE%95%E0%AE%9F%E0%AE%B2%E0%AF%8D.png\">", "கடல்")]
    public void A_picture_from_a_web_page_gets_its_name_there(string html, string name) => Assert.Equal(name, Guess(html));

    [Theory]
    [InlineData("beach.jpg - Photos", "beach")]
    [InlineData("Photos - beach day.jpg", "beach day")]
    [InlineData("*business card.v2.PNG - Paint", "business card.v2")]
    [InlineData("logo.png (800×600) - Google Chrome", "logo")]
    [InlineData("Trip - Goa - 01.webp \u200e- Photos", "Trip - Goa - 01")]
    public void A_picture_from_a_viewer_gets_the_name_in_its_title(string title, string name) => Assert.Equal(name, Guess(title: title));

    [Theory]
    [InlineData("<p>no picture</p>", "Inbox - Mail")]
    [InlineData("<img src=\"https://x.test/a.png\"><img src=\"https://x.test/b.png\">", null)]
    [InlineData("<img src=\"https://x.test/images?q=abc\">", null)]
    [InlineData("<img alt=\"??\" src=\"\">", "report.pngx")]
    [InlineData(null, null)]
    public void Otherwise_the_time_tells_them_apart(string? html, string? title) => Assert.Equal("Picture 2026-12-26 001532", Guess(html, title));

    [Fact]
    public void A_screenshot_is_not_named_after_the_window_behind_it() =>
        Assert.Equal("Screenshot 2026-12-26 001532", Guess(title: "beach.jpg - Photos", screenshot: true));

    [Fact]
    public void Names_are_kept_to_a_sensible_length() => Assert.Equal(80, Guess(title: new string('x', 300) + ".png").Length);
}
