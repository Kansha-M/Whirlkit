using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Whirlkit.Core;
using Whirlkit.Shell;

namespace Whirlkit.Wheel;

/// <summary>The see-through window that holds the wheel, centred on the mouse.</summary>
internal sealed class WheelWindow : Window
{
    private readonly WheelView _view;
    private readonly double _size;
    private readonly WheelPointer _pointer;
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(15) };
    private Point? _restingAt;
    private bool _closing;

    /// <param name="scale">1 for the normal size.</param>
    public WheelWindow(IReadOnlyList<WheelSlice> slices, HubText hub, double scale)
    {
        _size = WheelView.Diameter * scale;
        Title = "Whirlkit";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = Height = _size;
        Content = _view = new WheelView(new WheelState(slices), hub) { LayoutTransform = new ScaleTransform(scale, scale) };

        _pointer = new WheelPointer(_view.State);
        _settle.Tick += (_, _) => Follow(() => _pointer.Tick(Environment.TickCount64));

        Deactivated += (_, _) => Finish(null);
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += (_, e) => OnClick(_view.HitTest(e.GetPosition(_view)));
        MouseRightButtonUp += (_, _) => StepBack();
        KeyDown += OnKeyDown;
    }

    /// <summary>Raised once, after the window has closed. Null when the user backed out.</summary>
    public event Action<WheelCommand?>? Finished;

    public void Open()
    {
        Native.GetCursorPos(out var cursor);
        var handle = new WindowInteropHelper(this).EnsureHandle();
        CentreOn(handle, cursor);
        Show();
        // Crossing to a monitor with another scale makes Windows resize the window, so centre it once more.
        CentreOn(handle, cursor);
        Native.BringToFront(handle);
        Activate();
        _restingAt = Mouse.GetPosition(_view);
        _view.AnimateOpen();
    }

    public void Dismiss() => Finish(null);

    private void CentreOn(nint handle, Native.Point cursor)
    {
        var (work, scale) = Native.MonitorAt(cursor);
        var size = (int)Math.Round(_size * scale);
        var x = Math.Clamp(cursor.X - size / 2, work.Left, Math.Max(work.Left, work.Right - size));
        var y = Math.Clamp(cursor.Y - size / 2, work.Top, Math.Max(work.Top, work.Bottom - size));
        Native.Place(handle, x, y, size, size);
    }

    /// <summary>
    /// The wheel opens around the mouse, so while someone uses the keys the mouse lies on the hub. Windows
    /// reports moves even then, and those must not undo what the keys picked. Only a real move counts.
    /// </summary>
    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        var point = e.GetPosition(_view);
        if (_restingAt is { } rest && (point - rest).Length < 5) return;
        _restingAt = null;
        const double centre = WheelView.Diameter / 2;
        Follow(() => _pointer.Move(point.X - centre, point.Y - centre, Environment.TickCount64));
    }

    /// <param name="step">Returns true while only time can tell which slice the mouse means.</param>
    private void Follow(Func<bool> step)
    {
        var undecided = false;
        Change(_ => undecided = step());
        _settle.IsEnabled = undecided && !_closing;
    }

    private void OnClick(WheelHit hit)
    {
        _pointer.Reset();
        // With a slice clicked open, the middle says "Back".
        if (hit.Zone == WheelZone.Hub && _view.State.Pinned) Change(state => state.Close());
        else if (hit.Zone is WheelZone.Hub or WheelZone.Outside) Finish(null);
        else Run(state => state.Click(hit));
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        _restingAt = Mouse.GetPosition(_view);
        _pointer.Reset();
        switch (e.Key)
        {
            case Key.Escape or Key.Back: StepBack(); break;
            case Key.Left or Key.Up: Change(state => state.Turn(-1)); break;
            case Key.Right or Key.Down or Key.Tab: Change(state => state.Turn(1)); break;
            case Key.Enter or Key.Space: Run(state => state.Choose()); break;
            case >= Key.D1 and <= Key.D9: Run(state => state.PressNumber(e.Key - Key.D0)); break;
            case >= Key.NumPad1 and <= Key.NumPad9: Run(state => state.PressNumber(e.Key - Key.NumPad0)); break;
            default: e.Handled = false; break;
        }
    }

    private void StepBack()
    {
        var stepped = false;
        Change(state => stepped = state.Back());
        if (!stepped) Finish(null);
    }

    private void Run(Func<WheelState, WheelCommand?> action)
    {
        WheelCommand? command = null;
        Change(state => command = action(state));
        if (command is not null) Finish(command);
    }

    private void Change(Action<WheelState> action)
    {
        var state = _view.State;
        var before = (state.Slice, state.Lit, state.Option, state.InOptions, state.Pinned);
        action(state);
        if (before == (state.Slice, state.Lit, state.Option, state.InOptions, state.Pinned)) return;
        if (before.Slice != state.Slice) _view.AnimateOptions();
        _view.InvalidateVisual();
    }

    private void Finish(WheelCommand? command)
    {
        if (_closing) return;
        _closing = true;
        _settle.Stop();
        Close();
        Finished?.Invoke(command);
    }
}
