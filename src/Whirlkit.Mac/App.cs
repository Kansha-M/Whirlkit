using System.Reflection;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Whirlkit.Core;
using Whirlkit.Photo;
using Whirlkit.Shell;
using Whirlkit.Ui;
using Whirlkit.Wheel;

namespace Whirlkit;

internal sealed class App : Application
{
    private readonly HttpClient _http = GitHubReleases.NewClient();
    private readonly ClipboardLog _copied = new();
    private Settings _settings = new();
    private FileStream? _onlyOne;
    private GlobalHotkey? _hotkey;
    private ClipboardWatcher? _watcher;
    private MenuBar? _menuBar;
    private Toast _toast = null!;
    private ActionRunner _runner = null!;
    private Updater _updater = null!;
    private WheelWindow? _wheel;

    /// <summary>True while the Mac's question about Finder is on the screen.</summary>
    private bool _asking;

    private IClassicDesktopStyleApplicationLifetime Desktop { get; set; } = null!;

    /// <summary>The shortcut in the words on a Mac's keyboard.</summary>
    private string Shortcut => _hotkey?.Hotkey.MacText ?? "";

    public override void Initialize()
    {
        Name = "Whirlkit";
        Styles.Add(new FluentTheme());
        Paint.Apply(Surface.Aubergine, Palette.Marigold);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        // Tests use this app too, without a desktop.
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        Desktop = desktop;
        Start();
    }

    private void Start()
    {
        if (!IsOnlyOne())
        {
            Desktop.Shutdown();
            return;
        }

        _settings = Settings.Load(out var firstRun);
        Paint.Apply(_settings.Surface, _settings.Accent);
        var releases = new GitHubReleases(_http);
        var tools = new VideoTools(releases, Path.Combine(Settings.Folder, "tools"), pack: null, ToolsFolder());
        _updater = new Updater(releases, UpdateRepository(), typeof(App).Assembly.GetName().Version!, Environment.ProcessPath!);
        _toast = new Toast();
        _runner = new ActionRunner(new Desk(_toast), () => _settings, tools);
        Dispatcher.UIThread.UnhandledException += (_, args) =>
        {
            args.Handled = true;
            Log.Write(args.Exception);
            _toast.Show("Something went wrong", args.Exception.Message);
        };
        Desktop.Exit += (_, _) => Stop();

        _menuBar = new MenuBar(ChooseFiles, () => ShowHistory(Mac.FrontProgram()), () => ShowSettings(), () => ShowHelp(), () => _runner.CanUndo, async () => await _runner.UndoAsync(), () => Desktop.Shutdown());
        TakeShortcut(firstRun);
        WatchClipboard();
        SetUpLogin();
        ServicesMenu.Listen(OnFilesGiven);
        Avalonia.Controls.Window.WindowClosedEvent.AddClassHandler<AppWindow>((_, _) => Dispatcher.UIThread.Post(async () =>
        {
            // The Back button opens the wheel, and some windows are followed by another.
            if (_wheel is null && !Desktop.Windows.OfType<AppWindow>().Any()) await Mac.LeaveFrontAsync();
        }));
        ListenForFiles();
        LookForUpdatesDaily();
    }

    private void Stop()
    {
        _runner.Stop();
        _watcher?.Dispose();
        _hotkey?.Dispose();
        _menuBar?.Dispose();
        _http.Dispose();
        _onlyOne?.Dispose();
    }

