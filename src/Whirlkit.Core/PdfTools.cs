using ImageMagick;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Whirlkit.Core;

/// <summary>Joins, splits and makes PDFs. The PDFs that go in are never changed.</summary>
public static class PdfTools
{
    /// <summary>The long side of an A4 page, in points. Photos keep their own shape.</summary>
    private const double LongSide = 842;

    public static bool IsPdf(string path) => Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase);

    /// <summary>Joins PDFs in name order. If one cannot be read, nothing is made.</summary>
    public static FileOutcome Merge(IReadOnlyList<string> paths)
    {
        var ordered = paths.Order(SafeFile.NaturalOrder).ToList();
        return Guard(ordered[0], current =>
        {
            using var output = new PdfDocument();
            foreach (var path in ordered)
            {
                current(path);
                using var input = PdfReader.Open(path, PdfDocumentOpenMode.Import);
                foreach (var page in input.Pages) output.AddPage(page);
            }

            return SafeFile.Write(Rename(ordered[0], " (merged).pdf"), stream => output.Save(stream, closeStream: false));
        });
    }

    /// <summary>Saves every page as its own PDF in a new folder.</summary>
    public static FileOutcome Split(string path) => Guard(path, _ =>
    {
        using var input = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        if (input.PageCount < 2) throw new NothingToDoException("It has only one page");

        var name = Path.GetFileNameWithoutExtension(path);
        var digits = input.PageCount.ToString().Length;
        var temp = SafeFile.TempPathIn(Path.GetDirectoryName(path)!);
        Directory.CreateDirectory(temp);
        try
        {
            for (var index = 0; index < input.PageCount; index++)
            {
                using var single = new PdfDocument();
                single.AddPage(input.Pages[index]);
                single.Save(Path.Combine(temp, $"{name} - {(index + 1).ToString().PadLeft(digits, '0')}.pdf"));
            }

            return SafeFile.MoveToFreeName(temp, Rename(path, " (pages)"));
        }
        catch
        {
            SafeFile.TryDelete(temp);
            throw;
        }
    });

    /// <summary>Puts photos in one PDF, one per page, in name order.</summary>
    public static FileOutcome FromPhotos(IReadOnlyList<string> paths, CancellationToken cancel = default)
    {
        var ordered = paths.Order(SafeFile.NaturalOrder).ToList();
        return Guard(ordered[0], current =>
        {
            using var output = new PdfDocument();
            var streams = new List<MemoryStream>();
            try
            {
                foreach (var path in ordered)
                {
                    cancel.ThrowIfCancellationRequested();
                    current(path);
                    using var photo = ImageTools.OpenUpright(path);
                    ImageTools.OnWhite(photo);
                    photo.Strip();
                    photo.Quality = 90;
                    var scale = LongSide / Math.Max(photo.Width, photo.Height);

                    // The PDF reads the picture when it is saved, so it has to stay open until then.
                    var stream = new MemoryStream(photo.ToByteArray(MagickFormat.Jpeg));
                    streams.Add(stream);
                    var page = output.AddPage();
                    page.Width = XUnit.FromPoint(photo.Width * scale);
                    page.Height = XUnit.FromPoint(photo.Height * scale);
                    using var picture = XImage.FromStream(stream);
                    using var canvas = XGraphics.FromPdfPage(page);
                    canvas.DrawImage(picture, 0, 0, page.Width.Point, page.Height.Point);
                }

                return SafeFile.Write(Rename(ordered[0], ".pdf"), file => output.Save(file, closeStream: false));
            }
            finally
            {
                streams.ForEach(stream => stream.Dispose());
            }
        });
    }

    private sealed class NothingToDoException(string reason) : Exception(reason);

    /// <param name="work">Gets a way to say which file it is on, so an error can name it.</param>
    private static FileOutcome Guard(string first, Func<Action<string>, string> work)
    {
        var current = first;
        try
        {
            return new FileOutcome(first, OutcomeKind.Done, work(path => current = path));
        }
        catch (NothingToDoException e)
        {
            return FileOutcome.Skip(first, e.Message);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // PDFsharp throws many exception types for damaged files.
            var name = Path.GetFileName(current);
            return FileOutcome.Fail(current, e switch
            {
                PdfReaderException when e.Message.Contains("password", StringComparison.OrdinalIgnoreCase) => $"{name} needs a password",
                IOException or UnauthorizedAccessException => e.Message,
                _ => $"{name} could not be read",
            });
        }
    }

    private static string Rename(string path, string ending) =>
        Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + ending);
}
