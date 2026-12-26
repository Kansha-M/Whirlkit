using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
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
    private Point _mouse;
    private bool _closing;

    /// <param name="scale">1 for the normal size.</param>
    public WheelWindow(IReadOnlyList<WheelSlice> slices, HubText hub, double scale)
    {
        _size = WheelView.Diameter * scale;
        Title = "Whirlkit";
        WindowDecorations = WindowDecorations.None;
        CanResize = false;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = Height = _size;
        _view = new WheelView(new WheelState(slices), hub) { Animated = !Mac.ReducedMotion };
        Content = new LayoutTransformControl { LayoutTransform = new ScaleTransform(scale, scale), Child = _view };

        _pointer = new WheelPointer(_view.State);
        _settle.Tick += (_, _) => Follow(() => _pointer.Tick(Environment.TickCount64));
        Deactivated += (_, _) => Finish(null);
    }

    /// <summary>Raised once, after the window has closed. Null when the user backed out.</summary>
    public event Action<WheelCommand?>? Finished;

    public void Open()
    {
        var mouse = Mac.MousePosition();
        // On a Mac positions count in points, whatever the sharpness of the screen.
        var area = (Screens.ScreenFromPoint(new PixelPoint((int)mouse.X, (int)mouse.Y)) ?? Screens.Primary)?.WorkingArea ?? new PixelRect(0, 0, 1440, 900);
        Position = new PixelPoint(Fit(mouse.X, area.X, area.Width), Fit(mouse.Y, area.Y, area.Height));
        _restingAt = _mouse = new Point((mouse.X - Position.X) * WheelView.Diameter / _size, (mouse.Y - Position.Y) * WheelView.Diameter / _size);
        Show();
        Mac.FloatOverEverything(this);
        Mac.ComeToFront();
        Activate();
        Focus();
        _view.AnimateOpen();

        int Fit(double at, int from, int length) => (int)Math.Clamp(at - _size / 2, from, Math.Max(from, from + length - _size));
    }

    public void Dismiss() => Finish(null);

    /// <summary>
    /// The wheel opens around the mouse, so while someone uses the keys the mouse lies on the hub. Moves can be
    /// reported even then, and those must not undo what the keys picked. Only a real move counts.
    /// </summary>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _mouse = e.GetPosition(_view);
        if (_restingAt is { } rest && Distance(_mouse, rest) < 5) return;
        _restingAt = null;
        const double centre = WheelView.Diameter / 2;
        Follow(() => _pointer.Move(_mouse.X - centre, _mouse.Y - centre, Environment.TickCount64));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        // Control and a click is a Mac's other way to right-click.
        if (e.InitialPressMouseButton == MouseButton.Right || e.KeyModifiers.HasFlag(KeyModifiers.Control)) StepBack();
        else if (e.InitialPressMouseButton == MouseButton.Left) OnClick(_view.HitTest(e.GetPosition(_view)));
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

    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.Handled = true;
        _restingAt = _mouse;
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

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
