#:project ../src/Whirlkit.Core/Whirlkit.Core.csproj
#:property TargetFramework=net10.0-windows
#:property PublishAot=false
// Makes the Whirlkit.exe that people download, with the video tools inside:
//
//   dotnet run build/release.cs                  uses the tools fetched last time
//   dotnet run build/release.cs -- new-tools     gets the newest tools first
//
// The result is artifacts/Whirlkit.exe.
using System.Diagnostics;
using System.Security.Cryptography;
using Whirlkit.Core;

if (!File.Exists("Whirlkit.slnx")) return Fail("Run this in the folder that has Whirlkit.slnx.");
var artifacts = Path.GetFullPath("artifacts");
var tools = Path.Combine(artifacts, "tools");
var versions = Path.Combine(tools, VideoTools.VersionsFile);

if (args.Contains("new-tools") || !File.Exists(versions))
{
    Console.WriteLine("Getting the tools");
    if (Directory.Exists(tools)) Directory.Delete(tools, recursive: true);
    using var http = GitHubReleases.NewClient();
    await ToolFetcher.FetchAsync(new GitHubReleases(http), tools, line => Console.WriteLine("  " + line));

    // The licences ask that people can find them, and the source.
    var known = File.ReadLines(versions).ToDictionary(line => line.Split(' ')[0], line => line.Split(' ')[1]);
    foreach (var (name, address) in new[]
    {
        ("yt-dlp.txt", $"https://raw.githubusercontent.com/yt-dlp/yt-dlp/{known["yt-dlp"]}/LICENSE"),
        ("yt-dlp-third-party.txt", $"https://raw.githubusercontent.com/yt-dlp/yt-dlp/{known["yt-dlp"]}/THIRD_PARTY_LICENSES.txt"),
        ("QuickJS.txt", $"https://raw.githubusercontent.com/quickjs-ng/quickjs/{known["QuickJS"]}/LICENSE"),
    })
        File.WriteAllText(Path.Combine(tools, "licenses", name), await http.GetStringAsync(address));
}

if (!File.ReadLines(versions).Any(line => line.StartsWith("FFmpeg ")))
{
    // "ffmpeg version N-119000-gabcdef1234-2026..." names the exact source it was made from.
    using var ffmpeg = Process.Start(new ProcessStartInfo(Path.Combine(tools, "ffmpeg.exe"), "-version") { RedirectStandardOutput = true })!;
    File.AppendAllLines(versions, ["FFmpeg " + ffmpeg.StandardOutput.ReadLine()!.Split(' ')[2]]);
}

foreach (var line in File.ReadLines(versions)) Console.WriteLine("  " + line);

Console.WriteLine("Building");
var output = Path.Combine(artifacts, "publish");
if (Directory.Exists(output)) Directory.Delete(output, recursive: true);
using (var publish = Process.Start("dotnet",
    [
        "publish", "src/Whirlkit", "-c", "Release", "-r", "win-x64", "--self-contained", "-v", "quiet", "-o", output, "-p:PublishSingleFile=true",
        "-p:IncludeNativeLibrariesForSelfExtract=true", "-p:EnableCompressionInSingleFile=true", "-p:DebugType=none",
    ]))
{
    publish.WaitForExit();
    if (publish.ExitCode != 0) return Fail("The build failed.");
}

var program = Path.Combine(output, "Whirlkit.exe");
var plain = new FileInfo(program).Length;
Console.WriteLine("Packing the tools (about a minute)");
ToolPack.Append(tools, program);
if (ToolPack.Find(program) is null) return Fail("The packed tools cannot be found again.");

var finished = Path.Combine(artifacts, "Whirlkit.exe");
File.Move(program, finished, overwrite: true);
var total = new FileInfo(finished).Length;
Console.WriteLine($"{finished}\n  program {ByteSize.Format(plain)} + tools {ByteSize.Format(total - plain)} = {ByteSize.Format(total)}");
using (var stream = File.OpenRead(finished)) Console.WriteLine($"  SHA-256 {Convert.ToHexStringLower(SHA256.HashData(stream))}");
return 0;

static int Fail(string why)
{
    Console.Error.WriteLine(why);
    return 1;
}
