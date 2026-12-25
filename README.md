# Whirlkit

Every file tool, one spin away. Select files in Windows File Explorer, press **Ctrl+Alt+W**, and pick what to do from a wheel at your mouse.

<img src="docs/wheel.png" width="430" alt="The Whirlkit wheel with the Convert options open">

## What it does

| Slice | What you can do |
|---|---|
| **Compress** | Make JPG, PNG and WebP photos smaller: Best, Balanced, Smallest, or under a size you type, such as 200 KB |
| **Reduce** | Fewer pixels: half, or 1920, 1280 or 800 px on the longest side. Never makes a photo bigger |
| **Convert** | Photos to JPG, PNG, WebP, GIF or ICO, or several photos into one PDF. Also reads HEIC, AVIF, TIFF, BMP, PSD and camera RAW. Video to MP4, WebM, GIF, MP3, M4A or WAV, and songs to MP3, M4A, WAV, FLAC or OGG |
| **Edit** | Crop one photo (also to passport size), turn or mirror it, and draw arrows, boxes, lines and words on it |
| **Organize** | Sort files into folders by type, month or date, or rename many at once |
| **ZIP · PDF** | Make or open a ZIP, join PDFs, split a PDF into pages |
| **Clipboard** | Everything you copied: text, pictures, PDFs and other files. Click one and it is pasted where you were |
| **Tools** | Copy text off the screen or out of a photo, save a video from a link, settings, help |

Photo, video, PDF and ZIP tools always make a new file next to the original, which is never changed. They can be undone from the message that follows, and so can Organize and Rename.

## Using the wheel

- **Mouse:** point at a slice, then click one of its options. A clicked slice stays open while you move to its options. Click the middle to go back, or anywhere outside to close.
- **Keyboard:** arrow keys and Enter, or the number keys: 1 is the slice at the top, and the rest follow clockwise. The options work the same way. Esc goes back.
- **Without the shortcut:** right-click files, a folder or an empty place and pick Whirlkit (in Windows 11 under "Show more options"), click the tray icon to choose files, or drop files on `Whirlkit.exe`.

Colours, wheel size and the shortcut are under **Tools → Settings**. Whirlkit starts with Windows unless you turn that off there. If another program already uses Ctrl+Alt+W, Whirlkit picks a free shortcut and tells you.

## Your privacy

Everything happens on your PC. Whirlkit goes online for two things only: saving a video you asked for, and looking for updates once a day, which you can turn off.

Clipboard history stays in memory and is gone when Whirlkit closes. What a password manager marks as private is not remembered. Turning the history off in Settings forgets everything at once.

## Good to know

- **Clipboard** keeps the last 60 things, and up to 100 MB of pictures. A copied picture picked while File Explorer is in front is saved there as a PNG, because Explorer cannot paste pictures. It gets the name from the web page or window it was copied from, or the time if there is none.
- **Video and sound** work without internet: [FFmpeg](https://ffmpeg.org), [yt-dlp](https://github.com/yt-dlp/yt-dlp) and [QuickJS](https://github.com/quickjs-ng/quickjs) are inside `Whirlkit.exe`. The first time they are unpacked to `%LocalAppData%\Whirlkit\tools`, where they take about 235 MB.
- **Saving a video** from a link does need internet, of course. Once a week Whirlkit looks for a newer yt-dlp first, because sites change. Only save videos you are allowed to keep; some sites forbid downloads in their rules.
- A video that already plays everywhere is moved to MP4 without any loss. Subtitles are left out.
- **Text reading** uses the reader built into Windows, so it knows the languages Windows has it for. Tamil is not one of them.
- **Size limit** leaves out camera details such as the date and place.
- Animated and multi-page images are skipped, and so are ZIPs and PDFs with a password.
- The shortcut and pasting do nothing while a program running as administrator is in front. That is a Windows rule.

To remove Whirlkit, turn off "Start with Windows" and "Show in the right-click menu" in Settings, exit it, and delete `Whirlkit.exe` and `%LocalAppData%\Whirlkit`.

## Build it

You need Windows 10 (2004 or newer) or 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet run --project src/Whirlkit
dotnet test --solution Whirlkit.slnx
```

To try a build without touching the Whirlkit you use, set `WHIRLKIT_HOME` to an empty folder first. It then keeps its own settings and runs beside the other one.

To make the `Whirlkit.exe` that people download, with .NET and the video tools inside:

```powershell
dotnet run build/release.cs
```

The result is `artifacts/Whirlkit.exe`. Add `-- new-tools` to get the newest FFmpeg, yt-dlp and QuickJS first. When running from source, set `WHIRLKIT_TOOLS` to `artifacts/tools` to have the video tools.

- `src/Whirlkit.Core`: all the file work and the wheel's logic. No windows, easy to test.
- `src/Whirlkit`: the wheel, the windows, and everything that talks to Windows.
- `tests/`: set `WHIRLKIT_SHOTS` to a folder to get pictures of every window. Tests with the real FFmpeg run when `WHIRLKIT_TOOLS` is set. The tests that open real windows only run with `Whirlkit.Tests.exe -explicit only`.

### Releasing

1. Raise `Version` in `Directory.Build.props` and run `dotnet run build/release.cs -- new-tools`.
2. Make a GitHub release with a tag such as `v1.1.0` and attach `artifacts/Whirlkit.exe`.

Whirlkit looks for updates in the repository named by `UpdateRepository` in `src/Whirlkit/Whirlkit.csproj`. In a fork, put your own there, or leave it empty to never look.

## License

Developed by Kansha M. [MIT](LICENSE).

The code of Whirlkit is MIT. Whirlkit uses [Magick.NET](https://github.com/dlemstra/Magick.NET) (Apache 2.0), which includes [ImageMagick](https://imagemagick.org/license/), and [PDFsharp](https://github.com/empira/PDFsharp) 6.2 (MIT). Keep PDFsharp below 6.5: later versions are AGPL.

The finished `Whirlkit.exe` also carries three separate programs that it starts when needed. They keep their own licences, which are unpacked next to them in `licenses`:

| Program | Licence | Source |
|---|---|---|
| FFmpeg, [built by the yt-dlp team](https://github.com/yt-dlp/FFmpeg-Builds) | GPL 3 | [FFmpeg/FFmpeg](https://github.com/FFmpeg/FFmpeg), at the commit in `versions.txt` |
| yt-dlp, the Windows program | GPL 3 as a whole; its own code is in the public domain | [yt-dlp/yt-dlp](https://github.com/yt-dlp/yt-dlp), at the version in `versions.txt` |
| QuickJS-NG | MIT | [quickjs-ng/quickjs](https://github.com/quickjs-ng/quickjs) |
