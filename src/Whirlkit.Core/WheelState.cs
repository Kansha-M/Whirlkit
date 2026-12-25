namespace Whirlkit.Core;

/// <summary>
/// What is highlighted and which options are open. Mouse and keyboard both go through here, so they
/// always agree. Methods that can finish the wheel return the chosen command, or null to stay open.
/// </summary>
public sealed class WheelState(IReadOnlyList<WheelSlice> slices)
{
    public IReadOnlyList<WheelSlice> Slices { get; } = slices;

    /// <summary>The highlighted slice, or -1. Its options are the ones showing.</summary>
    public int Slice { get; private set; } = -1;

    /// <summary>
    /// The slice that is lit, or -1. Usually the same as <see cref="Slice"/>, but while the mouse passes over
    /// another slice that one is lit and the options stay.
    /// </summary>
    public int Lit { get; private set; } = -1;

    /// <summary>The highlighted option, or -1.</summary>
    public int Option { get; private set; } = -1;

    /// <summary>True once the user has stepped into the options, so number keys mean options, not slices.</summary>
    public bool InOptions { get; private set; }

    /// <summary>
    /// True after a slice was clicked or chosen with the keyboard. Its options then stay open wherever the
    /// mouse goes, until something else is clicked.
    /// </summary>
    public bool Pinned { get; private set; }

    public IReadOnlyList<WheelOption> Options =>
        Slice >= 0 && Slices[Slice].Enabled ? Slices[Slice].Options : [];

    public void PointAt(WheelHit hit)
    {
        switch (hit.Zone)
        {
            case WheelZone.Slice:
                // Keep what the keyboard picked while the mouse rests on the same slice.
                if (hit.Index != Slice) InOptions = Pinned = false;
                Slice = Lit = hit.Index;
                Option = -1;
                break;
            case WheelZone.Option:
                Lit = Slice;
                InOptions = true;
                Option = hit.Index;
                break;
            case WheelZone.Hub:
                Close();
                break;
            default:
                Lit = Slice;
                Option = -1;
                break;
        }
    }

    /// <summary>The mouse is over something else, but the options stay open for now.</summary>
    public void Pass(WheelHit over)
    {
        Option = -1;
        Lit = over.Zone == WheelZone.Slice ? over.Index : Slice;
    }

    /// <summary>Back to the plain wheel with nothing highlighted.</summary>
    public void Close()
    {
        Slice = Lit = Option = -1;
        InOptions = Pinned = false;
    }

    public WheelCommand? Click(WheelHit hit)
    {
        PointAt(hit);
        return hit.Zone is WheelZone.Slice or WheelZone.Option ? Choose() : null;
    }

    /// <summary>Runs what is highlighted, or steps into its options.</summary>
    public WheelCommand? Choose()
    {
        if (Slice < 0 || !Slices[Slice].Enabled) return null;
        if (Option >= 0) return Options[Option].Enabled ? Options[Option].Command : null;
        if (Options.Count == 0) return Slices[Slice].Command;
        InOptions = Pinned = true;
        return null;
    }

    /// <param name="number">1 for the first slice or option.</param>
    public WheelCommand? PressNumber(int number)
    {
        var index = number - 1;
        if (index < 0 || index >= (InOptions ? Options.Count : Slices.Count)) return null;

        if (InOptions)
        {
            Option = index;
        }
        else
        {
            Slice = Lit = index;
            Option = -1;
        }

        return Choose();
    }

    /// <param name="step">1 for clockwise, -1 for anticlockwise.</param>
    public void Turn(int step)
    {
        if (InOptions && Options.Count > 0)
        {
            Option = Option < 0 ? (step > 0 ? 0 : Options.Count - 1) : Wrap(Option + step, Options.Count);
            return;
        }

        Slice = Lit = Slice < 0 ? (step > 0 ? 0 : Slices.Count - 1) : Wrap(Slice + step, Slices.Count);
        Option = -1;
    }

    /// <summary>Steps back from options to slices. Returns false when there is nothing to step back from.</summary>
    public bool Back()
    {
        if (!InOptions) return false;
        InOptions = Pinned = false;
        Lit = Slice;
        Option = -1;
        return true;
    }

    private static int Wrap(int value, int count) => (value + count) % count;
}
