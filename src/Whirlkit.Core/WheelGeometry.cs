namespace Whirlkit.Core;

public enum WheelZone { Outside, Gap, Hub, Slice, Option }

public readonly record struct WheelHit(WheelZone Zone, int Index = -1);

/// <summary>
/// The shape of the wheel. Slice edges are not straight spokes: they bend clockwise as they move away
/// from the centre, like the blades of a pinwheel. Angles are in degrees, clockwise, with 0 at the top.
/// </summary>
public static class WheelGeometry
{
    public const double HubRadius = 66;
    public const double SliceInner = 74;
    public const double SliceOuter = 176;
    public const double OptionInner = 184;
    public const double OptionOuter = 270;

    /// <summary>
    /// How wide one option is in the outer ring. Many options get a little less each, so the last ones are not
    /// too far round from their slice.
    /// </summary>
    public static double OptionSpan(int count) => count <= 4 ? 32 : count == 5 ? 29 : 26;

    private const double DegreesPerUnit = 0.15;

    /// <summary>How far an edge has turned by the time it reaches this radius. Zero at the middle of the slice ring.</summary>
    public static double Swirl(double radius) => (radius - (SliceInner + SliceOuter) / 2) * DegreesPerUnit;

    public static double SliceCentre(int index, int count) => index * 360.0 / count;

    public static double OptionCentre(int slice, int sliceCount, int option, int optionCount) =>
        SliceCentre(slice, sliceCount) + (option - (optionCount - 1) / 2.0) * OptionSpan(optionCount);

    /// <summary>The offset from the wheel's centre for an angle, with the bend at that radius applied.</summary>
    public static (double X, double Y) PointAt(double degrees, double radius)
    {
        var radians = (degrees + Swirl(radius)) * Math.PI / 180;
        return (Math.Sin(radians) * radius, -Math.Cos(radians) * radius);
    }

    /// <param name="openSlice">The slice whose options are showing, or -1.</param>
    public static WheelHit HitTest(double x, double y, int sliceCount, int openSlice, int optionCount)
    {
        var radius = Math.Sqrt(x * x + y * y);
        if (radius <= HubRadius) return new WheelHit(WheelZone.Hub);

        var degrees = Math.Atan2(x, -y) * 180 / Math.PI - Swirl(radius);

        if (radius is >= SliceInner and <= SliceOuter)
        {
            var span = 360.0 / sliceCount;
            return new WheelHit(WheelZone.Slice, (int)(Positive(degrees + span / 2) / span) % sliceCount);
        }

        if (radius < SliceInner) return new WheelHit(WheelZone.Gap);
        if (openSlice < 0 || optionCount == 0) return new WheelHit(WheelZone.Outside);

        var optionSpan = OptionSpan(optionCount);
        var start = OptionCentre(openSlice, sliceCount, 0, optionCount) - optionSpan / 2;
        var option = (int)(Positive(degrees - start) / optionSpan);
        if (option >= optionCount) return new WheelHit(WheelZone.Outside);
        if (radius < OptionInner) return new WheelHit(WheelZone.Gap);
        return radius <= OptionOuter ? new WheelHit(WheelZone.Option, option) : new WheelHit(WheelZone.Outside);
    }

    private static double Positive(double degrees) => (degrees % 360 + 360) % 360;
}
