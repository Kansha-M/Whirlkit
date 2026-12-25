namespace Whirlkit.Core;

public enum OutcomeKind
{
    Done,
    /// <summary>Nothing went wrong, but there was nothing useful to do.</summary>
    Skipped,
    Failed,
}

/// <summary>What happened to one file.</summary>
public sealed record FileOutcome(
    string Source,
    OutcomeKind Kind,
    string? Output = null,
    long BytesBefore = 0,
    long BytesAfter = 0,
    string? Reason = null)
{
    public static FileOutcome Skip(string source, string reason) => new(source, OutcomeKind.Skipped, Reason: reason);

    public static FileOutcome Fail(string source, string reason) => new(source, OutcomeKind.Failed, Reason: reason);
}
