using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using Whirlkit.Core;

namespace Whirlkit.Shell;

/// <summary>
/// Keeps one Whirlkit running. Starting it again (for example by dropping files on Whirlkit.exe)
/// hands the files to the one that is already there.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    /// <summary>A Whirlkit with its own WHIRLKIT_HOME counts as a different program.</summary>
    private static readonly string Name = Settings.OwnHome is { } home
        ? "Whirlkit-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(home.ToUpperInvariant())))[..12]
        : "Whirlkit";

    private static readonly string PipeName = $"{Name}-{Process.GetCurrentProcess().SessionId}";
    private readonly Mutex _mutex;
    private readonly CancellationTokenSource _stop = new();

    private SingleInstance(Mutex mutex) => _mutex = mutex;

    /// <summary>Returns null when another Whirlkit is running and has been given the paths.</summary>
    public static SingleInstance? Claim(IReadOnlyList<string> paths)
    {
        var mutex = new Mutex(initiallyOwned: true, $@"Local\{Name}", out var first);
        if (first) return new SingleInstance(mutex);

        mutex.Dispose();
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(2000);
            // Windows only lets the program the user just started pass on the right to come to the front.
            Native.AllowSetForegroundWindow(Native.AnyProcess);
            using var writer = new StreamWriter(pipe);
            foreach (var path in paths) writer.WriteLine(path);
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
        {
            Log.Write(e);
        }

        return null;
    }

    /// <summary>Calls <paramref name="received"/> on the current (UI) thread each time Whirlkit is started again.</summary>
    public async void Listen(Action<IReadOnlyList<string>> received)
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(_stop.Token);
                using var reader = new StreamReader(pipe);
                var text = await reader.ReadToEndAsync(_stop.Token);
                received(text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
            catch (OperationCanceledException) { return; }
            catch (IOException e)
            {
                Log.Write(e);
                await Task.Delay(1000);
            }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _mutex.Dispose();
    }
}
