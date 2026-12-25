using System.Windows;
using System.Windows.Threading;

namespace Whirlkit.Tests;

/// <summary>One thread with a WPF application on it, as in the real program. All window tests share it.</summary>
internal static class UiThread
{
    private static readonly Lazy<Dispatcher> Shared = new(() =>
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.GetAwaiter().GetResult();
    });

    public static T Run<T>(Func<T> action) => Shared.Value.Invoke(action);

    public static Task<T> RunAsync<T>(Func<Task<T>> action) => Shared.Value.InvokeAsync(action).Task.Unwrap();
}
