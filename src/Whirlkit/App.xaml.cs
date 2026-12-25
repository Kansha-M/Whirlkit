using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Whirlkit.Core;
using Whirlkit.Photo;
using Whirlkit.Shell;
using Whirlkit.Ui;
using Whirlkit.Wheel;

namespace Whirlkit;

public partial class App : Application
{
    private readonly HttpClient _http = GitHubReleases.NewClient();
    private readonly ClipboardLog _copied = new();
    private Settings _settings = new();
    private SingleInstance? _single;
    private GlobalHotkey? _hotkey;
    private ClipboardWatcher? _watcher;
    private TrayIcon? _tray;
    private MenuServer? _menu;
    private Toast _toast = null!;
    private ActionRunner _runner = null!;
    private VideoTools _videoTools = null!;
    private Updater _updater = null!;
    private WheelWindow? _wheel;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is [Updater.ReplaceArgument, var target, var oldProcess])
        {
            TakePlaceOf(target, int.Parse(oldProcess));
            return;
        }

        // Windows adds "-Embedding" when it starts Whirlkit for a click in the right-click menu.
        var paths = e.Args.Where(argument => argument != "-Embedding")
            .Select(argument => argument == RightClickMenu.FolderArgument ? argument : Path.GetFullPath(argument)).ToList();
        _single = SingleInstance.Claim(paths);
        if (_single is null)
        {
            Shutdown();
            return;
        }

        _settings = Settings.Load(out var firstRun);
        Theme.Apply(_settings.Surface, _settings.Accent);
        var releases = new GitHubReleases(_http);
        // WHIRLKIT_TOOLS names a folder with the tools, for running from source where there is no pack.
        _videoTools = new VideoTools(releases, Path.Combine(Settings.Folder, "tools"), ToolPack.Find(Environment.ProcessPath!), Environment.GetEnvironmentVariable("WHIRLKIT_TOOLS"));
        _updater = new Updater(releases, UpdateRepository(), typeof(App).Assembly.GetName().Version!, Environment.ProcessPath!);
        _toast = new Toast();
        _runner = new ActionRunner(_toast, () => _settings, _videoTools);
        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            ReportProblem(args.Exception);
        };

        _tray = new TrayIcon(ChooseFiles, () => ShowHistory(0), () => ShowSettings(), () => ShowHelp(), () => _runner.CanUndo, async () => await _runner.UndoAsync(), Shutdown);
        TakeShortcut(firstRun);
        WatchClipboard();
        SetUpInWindows();
        ListenToMenu();
        _single.Listen(OnStartedAgain);
        if (paths.Count > 0) OnStartedAgain(paths);
        LookForUpdatesDaily();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Not set when another Whirlkit was running and this one never really started.
        if (_single is not null) _runner?.Stop();
        _menu?.Dispose();
        _watcher?.Dispose();
        _hotkey?.Dispose();
        _tray?.Dispose();
        _single?.Dispose();
        _http.Dispose();
        base.OnExit(e);
    }

    private void ReportProblem(Exception problem)
    {
        Log.Write(problem);
        _toast.Show("Something went wrong", problem.Message);
    }

    /// <summary>This is a freshly downloaded Whirlkit. Move in, start from the usual place, and close.</summary>
    private async void TakePlaceOf(string target, int oldProcess)
    {
        try
        {
            await Updater.ReplaceAsync(Environment.ProcessPath!, target, oldProcess);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or TimeoutException)
        {
            // The old program is still whole. Start that one again.
            Log.Write(e);
        }

        Process.Start(new ProcessStartInfo(target) { UseShellExecute = false })?.Dispose();
        Shutdown();
    }

    private void TakeShortcut(bool firstRun)
    {
        var wanted = Hotkey.Parse(_settings.Hotkey) ?? Hotkey.Default;
        _hotkey = GlobalHotkey.Register([wanted, .. new[] { "Ctrl+Alt+W", "Ctrl+Alt+Q", "Ctrl+Alt+Shift+W" }.Select(text => Hotkey.Parse(text)!)]);
        if (_hotkey is null)
        {
            _toast.Show("No shortcut is free", "Other programs use them all. Click the Whirlkit icon near the clock instead.");
            return;
        }

        _hotkey.Pressed += OnHotkey;
        _tray!.Shortcut = _hotkey.Hotkey.Text;
        if (_hotkey.Hotkey != wanted)
            _toast.Show($"Press {_hotkey.Hotkey.Text}", $"Another program already uses {wanted.Text}.");
        else if (firstRun)
            _toast.Show("Whirlkit is ready", $"Select files in File Explorer, then press {wanted.Text}.\nIt starts with Windows. You can turn that off in Settings.",
                new ToastButton("What can it do?", () => ShowHelp()));
    }

    private void OnHotkey()
    {
        // The same shortcut closes the wheel again.
        if (_wheel is not null) _wheel.Dismiss();
        else
        {
            var front = Native.GetForegroundWindow();
            OpenWheel(ExplorerSelection.Read(front), front);
        }
    }

    /// <summary>Whirlkit was picked in File Explorer's right-click menu.</summary>
    private void OnMenuPicked(IReadOnlyList<string> paths)
    {
        // Explorer waits for this call to return, so open the wheel right after it.
        Dispatcher.BeginInvoke(() => OnStartedAgain(paths));
    }

    private void OnStartedAgain(IReadOnlyList<string> paths)
    {
        var front = Native.GetForegroundWindow();
        if (paths is [RightClickMenu.FolderArgument, var folder])
        {
            _wheel?.Dismiss();
            OpenWheel(new Selection(folder, [], []), front);
            return;
        }

        var files = paths.Where(File.Exists).ToList();
        var folders = paths.Where(Directory.Exists).ToList();
        if (files.Count + folders.Count > 0)
        {
            _wheel?.Dismiss();
            OpenWheel(new Selection(Path.GetDirectoryName(files.Concat(folders).First()), files, folders), front);
        }
        else if (_hotkey is not null)
        {
            _toast.Show("Whirlkit is already running", $"Select files in File Explorer, then press {_hotkey.Hotkey.Text}.");
        }
    }

    private void ChooseFiles()
    {
        var dialog = new OpenFileDialog { Title = "Choose files for Whirlkit", Multiselect = true };
        if (dialog.ShowDialog() != true || _wheel is not null) return;
        OpenWheel(new Selection(Path.GetDirectoryName(dialog.FileName), dialog.FileNames, []));
    }

    /// <param name="front">The window the user was in, if known.</param>
    private void OpenWheel(Selection selection, nint front = 0)
    {
        var slices = WheelMenu.Build(selection, DateTime.Today);
        _wheel = new WheelWindow(slices, Describe(selection), _settings.WheelScale);
        _wheel.Finished += async command =>
        {
            _wheel = null;
            if (command is not null) await RunAsync(command, selection, front);
        };
        _wheel.Open();
    }

    private Task RunAsync(WheelCommand command, Selection selection, nint front)
    {
        // Every window opened from the wheel can go back to it, with the same files.
        void Back() => OpenWheel(selection, front);

        switch (command)
        {
            case WheelCommand.CompressToLimit:
                var photos = selection.Files.Where(ImageTools.CanCompress).ToList();
                new LimitWindow(photos.Count, _settings.SizeLimit, async (bytes, text) =>
                {
                    ChangeSettings(_settings with { SizeLimit = text });
                    await _runner.CompressToAsync(photos, bytes);
                }) { Back = Back }.Present();
                return Task.CompletedTask;
            case WheelCommand.ConvertMedia(var format):
                var media = selection.Files.Where(file => MediaConvert.IsVideo(file) || MediaConvert.IsAudio(file)).ToList();
                return _runner.ConvertMediaAsync(media, format);
            case WheelCommand.Edit:
                return EditAsync(selection.Files.First(ImageTools.CanRead), Back);
            case WheelCommand.Rename:
                new RenameWindow(selection.Files, async plan => await _runner.RenameAsync(plan)) { Back = Back }.Present();
                return Task.CompletedTask;
            case WheelCommand.Video:
                var folder = selection.Folder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                new VideoWindow(SystemClipboard.CopiedLink()?.AbsoluteUri ?? "", folder, async request => await _runner.DownloadVideoAsync(request)) { Back = Back }.Present();
                return Task.CompletedTask;
            case WheelCommand.History:
                ShowHistory(front, Back);
                return Task.CompletedTask;
            case WheelCommand.Settings:
                ShowSettings(Back);
                return Task.CompletedTask;
            case WheelCommand.Help:
                ShowHelp(Back);
                return Task.CompletedTask;
            default:
                return _runner.RunAsync(command, selection);
        }
    }

    /// <param name="front">The window that was in front before Whirlkit. What is picked goes there.</param>
    /// <param name="back">Null when it was not opened from the wheel.</param>
    private void ShowHistory(nint front, Action? back = null)
    {
        var target = Paster.TargetFrom(front);
        Windows.OfType<HistoryWindow>().FirstOrDefault()?.Close();
        new HistoryWindow(_copied, _settings.ClipboardHistory, async entry => await PasteAsync(entry, target)) { Back = back }.Present();
    }

    private async Task PasteAsync(ClipboardEntry entry, nint target)
    {
        if (entry is ClipboardEntry.Files files && !files.Paths.Any(Path.Exists))
        {
            _toast.Show(files.Paths.Count == 1 ? "This file is no longer there" : "These files are no longer there", "They were moved or deleted after you copied them.");
            return;
        }

        // File Explorer cannot paste a picture, so save it in the open folder instead.
        if (entry is ClipboardEntry.Picture picture && ExplorerSelection.Read(target).Folder is { } folder)
        {
            try
            {
                var saved = SafeFile.Write(Path.Combine(folder, picture.Name + ".png"), stream => stream.Write(picture.Png));
                _toast.Show("Picture saved here", Path.GetFileName(saved));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _toast.Show("The picture could not be saved here", e.Message);
            }

            return;
        }

        if (!SystemClipboard.Put(entry)) _toast.Show("The clipboard is busy", "Another program is using it. Try again.");
        else if (!await Paster.PasteIntoAsync(target)) _toast.Show("Ready to paste", "Click where you want it and press Ctrl+V.");
    }

    private async Task EditAsync(string path, Action back)
    {
        try
        {
            var photo = await Task.Run(() => PhotoFile.Load(path));
            new EditWindow(Path.GetFileName(path), photo, async edited => await _runner.SavePhotoAsync(path, edited)) { Back = back }.Present();
        }
        catch (ImageMagick.MagickException e)
        {
            Log.Write(e);
            _toast.Show("This photo could not be opened");
        }
    }

    private void ShowSettings(Action? back = null)
    {
        if (BringBack<SettingsWindow>(back)) return;
        new SettingsWindow(new SettingsWindow.Host(() => _settings, ChangeSettings, () => _hotkey?.Hotkey.Text ?? "None", ChangeShortcut, _updater.Available, CheckNowAsync)) { Back = back }.Present();
    }

    private void ShowHelp(Action? back = null)
    {
        if (!BringBack<HelpWindow>(back)) new HelpWindow(_hotkey?.Hotkey.Text ?? "the shortcut") { Back = back }.Present();
    }

    /// <summary>Shows a window of this kind if one is open already.</summary>
    private bool BringBack<T>(Action? back) where T : AppWindow
    {
        if (Windows.OfType<T>().FirstOrDefault() is not { } open) return false;
        open.Back = back;
        open.Present();
        return true;
    }

    private void ChangeSettings(Settings settings)
    {
        _settings = settings;
        _settings.Save();
        Theme.Apply(settings.Surface, settings.Accent);
        WatchClipboard();
    }

    private bool ChangeShortcut(Hotkey hotkey)
    {
        if (_hotkey is null)
        {
            _hotkey = GlobalHotkey.Register([hotkey]);
            if (_hotkey is null) return false;
            _hotkey.Pressed += OnHotkey;
        }
        else if (!_hotkey.TryChange(hotkey))
        {
            return false;
        }

        _tray!.Shortcut = hotkey.Text;
        return true;
    }

    private void ListenToMenu()
    {
        if (Settings.OwnHome is not null) return;
        try
        {
            _menu = new MenuServer(OnMenuPicked);
        }
        catch (System.Runtime.InteropServices.COMException e)
        {
            // Everything else still works without the right-click menu.
            Log.Write(e);
        }
    }

    private void SetUpInWindows()
    {
#if !DEBUG
        // A second Whirlkit with its own home, or one being worked on, must not take over the user's entry.
        if (Settings.OwnHome is not null) return;
        StartWithWindows.Entry.SetUp(firstTime: !_settings.StartWithWindowsSetUp);
        RightClickMenu.Entry.SetUp(firstTime: !_settings.RightClickMenuSetUp);
        if (!_settings.StartWithWindowsSetUp || !_settings.RightClickMenuSetUp)
            ChangeSettings(_settings with { StartWithWindowsSetUp = true, RightClickMenuSetUp = true });
#endif
    }

    private void WatchClipboard()
    {
        if (_settings.ClipboardHistory)
        {
            _watcher ??= new ClipboardWatcher(_copied);
        }
        else if (_watcher is not null)
        {
            _watcher.Dispose();
            _watcher = null;
            _copied.Clear();
        }
    }

    private void LookForUpdatesDaily()
    {
        _ = _updater.RemoveLeftoverAsync();
        if (!_updater.Available) return;

        // Not right at sign-in, when the network may still be starting.
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        timer.Tick += async (_, _) =>
        {
            timer.Interval = TimeSpan.FromHours(24);
            if (_settings.CheckForUpdates) await CheckNowAsync();
        };
        timer.Start();
    }

    /// <summary>Offers a new version in a message if there is one. Returns a line for the settings window.</summary>
    private async Task<string> CheckNowAsync()
    {
        try
        {
            if (await _updater.CheckAsync() is not { } release) return "You have the newest version.";
            _toast.Show($"Whirlkit {release.Version} is out", "", new ToastButton("Update now", async () => await UpdateAsync(release)),
                new ToastButton("What is new", () => Process.Start(new ProcessStartInfo(release.Page.AbsoluteUri) { UseShellExecute = true })?.Dispose()));
            return $"Version {release.Version} is out.";
        }
        catch (Exception e) when (e is HttpRequestException or InvalidDataException or TaskCanceledException or System.Text.Json.JsonException)
        {
            Log.Write(e);
            return "GitHub could not be reached. Check your internet connection.";
        }
    }

    private async Task UpdateAsync(Release release)
    {
        using var cancel = new CancellationTokenSource();
        try
        {
            var size = release.File(Updater.AssetName).Size;
            _toast.ShowProgress("Updating Whirlkit", 0, cancel.Cancel);
            var fresh = await _updater.DownloadAsync(release, new Progress<long>(bytes => _toast.ShowProgress("Updating Whirlkit", (double)bytes / size, cancel.Cancel)), cancel.Token);

            Process.Start(new ProcessStartInfo(fresh, [Updater.ReplaceArgument, Environment.ProcessPath!, Environment.ProcessId.ToString()]) { UseShellExecute = false })?.Dispose();
            Shutdown();
        }
        catch (OperationCanceledException)
        {
            _toast.Show("Update cancelled");
        }
        catch (Exception e) when (e is HttpRequestException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Log.Write(e);
            _toast.Show("The update did not work", $"{e.Message}\nYou still have the version you had.");
        }
    }

    private static string UpdateRepository() => typeof(App).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(item => item.Key == "UpdateRepository")?.Value ?? "";

    internal static HubText Describe(Selection selection)
    {
        switch (selection.All)
        {
            case []:
                return new HubText("Nothing selected", "Pick files first");
            case [var only]:
                var kind = selection.Files.Count == 1
                    ? $"{Path.GetExtension(only).TrimStart('.').ToUpperInvariant()} · {ByteSize.Format(Size([only]))}".TrimStart(' ', '·')
                    : "Folder";
                return new HubText(Path.GetFileName(only), kind);
            default:
                var detail = selection.Files.Count == 0 ? "Folders" : ByteSize.Format(Size(selection.Files));
                return new HubText($"{selection.All.Count} items", detail);
        }
    }

    private static long Size(IEnumerable<string> files)
    {
        long total = 0;
        foreach (var file in files)
        {
            try { total += new FileInfo(file).Length; }
            catch (IOException) { }
        }

        return total;
    }
}
