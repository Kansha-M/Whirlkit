#:project ../src/Whirlkit.Core/Whirlkit.Core.csproj
#:property TargetFramework=net10.0
#:property PublishAot=false
#:property PlatformTarget=AnyCPU
// Makes the file that people download, with the video tools inside:
//
//   dotnet run build/release.cs                  uses the tools fetched last time
//   dotnet run build/release.cs -- new-tools     gets the newest tools first
//
// On Windows the result is artifacts/Whirlkit.exe, on a Mac artifacts/Whirlkit.dmg.
using System.Diagnostics;
using System.Security.Cryptography;
using System.Xml.Linq;
using Whirlkit.Core;

if (!File.Exists("Whirlkit.slnx")) return Fail("Run this in the folder that has Whirlkit.slnx.");
var windows = OperatingSystem.IsWindows();
if (!windows && !OperatingSystem.IsMacOS()) return Fail("This needs Windows or a Mac.");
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

return windows ? ForWindows() : ForMac();

int ForWindows()
{
    if (!File.ReadLines(versions).Any(line => line.StartsWith("FFmpeg ")))
    {
        // "ffmpeg version N-119000-gabcdef1234-2026..." names the exact source it was made from.
        using var ffmpeg = Process.Start(new ProcessStartInfo(Path.Combine(tools, "ffmpeg.exe"), "-version") { RedirectStandardOutput = true })!;
        File.AppendAllLines(versions, ["FFmpeg " + ffmpeg.StandardOutput.ReadLine()!.Split(' ')[2]]);
    }

    foreach (var line in File.ReadLines(versions)) Console.WriteLine("  " + line);
    var output = Publish("src/Whirlkit", "win-x64", "-p:IncludeNativeLibrariesForSelfExtract=true", "-p:EnableCompressionInSingleFile=true");
    if (output is null) return Fail("The build failed.");

    var program = Path.Combine(output, "Whirlkit.exe");
    var plain = new FileInfo(program).Length;
    Console.WriteLine("Packing the tools (about a minute)");
    ToolPack.Append(tools, program);
    if (ToolPack.Find(program) is null) return Fail("The packed tools cannot be found again.");

    var finished = Path.Combine(artifacts, "Whirlkit.exe");
    File.Move(program, finished, overwrite: true);
    Console.WriteLine($"  program {ByteSize.Format(plain)} + tools {ByteSize.Format(new FileInfo(finished).Length - plain)}");
    return Finished(finished);
}

int ForMac()
{
    var ffmpeg = Path.Combine(artifacts, "ffmpeg");
    if (!File.Exists(Path.Combine(ffmpeg, "ffprobe")))
    {
        Console.WriteLine("Building FFmpeg (a few minutes, only the first time)");
        if (!Run("bash", "build/ffmpeg-mac.sh", ffmpeg)) return Fail("FFmpeg could not be built.");
    }

    foreach (var name in new[] { "ffmpeg", "ffprobe", "versions-ffmpeg.txt" }) File.Copy(Path.Combine(ffmpeg, name), Path.Combine(tools, name), overwrite: true);
    foreach (var licence in Directory.GetFiles(Path.Combine(ffmpeg, "licenses"))) File.Copy(licence, Path.Combine(tools, "licenses", Path.GetFileName(licence)), overwrite: true);
    foreach (var line in File.ReadLines(versions)) Console.WriteLine("  " + line);

    var output = Publish("src/Whirlkit.Mac", "osx-arm64");
    if (output is null) return Fail("The build failed.");

    Console.WriteLine("Putting the app together");
    var disk = Path.Combine(artifacts, "disk");
    if (Directory.Exists(disk)) Directory.Delete(disk, recursive: true);
    var app = Path.Combine(disk, "Whirlkit.app");
    var contents = Path.Combine(app, "Contents");
    Directory.CreateDirectory(Path.Combine(contents, "Resources"));
    var version = XDocument.Load("Directory.Build.props").Descendants("Version").Single().Value;
    File.WriteAllText(Path.Combine(contents, "Info.plist"), File.ReadAllText("src/Whirlkit.Mac/Info.plist").Replace("<string>VERSION</string>", $"<string>{version}</string>"));
    File.Copy("src/Whirlkit.Mac/Assets/Whirlkit.icns", Path.Combine(contents, "Resources", "Whirlkit.icns"));
    File.Copy("LICENSE", Path.Combine(contents, "Resources", "LICENSE.txt"));
    if (!Run("/usr/bin/ditto", "--arch", "arm64", output, Path.Combine(contents, "MacOS"))) return Fail("The app could not be copied.");
    // This keeps the links between files that yt-dlp has, and leaves out the half of each program that is for Intel Macs.
    if (!Run("/usr/bin/ditto", "--arch", "arm64", tools, Path.Combine(contents, "Resources", "tools"))) return Fail("The tools could not be copied.");

    // Without a paid Apple account this is not a real signature, but the Mac refuses to run a program with none.
    foreach (var library in Directory.GetFiles(Path.Combine(contents, "MacOS"), "*.dylib"))
        if (!Run("codesign", "--force", "--sign", "-", library)) return Fail("Signing failed.");
    if (!Run("codesign", "--force", "--sign", "-", app) || !Run("codesign", "--verify", "--strict", app)) return Fail("Signing failed.");

    File.CreateSymbolicLink(Path.Combine(disk, "Applications"), "/Applications");
    File.Copy("src/Whirlkit.Mac/Read me first.txt", Path.Combine(disk, "Read me first.txt"));
    var finished = Path.Combine(artifacts, "Whirlkit.dmg");
    File.Delete(finished);
    // The Mac looks through new files by itself and is then "busy" for a moment.
    for (var attempt = 1; !Run("hdiutil", "create", "-quiet", "-ov", "-volname", "Whirlkit", "-srcfolder", disk, "-format", "ULMO", finished); attempt++)
    {
        if (attempt == 5) return Fail("The disk image could not be made.");
        Thread.Sleep(5000);
    }

    return Finished(finished);
}

string? Publish(string project, string system, params string[] more)
{
    Console.WriteLine("Building");
    var output = Path.Combine(artifacts, "publish");
    if (Directory.Exists(output)) Directory.Delete(output, recursive: true);
    return Run("dotnet", ["publish", project, "-c", "Release", "-r", system, "--self-contained", "-v", "quiet", "-o", output, "-p:PublishSingleFile=true", "-p:DebugType=none", .. more]) ? output : null;
}

static bool Run(string program, params string[] options)
{
    using var process = Process.Start(new ProcessStartInfo(program, options))!;
    process.WaitForExit();
    return process.ExitCode == 0;
}

static int Finished(string file)
{
    using var stream = File.OpenRead(file);
    Console.WriteLine($"{file}\n  {ByteSize.Format(stream.Length)}, SHA-256 {Convert.ToHexStringLower(SHA256.HashData(stream))}");
    return 0;
}

static int Fail(string why)
{
    Console.Error.WriteLine(why);
    return 1;
}