    /// <summary>The Mac itself starts an app only once. This also catches one that was started in an unusual way.</summary>
    private bool IsOnlyOne()
    {
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            _onlyOne = new FileStream(Path.Combine(Settings.Folder, "running"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>The tools are part of the app. WHIRLKIT_TOOLS names another folder, for running from source.</summary>
    private static string ToolsFolder() => Environment.GetEnvironmentVariable("WHIRLKIT_TOOLS")
        ?? (AtLogin.AppPath is { } app ? Path.Combine(app, "Contents", "Resources", "tools") : "none");

    private void TakeShortcut(bool firstRun)
    {
        var wanted = Hotkey.Parse(_settings.Hotkey) ?? Hotkey.Default;
        _hotkey = GlobalHotkey.Register([wanted, .. new[] { "Ctrl+Alt+W", "Ctrl+Alt+Q", "Ctrl+Alt+Shift+W" }.Select(text => Hotkey.Parse(text)!)]);
        _menuBar!.Shortcut = Shortcut;
        if (_hotkey is null)
        {
            _toast.Show("No shortcut is free", "Click the Whirlkit icon at the top of the screen instead.");
            return;
        }

        _hotkey.Pressed += OnHotkey;
        if (AtLogin.AppPath is { } app && AtLogin.IsTemporary(app))
            _toast.Show("Move Whirlkit to Applications", "Drag it from the window it came in to your Applications folder, quit this one, and open it there.");
        else if (_hotkey.Hotkey != wanted)
            _toast.Show($"Press {Shortcut}", $"{wanted.MacText} could not be used.");
        else if (firstRun)
            _toast.Show("Whirlkit is ready", $"Select files in Finder, then press {Shortcut}. The Mac then asks if Whirlkit may see your selection.\nIt opens when you log in. You can turn that off in Settings.",
                new MessageButton("What can it do?", () => ShowHelp()), new MessageButton("Settings", () => ShowSettings()));
    }

    private async void OnHotkey()
    {
        // The same shortcut closes the wheel again.
        if (_wheel is not null)
        {
            _wheel.Dismiss();
            return;
        }

        // The Mac's question about Finder is on the screen. The wheel opens by itself after the answer.
        if (_asking) return;

        var front = Mac.FrontProgram();
        if (front?.IsFinder == true && Permission.FinderNotAsked)
        {
            _asking = true;
            _toast.Show("The Mac asks about Finder", "Press Allow. That is how Whirlkit knows which files you selected. The Mac asks only once.");
            await Task.Run(Permission.AskAboutFinder);
            _asking = false;
            if (_wheel is not null) return;
        }

        var selection = Finder.Read(front, out var refused);
        OpenWheel(selection, front);
        if (refused)
            _toast.Show("Whirlkit cannot see what you selected", "Allow it to control Finder, under Privacy & Security, Automation.", new MessageButton("Open settings", Permission.Finder.Ask));
    }

    /// <summary>Files dropped on the icon, opened with Whirlkit, or picked in Finder's right-click menu.</summary>
    private void OnFilesGiven(IReadOnlyList<string> paths)
    {
        var files = paths.Where(File.Exists).ToList();
        var folders = paths.Where(Directory.Exists).ToList();
        if (files.Count + folders.Count == 0) return;
        _wheel?.Dismiss();
        OpenWheel(new Selection(Path.GetDirectoryName(files.Concat(folders).First()), files, folders), Mac.FrontProgram());
    }

    private void ListenForFiles()
    {
        if (this.TryGetFeature<IActivatableLifetime>() is not { } events) return;
        events.Activated += (_, e) =>
        {
            if (e is FileActivatedEventArgs { Files: var given }) OnFilesGiven([.. given.Select(file => file.TryGetLocalPath()).OfType<string>()]);
            else if (e.Kind == ActivationKind.Reopen && !Desktop.Windows.OfType<AppWindow>().Any())
                _toast.Show("Whirlkit is already open", $"Select files in Finder, then press {Shortcut}.", new MessageButton("Settings", () => ShowSettings()), new MessageButton("Help", () => ShowHelp()));
        };
    }

    private async void ChooseFiles()
    {
        // The Mac's own file window has to belong to a window. The message window is always there.
        Mac.ComeToFront();
        var picked = await _toast.Files.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Choose files for Whirlkit", AllowMultiple = true });
        if (_wheel is null) OnFilesGiven([.. picked.Select(file => file.TryGetLocalPath()).OfType<string>()]);
    }

    /// <param name="front">The program the user was in, if known.</param>
    private void OpenWheel(Selection selection, RunningProgram? front)
    {
        _wheel = new WheelWindow(WheelMenu.Build(selection, DateTime.Today), HubText.For(selection), _settings.WheelScale);
        _wheel.Finished += async command =>
        {
            _wheel = null;
            // Give the keyboard back to where it was, unless a window of ours comes next.
            if (front is not null && !OpensWindow(command) && !Desktop.Windows.OfType<AppWindow>().Any()) await Mac.GoBackToAsync(front);
            if (command is not null) await RunAsync(command, selection, front);
        };
        _wheel.Open();
    }

    private static bool OpensWindow(WheelCommand? command) => command is WheelCommand.CompressToLimit or WheelCommand.Edit or WheelCommand.Rename
        or WheelCommand.Video or WheelCommand.History or WheelCommand.Settings or WheelCommand.Help;

    private Task RunAsync(WheelCommand command, Selection selection, RunningProgram? front)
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
                return _runner.ConvertMediaAsync([.. selection.Files.Where(file => MediaConvert.IsVideo(file) || MediaConvert.IsAudio(file))], format);
            case WheelCommand.Edit:
                return EditAsync(selection.Files.First(ImageTools.CanRead), Back);
            case WheelCommand.Rename:
                new RenameWindow(selection.Files, async plan => await _runner.RenameAsync(plan)) { Back = Back }.Present();
                return Task.CompletedTask;
            case WheelCommand.Video:
                var folder = selection.Folder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                new VideoWindow(SystemClipboard.Shared.CopiedLink()?.AbsoluteUri ?? "", folder, async request => await _runner.DownloadVideoAsync(request)) { Back = Back }.Present();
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

    /// <param name="front">The program that was in front before Whirlkit. What is picked goes there.</param>
    /// <param name="back">Null when it was not opened from the wheel.</param>
    private void ShowHistory(RunningProgram? front, Action? back = null)
    {
        Desktop.Windows.OfType<HistoryWindow>().FirstOrDefault()?.Close();
        new HistoryWindow(_copied, _settings.ClipboardHistory, async entry => await PasteAsync(entry, front)) { Back = back }.Present();
    }

    private async Task PasteAsync(ClipboardEntry entry, RunningProgram? target)
    {
        if (entry is ClipboardEntry.Files files && !files.Paths.Any(Path.Exists))
        {
            _toast.Show(files.Paths.Count == 1 ? "This file is no longer there" : "These files are no longer there", "They were moved or deleted after you copied them.");
            return;
        }

        // Finder cannot paste a picture, so save it in the open folder instead.
        if (entry is ClipboardEntry.Picture picture && Finder.Read(target, out _).Folder is { } folder)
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

            await Mac.GoBackToAsync(target!);
            return;
        }

        if (!SystemClipboard.Shared.Put(entry)) _toast.Show("That could not be copied", "Try again.");
        else if (!await Paster.PasteIntoAsync(target))
            _toast.Show("Ready to paste", "Press Command+V where you want it.", Permission.Paste.Given() ? [] : [new MessageButton("Let Whirlkit paste for me", Permission.Paste.Ask)]);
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
        new SettingsWindow(new SettingsWindow.Host(() => _settings, ChangeSettings, () => Shortcut, ChangeShortcut, _updater.Available, CheckNowAsync, AtLogin.Entry,
            [Permission.Finder, Permission.Paste, Permission.Screen])) { Back = back }.Present();
    }

    private void ShowHelp(Action? back = null)
    {
        if (!BringBack<HelpWindow>(back)) new HelpWindow(Shortcut.Length > 0 ? Shortcut : "the shortcut") { Back = back }.Present();
    }

    /// <summary>Shows a window of this kind if one is open already.</summary>
    private bool BringBack<T>(Action? back) where T : AppWindow
    {
        if (Desktop.Windows.OfType<T>().FirstOrDefault() is not { } open) return false;
        open.Back = back;
        open.Present();
        return true;
    }

    private void ChangeSettings(Settings settings)
    {
        _settings = settings;
        _settings.Save();
        Paint.Apply(settings.Surface, settings.Accent);
        WatchClipboard();
    }

    private bool ChangeShortcut(Hotkey hotkey)
    {
        if (_hotkey?.TryChange(hotkey) != true) return false;
        _menuBar!.Shortcut = Shortcut;
        return true;
    }

    private void SetUpLogin()
    {
        if (Settings.OwnHome is not null || AtLogin.Entry is not { } entry || _settings.StartWithWindowsSetUp) return;
        try
        {
            entry.Enabled = true;
            ChangeSettings(_settings with { StartWithWindowsSetUp = true });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write(e);
        }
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
        if (!_updater.Available) return;

        // Not right after signing in, when the network may still be starting.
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
            // A release can come without a file for the Mac.
            if (await _updater.CheckAsync() is not { } release || !release.Files.Any(file => file.Name.EndsWith(".dmg", StringComparison.OrdinalIgnoreCase)))
                return "You have the newest version.";
            _toast.Show($"Whirlkit {release.Version} is out", "", new MessageButton("Get it", () => Mac.Open(release.Page.AbsoluteUri)));
            return $"Version {release.Version} is out.";
        }
        catch (Exception e) when (e is HttpRequestException or InvalidDataException or TaskCanceledException or JsonException)
        {
            Log.Write(e);
            return "GitHub could not be reached. Check your internet connection.";
        }
    }

    private static string UpdateRepository() => typeof(App).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(item => item.Key == "UpdateRepository")?.Value ?? "";
}
