namespace Whirlkit.Core;

/// <summary>A button in a message.</summary>
public sealed record MessageButton(string Label, Action Click);

/// <summary>What the tools need from the app around them. Windows and Mac each have their own.</summary>
public interface IDesk
{
    /// <summary>"Recycle Bin" or "Trash".</summary>
    string BinName { get; }

    void Show(string title, string detail = "", params MessageButton[] buttons);

    /// <summary>Stays up until the next message.</summary>
    /// <param name="fraction">0 to 1, or null while there is nothing to measure.</param>
    void ShowProgress(string title, double? fraction, Action? cancel);

    /// <summary>Returns false if the user said no or it failed.</summary>
    Task<bool> ThrowAwayAsync(IReadOnlyList<string> paths);

    /// <summary>Opens the folder of a file with the file selected.</summary>
    void ShowInFolder(string path);

    /// <summary>Returns false if another program kept the clipboard locked.</summary>
    bool CopyText(string text);

    /// <summary>The words in a photo. Throws <see cref="NoTextReaderException"/> if the system cannot read any.</summary>
    Task<string> ReadPhotoAsync(string path);

    /// <summary>Lets the user pick a part of the screen and reads it. Null if they changed their mind.</summary>
    Task<string?> ReadScreenAsync();
}

/// <summary>The system has nothing to read text with. The message says what to do about it.</summary>
public sealed class NoTextReaderException(string title, string advice) : Exception(advice)
{
    public string Title { get; } = title;
}

/// <summary>Does what was picked on the wheel and tells the user how it went.</summary>
public sealed class ActionRunner(IDesk desk, Func<Settings> settings, VideoTools videoTools)
{
    private readonly SemaphoreSlim _oneAtATime = new(1);
    private readonly SemaphoreSlim _oneMediaAtATime = new(1);
    private readonly CancellationTokenSource _closing = new();
    private Task _converting = Task.CompletedTask;
    private Task _downloading = Task.CompletedTask;
    private Func<Task>? _undo;

    public bool CanUndo => _undo is not null;

    /// <summary>
    /// Call when Whirlkit closes. Stops FFmpeg and yt-dlp, which would go on alone, and gives them a moment to
    /// clear away their unfinished file.
    /// </summary>
    public void Stop()
    {
        _closing.Cancel();
        try { Task.WaitAll([_converting, _downloading], 3000); }
        catch (AggregateException) { }
    }

    /// <summary>Everything that needs no further question. Commands that open a window are handled by the app.</summary>
    public Task RunAsync(WheelCommand command, Selection selection) => InTurnAsync(() => command switch
    {
        WheelCommand.Compress(var level) => EachPhotoAsync("Compressing", "compressed",
            selection.Files.Where(ImageTools.CanCompress), path => ImageTools.Compress(path, level)),
        WheelCommand.Reduce(var target) => EachPhotoAsync("Reducing", "reduced",
            selection.Files.Where(ImageTools.CanReduce), path => ImageTools.Reduce(path, target)),
        WheelCommand.Convert(var format) => EachPhotoAsync("Converting", "converted",
            selection.Files.Where(ImageTools.CanRead), path => ImageTools.Convert(path, format, settings().ConvertQuality)),
        WheelCommand.PhotosToPdf => MakeOneAsync("Making a PDF", "PDF ready",
            (_, cancel) => PdfTools.FromPhotos([.. selection.Files.Where(ImageTools.CanRead)], cancel)),
        WheelCommand.Zip => MakeOneAsync("Making a ZIP", "ZIP ready", (progress, cancel) => ZipTools.Create(selection.All, progress, cancel)),
        WheelCommand.Unzip => EachAsync("Opening", "ZIP", "opened", selection.Files.Where(ZipTools.IsZip), ZipTools.Extract),
        WheelCommand.MergePdf => MakeOneAsync("Joining PDFs", "PDFs joined", (_, _) => PdfTools.Merge([.. selection.Files.Where(PdfTools.IsPdf)])),
        WheelCommand.SplitPdf => EachAsync("Splitting", "PDF", "split", selection.Files.Where(PdfTools.IsPdf), PdfTools.Split),
        WheelCommand.Organize(var by) => OrganizeAsync(selection.Files, by),
        WheelCommand.PhotoText => ReadTextAsync(async () => await desk.ReadPhotoAsync(selection.Files.First(ImageTools.CanRead))),
        WheelCommand.ScreenText => ReadScreenAsync(),
        _ => throw new ArgumentOutOfRangeException(nameof(command), command, "This command opens a window"),
    });

    public Task CompressToAsync(IEnumerable<string> photos, long maxBytes) => InTurnAsync(() =>
        EachPhotoAsync("Compressing", "compressed", photos, path => ImageTools.CompressTo(path, maxBytes)));

