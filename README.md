# Whirlkit

Every file tool, one spin away, for Windows and Mac. Select files in File Explorer or Finder, press **Ctrl+Alt+W** (**Control+Option+W** on a Mac), and pick what to do from a wheel at your mouse.

<img src="docs/wheel.png" width="300" alt="The Whirlkit wheel with the Convert options open"> <img src="docs/mac.png" width="520" alt="The wheel over a Finder window on a Mac, with the Compress options open">

## Get it

Both files are on the [releases page](https://github.com/Kansha-M/Whirlkit/releases/latest).

| | File | Needs |
|---|---|---|
| **Windows** | `Whirlkit.exe`. Put it where you want it and open it. | Windows 10 (2004 or newer) or 11, 64-bit |
| **Mac** | `Whirlkit.dmg`. Open it and drag Whirlkit to Applications. | macOS 14 or newer, Apple silicon (M1 or newer) |

Neither is signed with a paid certificate, so the first time your system warns you:

- **Windows:** "Windows protected your PC". Click *More info*, then *Run anyway*.
- **Mac:** "Whirlkit Not Opened". Press *Done*, not *Move to Trash*. Then open *System Settings → Privacy & Security*, scroll down and press *Open Anyway*. When you first use the wheel in Finder, the Mac asks whether Whirlkit may control Finder. It needs that to know which files you selected.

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
- **Without the shortcut, on Windows:** right-click files, a folder or an empty place and pick Whirlkit (in Windows 11 under "Show more options"), click the tray icon to choose files, or drop files on `Whirlkit.exe`.
- **Without the shortcut, on a Mac:** right-click files and pick Whirlkit under *Quick Actions* or *Services*, choose files from the icon in the menu bar, or drop files on the Whirlkit icon.

Colours, wheel size and the shortcut are under **Tools → Settings**. Whirlkit starts when you sign in unless you turn that off there. If another Windows program already uses Ctrl+Alt+W, Whirlkit picks a free shortcut and tells you.

## Your privacy

Everything happens on your computer. Whirlkit goes online for two things only: saving a video you asked for, and looking for updates once a day, which you can turn off.

Clipboard history stays in memory and is gone when Whirlkit closes. What a password manager marks as private is not remembered. Turning the history off in Settings forgets everything at once.

## Good to know

- **Clipboard** keeps the last 60 things, and up to 100 MB of pictures. A copied picture picked while File Explorer is in front is saved there as a PNG, because Explorer cannot paste pictures. It gets the name from the web page or window it was copied from, or the time if there is none.
- **Video and sound** work without internet: [FFmpeg](https://ffmpeg.org), [yt-dlp](https://github.com/yt-dlp/yt-dlp) and [QuickJS](https://github.com/quickjs-ng/quickjs) are inside `Whirlkit.exe`. The first time they are unpacked to `%LocalAppData%\Whirlkit\tools`, where they take about 235 MB. On a Mac they are part of the app.
- **Saving a video** from a link does need internet, of course. Once a week Whirlkit looks for a newer yt-dlp first, because sites change. Only save videos you are allowed to keep; some sites forbid downloads in their rules.
- A video that already plays everywhere is moved to MP4 without any loss. Subtitles are left out.
- **Text reading** uses the reader built into Windows or macOS, so it knows the languages your system has it for. Tamil is not one of them.
- **Size limit** leaves out camera details such as the date and place.
- Animated and multi-page images are skipped, and so are ZIPs and PDFs with a password.
- On Windows the shortcut and pasting do nothing while a program running as administrator is in front. That is a Windows rule.
- A Mac asks before a program may do some things. Pasting for you and reading text off the screen each need your yes, under **Tools → Settings**. Without it, Whirlkit puts what you picked on the clipboard and you press Command+V.
- On a Mac, Whirlkit tells you about a new version and opens its page, but does not install it by itself. After an update the Mac asks for those permissions again.

To remove Whirlkit from Windows, turn off "Start with Windows" and "Show in the right-click menu" in Settings, exit it, and delete `Whirlkit.exe` and `%LocalAppData%\Whirlkit`. On a Mac, turn off "Open when I log in", quit it, and move it from Applications to the Trash, together with `~/Library/Application Support/Whirlkit`.

## Build it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). The Windows app is built on Windows, the Mac app on a Mac.

```powershell
dotnet run --project src/Whirlkit          # Windows
dotnet run --project src/Whirlkit.Mac      # Mac
dotnet test --solution Whirlkit.slnx       # on Windows, everything but what needs a real Mac
```

To try a build without touching the Whirlkit you use, set `WHIRLKIT_HOME` to an empty folder first. It then keeps its own settings and runs beside the other one.

To make the file that people download, with .NET and the video tools inside:

```powershell
dotnet run build/release.cs
```

The result is `artifacts/Whirlkit.exe` or, on a Mac, `artifacts/Whirlkit.dmg`. Add `-- new-tools` to get the newest tools first. On a Mac this builds FFmpeg from source, which needs `brew install meson ninja nasm pkgconf`. When running from source, set `WHIRLKIT_TOOLS` to `artifacts/tools` to have the video tools.

Without a Mac: the *Mac* workflow under Actions builds the app on one of GitHub's, tests it there, and keeps `Whirlkit.dmg` for download.

- `src/Whirlkit.Core`: all the file work and the wheel's logic, shared by both apps. No windows, easy to test.
- `src/Whirlkit`: the Windows app, made with WPF.
- `src/Whirlkit.Mac`: the Mac app, made with Avalonia. `Shell` holds everything that talks to macOS.
- `tests/`: set `WHIRLKIT_SHOTS` to a folder to get pictures of every window. Tests with the real FFmpeg run when `WHIRLKIT_TOOLS` is set. The Windows tests that open real windows only run with `Whirlkit.Tests.exe -explicit only`. `mac-live.sh` uses the finished Mac app like a person would, on GitHub's Macs only.

### Releasing

1. Raise `Version` in `Directory.Build.props`, run `dotnet run build/release.cs -- new-tools` on Windows, and get `Whirlkit.dmg` from the *Mac* workflow.
2. Make a GitHub release with a tag such as `v1.1.0` and attach `Whirlkit.exe` and `Whirlkit.dmg`. The names must stay: Whirlkit looks for them when it updates.

Whirlkit looks for updates in the repository named by `UpdateRepository` in the two app projects. In a fork, put your own there, or leave it empty to never look.

## License

Developed by Kansha M. [MIT](LICENSE).

The code of Whirlkit is MIT. Whirlkit uses [Magick.NET](https://github.com/dlemstra/Magick.NET) (Apache 2.0), which includes [ImageMagick](https://imagemagick.org/license/), and [PDFsharp](https://github.com/empira/PDFsharp) 6.2 (MIT). Keep PDFsharp below 6.5: later versions are AGPL. The Mac app is made with [Avalonia](https://github.com/AvaloniaUI/Avalonia) (MIT), and most of its icons are from [Lucide](https://lucide.dev/license) (ISC).

The finished app also carries three separate programs that it starts when needed. They keep their own licences, which are unpacked next to them in `licenses`:

| Program | Licence | Source |
|---|---|---|
| FFmpeg for Windows, [built by the yt-dlp team](https://github.com/yt-dlp/FFmpeg-Builds) | GPL 3 | [FFmpeg/FFmpeg](https://github.com/FFmpeg/FFmpeg), at the commit in `versions.txt` |
| FFmpeg for Mac, built by [build/ffmpeg-mac.sh](build/ffmpeg-mac.sh) | GPL 3 | Every part is in `versions-ffmpeg.txt`, with its address and commit |
| yt-dlp, the finished program | GPL 3 as a whole; its own code is in the public domain | [yt-dlp/yt-dlp](https://github.com/yt-dlp/yt-dlp), at the version in `versions.txt` |
| QuickJS-NG | MIT | [quickjs-ng/quickjs](https://github.com/quickjs-ng/quickjs) |
