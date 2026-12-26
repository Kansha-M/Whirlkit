using System.Diagnostics;
using System.Text;

namespace Whirlkit.Core;

/// <summary>Runs one of the video tools without a window and reads what it prints.</summary>
internal static class ToolProcess
{
    /// <returns>The exit code. When cancelled the tool is stopped, and the code means nothing.</returns>
    public static async Task<int> RunAsync(string program, IEnumerable<string> arguments, Action<string> output, Action<string> error,
        CancellationToken cancel, bool gently = false)
    {
        var start = new ProcessStartInfo(program, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        using var process = Process.Start(start)!;
        try
        {
            // Long work should not make the rest of the PC slow.
            if (gently) process.PriorityClass = ProcessPriorityClass.BelowNormal;
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // It has finished already. A Mac says so with the second kind.
        }

        await using var stop = cancel.Register(() =>
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
        });
        await Task.WhenAll(ReadAsync(process.StandardOutput, output), ReadAsync(process.StandardError, error));
        await process.WaitForExitAsync(CancellationToken.None);
        return process.ExitCode;

        static async Task ReadAsync(StreamReader reader, Action<string> handle)
        {
            while (await reader.ReadLineAsync() is { } line) handle(line);
        }
    }
}
