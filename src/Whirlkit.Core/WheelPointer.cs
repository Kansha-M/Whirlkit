namespace Whirlkit.Core;

/// <summary>
/// Turns mouse movement into what is highlighted. Whatever the mouse is on lights up at once. But the way from
/// a slice to one of its options often leads across the slices next to it, and there the options have to stay:
/// they are only swapped for the other slice's once the mouse has stopped moving outward, towards them.
/// </summary>
/// <remarks>Times are in milliseconds, from any clock that only goes forward.</remarks>
public sealed class WheelPointer(WheelState state)
{
    /// <summary>How long after the last outward movement another slice's options open. Short enough to feel instant.</summary>
    public const int Patience = 130;

    /// <summary>Movement smaller than this is a shaking hand, not a direction.</summary>
    private const double Step = 1.5;

    /// <summary>Where the mouse is while the options of another slice are still showing.</summary>
    private WheelHit? _waiting;
    private double _reach;
    private long _lastOutward;

    /// <param name="x">From the wheel's centre.</param>
    /// <returns>True if <see cref="Tick"/> has to be called, because time decides what happens next.</returns>
    public bool Move(double x, double y, long now)
    {
        var hit = WheelGeometry.HitTest(x, y, state.Slices.Count, state.Slice, state.Options.Count);
        var elsewhere = hit.Zone == WheelZone.Hub || (hit.Zone == WheelZone.Slice && hit.Index != state.Slice);
        if (!elsewhere || state.Options.Count == 0)
        {
            _waiting = null;
            state.PointAt(hit);
            return false;
        }

        state.Pass(hit);
        // After a click the options stay open until something else is clicked.
        if (state.Pinned) return false;

        var radius = Math.Sqrt(x * x + y * y);
        if (_waiting is null)
        {
            _reach = radius;
            _lastOutward = now;
        }
        else if (radius < _reach)
        {
            _reach = radius;
        }
        else if (radius > _reach + Step)
        {
            _reach = radius;
            _lastOutward = now;
        }

        _waiting = hit;
        return Tick(now);
    }

    /// <summary>Swaps the options once the mouse has settled. Returns true while it has not.</summary>
    public bool Tick(long now)
    {
        if (_waiting is not { } hit) return false;
        if (now - _lastOutward < Patience) return true;
        _waiting = null;
        state.PointAt(hit);
        return false;
    }

    /// <summary>Forgets where the mouse was heading, because a click or key has decided.</summary>
    public void Reset() => _waiting = null;
}