    public Task RenameAsync(IReadOnlyList<RenameStep> plan) => InTurnAsync(async () =>
    {
        IReadOnlyList<MovedFile> moves;
        try
        {
            moves = await Task.Run(() => Renamer.Apply(plan));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            desk.Show("Nothing was renamed", e.Message);
            return;
        }

        _undo = async () =>
        {
            try
            {
                await Task.Run(() => Renamer.Undo(moves));
                desk.Show("The old names are back");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                desk.Show("The names could not be put back", e.Message);
            }
        };
        desk.Show($"{WheelMenu.Count(moves.Count, "file")} renamed", "", UndoButton());
    });

    /// <summary>Downloads run beside everything else: they can take long, and only wait for the network.</summary>
    public async Task DownloadVideoAsync(VideoRequest request)
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        var running = true;
        try
        {
            await PrepareToolsAsync();
            if (videoTools.ShouldLookForNewer)
            {
                desk.ShowProgress("Looking for a newer video downloader", null, cancel.Cancel);
                // The one we have may still work, so a problem here is no reason to stop.
                try { await videoTools.GetNewerAsync(cancel.Token); }
                catch (Exception e) when (e is HttpRequestException or InvalidDataException or IOException or UnauthorizedAccessException) { Log.Write(e); }
            }

            desk.ShowProgress("Downloading the video", null, cancel.Cancel);
            var progress = new Progress<double>(fraction => { if (running) desk.ShowProgress("Downloading the video", fraction, cancel.Cancel); });
            var download = Task.Run(() => VideoDownload.RunAsync(request, videoTools, progress, cancel.Token));
            _downloading = download;
            var result = await download;
            running = false;

            if (result.Kind == OutcomeKind.Done)
                desk.Show("Video saved", $"{Path.GetFileName(result.Output)} · {ByteSize.Format(result.BytesAfter)}", ShowButton(result.Output!));
            else
                desk.Show(result.Kind == OutcomeKind.Skipped ? "Download cancelled" : "The video could not be saved", result.Kind == OutcomeKind.Skipped ? "" : result.Reason!);
        }
        catch (OperationCanceledException)
        {
            running = false;
            desk.Show("Download cancelled");
        }
        catch (Exception e) when (e is HttpRequestException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            running = false;
            Log.Write(e);
            desk.Show("The video could not be saved", e.Message);
        }
    }

    /// <summary>Converts video and sound, one after the other: FFmpeg already uses the whole processor for one.</summary>
    public async Task ConvertMediaAsync(IReadOnlyList<string> files, MediaFormat to)
    {
        await _oneMediaAtATime.WaitAsync();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        var running = true;
        try
        {
            await PrepareToolsAsync();
            var title = files.Count == 1 ? $"Converting {Path.GetFileName(files[0])}" : $"Converting {files.Count} files";
            desk.ShowProgress(title, 0, cancel.Cancel);
            var results = new List<FileOutcome>();
            foreach (var file in files)
            {
                var before = results.Count;
                var progress = new Progress<double>(fraction => { if (running) desk.ShowProgress(title, (before + fraction) / files.Count, cancel.Cancel); });
                var conversion = Task.Run(() => MediaConvert.RunAsync(file, to, settings().ConvertQuality, videoTools, progress, cancel.Token));
                _converting = conversion;
                var result = await conversion;
                if (cancel.IsCancellationRequested) break;
                results.Add(result);
            }

            running = false;
            var (done, detail) = results.Count == 0 ? ("Cancelled", "Nothing was changed.") : Summary.Files("file", "converted", results);
            Finish(done, detail, [.. results.Select(result => result.Output).OfType<string>()]);
        }
        catch (OperationCanceledException)
        {
            running = false;
            desk.Show("Cancelled", "Nothing was changed.");
        }
        catch (Exception e) when (e is HttpRequestException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            running = false;
            Log.Write(e);
            desk.Show("The files could not be converted", e.Message);
        }
        finally
        {
            _oneMediaAtATime.Release();
        }
    }

    public Task SavePhotoAsync(string original, Pixels photo) => InTurnAsync(async () =>
    {
        desk.ShowProgress("Saving the photo", null, null);
        var result = await Task.Run(() => PhotoFile.Save(original, photo));
        if (result.Output is { } output) Finish("Photo saved", Path.GetFileName(output), [output]);
        else desk.Show("The photo was not saved", result.Reason!);
    });

    /// <summary>On Windows the tools are inside Whirlkit.exe, and the first time they have to be unpacked.</summary>
    private async Task PrepareToolsAsync()
    {
        if (File.Exists(videoTools.Converter)) return;
        desk.ShowProgress("Getting ready, only this once", null, null);
        await Task.Run(videoTools.Prepare);
    }

    /// <summary>Takes back the last change to files.</summary>
    public async Task UndoAsync()
    {
        if (_undo is not { } undo) return;
        _undo = null;
        await undo();
    }

    private async Task InTurnAsync(Func<Task> action)
    {
        await _oneAtATime.WaitAsync();
        try { await action(); }
        finally { _oneAtATime.Release(); }
    }

    private Task EachPhotoAsync(string doing, string done, IEnumerable<string> photos, Func<string, FileOutcome> work) =>
        EachAsync(doing, "photo", done, photos, work);

    /// <summary>Runs the same work on several files, a few at a time, with progress, Cancel and Undo.</summary>
    private async Task EachAsync(string doing, string noun, string done, IEnumerable<string> selected, Func<string, FileOutcome> work)
    {
        var files = selected.ToList();
        var outcomes = new FileOutcome?[files.Count];
        using var cancel = new CancellationTokenSource();
        var finished = 0;
        var running = true;

        void Report(int count)
        {
            // Reports arrive through the UI queue, so a late one could otherwise cover the final message.
            if (running) desk.ShowProgress($"{doing} {WheelMenu.Count(files.Count, noun)}", files.Count == 1 ? null : (double)count / files.Count, cancel.Cancel);
        }

        Report(0);
        IProgress<int> progress = new Progress<int>(Report);
        try
        {
            // Big photos need a lot of memory each.
            var options = new ParallelOptions
            {
                MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4),
                CancellationToken = cancel.Token,
            };
            await Task.Run(() => Parallel.For(0, files.Count, options, index =>
            {
                outcomes[index] = work(files[index]);
                progress.Report(Interlocked.Increment(ref finished));
            }), CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            // Files finished before Cancel are kept and reported below. Undo removes them.
        }

        running = false;
        var results = outcomes.OfType<FileOutcome>().ToList();
        var (title, detail) = results.Count == 0 ? ("Cancelled", "Nothing was changed.") : Summary.Files(noun, done, results);
        Finish(title, detail, [.. results.Select(result => result.Output).OfType<string>()]);
    }

    /// <summary>Turns the whole selection into one new file.</summary>
    private async Task MakeOneAsync(string doing, string done, Func<IProgress<double>, CancellationToken, FileOutcome> work)
    {
        using var cancel = new CancellationTokenSource();
        var running = true;
        desk.ShowProgress(doing, null, cancel.Cancel);
        var progress = new Progress<double>(fraction => { if (running) desk.ShowProgress(doing, fraction, cancel.Cancel); });
        try
        {
            var result = await Task.Run(() => work(progress, cancel.Token));
            running = false;
            if (result.Output is { } output) Finish(done, Path.GetFileName(output), [output]);
            else desk.Show("That did not work", result.Reason!);
        }
        catch (OperationCanceledException)
        {
            running = false;
            desk.Show("Cancelled", "Nothing was changed.");
        }
    }

    private void Finish(string title, string detail, IReadOnlyList<string> outputs)
    {
        if (outputs.Count == 0)
        {
            desk.Show(title, detail);
            return;
        }

        _undo = async () =>
        {
            var existing = outputs.Where(Path.Exists).ToList();
            if (existing.Count == 0 || await desk.ThrowAwayAsync(existing))
                desk.Show("Undone", $"What was made is in the {desk.BinName}. Your originals were never changed.");
        };
        desk.Show(title, detail, ShowButton(outputs[0]), UndoButton());
    }

    private async Task OrganizeAsync(IReadOnlyList<string> files, OrganizeBy by)
    {
        var result = await Task.Run(() => Organizer.Organize(files, by));
        var (title, detail) = Summary.Organized(result);
        if (result.Moved.Count == 0)
        {
            desk.Show(title, detail);
            return;
        }

        _undo = async () =>
        {
            var failed = await Task.Run(() => Organizer.Undo(result));
            desk.Show(failed == 0 ? "Everything is back where it was" : $"{WheelMenu.Count(failed, "file")} could not be moved back");
        };
        desk.Show(title, detail, UndoButton());
    }

    private async Task ReadScreenAsync()
    {
        // Give the wheel time to disappear, so it is not in the picture.
        await Task.Delay(200);
        await ReadTextAsync(desk.ReadScreenAsync);
    }

    private async Task ReadTextAsync(Func<Task<string?>> read)
    {
        try
        {
            if (await read() is not { } text) return;
            if (text.Length == 0) desk.Show("No text found", "Try a sharper picture, or drag a bigger box.");
            else if (desk.CopyText(text)) desk.Show("Text copied", new ClipboardEntry.Text(text).Preview);
            else ClipboardBusy();
        }
        catch (NoTextReaderException e)
        {
            desk.Show(e.Title, e.Message);
        }
        catch (ImageMagick.MagickException)
        {
            desk.Show("This picture could not be read");
        }
    }

    private void ClipboardBusy() => desk.Show("The clipboard is busy", "Another program is using it. Try again.");

    private MessageButton UndoButton() => new("Undo", async () => await UndoAsync());

    private MessageButton ShowButton(string path) => new("Show", () => desk.ShowInFolder(path));
}
