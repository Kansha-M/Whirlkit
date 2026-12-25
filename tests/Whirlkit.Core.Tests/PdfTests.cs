using ImageMagick;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Whirlkit.Core.Tests;

public sealed class PdfTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>Each page gets its own width, so the tests can tell them apart.</summary>
    private string Pdf(string name, params int[] widths)
    {
        var path = Path.Combine(_temp.Path, name);
        using var document = new PdfDocument();
        foreach (var width in widths) document.AddPage().Width = PdfSharp.Drawing.XUnit.FromPoint(width);
        document.Save(path);
        return path;
    }

    private static int[] Widths(string path)
    {
        using var document = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        return [.. document.Pages.Cast<PdfPage>().Select(page => (int)Math.Round(page.Width.Point))];
    }

    [Fact]
    public void Merge_joins_in_name_order_counting_numbers_properly()
    {
        var result = PdfTools.Merge([Pdf("page 10.pdf", 300), Pdf("page 2.pdf", 200, 210), Pdf("page 1.pdf", 100)]);
        Assert.Equal("page 1 (merged).pdf", Path.GetFileName(result.Output));
        Assert.Equal([100, 200, 210, 300], Widths(result.Output!));
        Assert.Equal(4, _temp.Names().Length);
    }

    [Fact]
    public void Merge_makes_nothing_if_one_file_is_damaged_and_names_it()
    {
        var result = PdfTools.Merge([Pdf("a.pdf", 100), _temp.File("b.pdf", "not a pdf")]);
        Assert.Equal((OutcomeKind.Failed, "b.pdf could not be read"), (result.Kind, result.Reason));
        Assert.Equal(["a.pdf", "b.pdf"], _temp.Names());
    }

    [Fact]
    public void A_locked_pdf_says_it_needs_a_password()
    {
        var path = Path.Combine(_temp.Path, "locked.pdf");
        using (var document = new PdfDocument())
        {
            document.AddPage();
            document.AddPage();
            document.SecuritySettings.UserPassword = "secret";
            document.Save(path);
        }

        Assert.Equal("locked.pdf needs a password", PdfTools.Split(path).Reason);
        Assert.Equal(["locked.pdf"], _temp.Names());
    }

    [Fact]
    public void Split_makes_one_file_per_page()
    {
        var result = PdfTools.Split(Pdf("book.pdf", [.. Enumerable.Range(100, 11)]));
        var pages = Directory.GetFiles(result.Output!).Order().ToArray();
        Assert.Equal("book (pages)", Path.GetFileName(result.Output));
        Assert.Equal(11, pages.Length);
        Assert.Equal("book - 01.pdf", Path.GetFileName(pages[0]));
        Assert.Equal([110], Widths(pages[10]));
    }

    [Fact]
    public void A_single_page_has_nothing_to_split()
    {
        Assert.Equal(OutcomeKind.Skipped, PdfTools.Split(Pdf("one.pdf", 100)).Kind);
        Assert.Equal(["one.pdf"], _temp.Names());
    }

    [Fact]
    public void Photos_become_pages_that_keep_their_shape()
    {
        var wide = _temp.Photo("1.jpg", 1000, 500);
        var turned = _temp.Photo("2.jpg", 1000, 500, edit: TempFolder.Sideways);
        var clear = _temp.Photo("3.png", 300, 300);
        var result = PdfTools.FromPhotos([clear, turned, wide]);

        Assert.Equal((OutcomeKind.Done, "1.pdf"), (result.Kind, Path.GetFileName(result.Output)));
        using var document = PdfReader.Open(result.Output!, PdfDocumentOpenMode.Import);
        var shapes = document.Pages.Cast<PdfPage>().Select(page => Math.Round(page.Width.Point / page.Height.Point, 2));
        Assert.Equal([2, 0.5, 1], shapes);
        Assert.True(new FileInfo(result.Output!).Length > 50_000, "The pages look empty");
    }

    [Fact]
    public void Photos_to_pdf_stops_when_cancelled()
    {
        var photo = _temp.Photo("1.jpg", 100, 100);
        Assert.ThrowsAny<OperationCanceledException>(() => PdfTools.FromPhotos([photo], new CancellationToken(canceled: true)));
        Assert.Equal(["1.jpg"], _temp.Names());
    }
}
