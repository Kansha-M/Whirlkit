using System.Diagnostics;
using ImageMagick;
using Whirlkit.Core;

namespace Whirlkit.Shell;

/// <summary>Reads text out of pictures with the reader built into the Mac. Works offline.</summary>
internal static class PictureText
{
    private const uint LargestSide = 5000;

    public static Task<string> ReadPhotoAsync(string path) => Task.Run(() =>
    {
        using var image = ImageTools.OpenUpright(path);
        if (Math.Max(image.Width, image.Height) > LargestSide) image.Resize(LargestSide, LargestSide);
        return Read(image.ToByteArray(MagickFormat.Png));
    });

    /// <summary>Lets the user drag a box with the Mac's own screenshot tool. Null if they pressed Escape.</summary>
    public static async Task<string?> ReadScreenAsync()
    {
        if (!Permission.Screen.Given())
        {
            Permission.Screen.Ask();
            throw new NoTextReaderException("Whirlkit may not see the screen yet",
                "Switch on Whirlkit in the settings that open now, under Privacy & Security. Then close and open Whirlkit once.");
        }

        var shot = Path.Combine(Path.GetTempPath(), $"whirlkit-{Guid.NewGuid():N}.png");
        try
        {
            using (var tool = Process.Start(new ProcessStartInfo("/usr/sbin/screencapture", ["-i", "-x", "-t", "png", shot]) { UseShellExecute = false })!)
                await tool.WaitForExitAsync();
            return File.Exists(shot) ? await Task.Run(() => Read(File.ReadAllBytes(shot))) : null;
        }
        finally
        {
            SafeFile.TryDelete(shot);
        }
    }

    internal static string Read(byte[] picture)
    {
        ObjC.Load("Vision");
        using var pool = new ObjC.Pool();
        var request = ObjC.New("VNRecognizeTextRequest");
        var handler = ObjC.Send(ObjC.Send(ObjC.Class("VNImageRequestHandler"), "alloc"), "initWithData:options:", ObjC.Data(picture), ObjC.Send(ObjC.Class("NSDictionary"), "dictionary"));
        try
        {
            ObjC.Send(request, "setAutomaticallyDetectsLanguage:", 1);
            if (!ObjC.Ask(handler, "performRequests:error:", ObjC.Send(ObjC.Class("NSArray"), "arrayWithObject:", request), 0))
                throw new NoTextReaderException("The Mac could not read this picture", "Try a sharper picture, or drag a bigger box.");
            var lines = ObjC.Items(ObjC.Send(request, "results"))
                .Select(found => ObjC.Text(ObjC.Send(ObjC.Send(ObjC.Send(found, "topCandidates:", 1), "firstObject"), "string")));
            return string.Join('\n', lines.OfType<string>());
        }
        finally
        {
            ObjC.Send(handler, "release");
            ObjC.Send(request, "release");
        }
    }
}
