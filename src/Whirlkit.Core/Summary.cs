namespace Whirlkit.Core;

/// <summary>Turns results into the short message the user sees.</summary>
public static class Summary
{
    public static (string Title, string Detail) Files(string noun, string verb, IReadOnlyList<FileOutcome> outcomes)
    {
        var done = outcomes.Where(outcome => outcome.Kind == OutcomeKind.Done).ToList();
        var rest = outcomes.Where(outcome => outcome.Kind != OutcomeKind.Done).ToList();
        if (done.Count == 0) return ($"Nothing was {verb}", Leftovers(rest));

        var before = done.Sum(outcome => outcome.BytesBefore);
        var after = done.Sum(outcome => outcome.BytesAfter);
        var detail = after > 0 ? $"{ByteSize.Format(before)} → {ByteSize.Format(after)}" : "";
        if (after > 0 && after < before) detail += $" · {Math.Round(100.0 * (before - after) / before)}% smaller";
        return ($"{WheelMenu.Count(done.Count, noun)} {verb}", Join(detail, Leftovers(rest)));
    }

    public static (string Title, string Detail) Organized(OrganizeResult result)
    {
        var rest = Leftovers(result.NotMoved);
        if (result.Moved.Count == 0) return ("Nothing was moved", rest);
        var folders = result.Moved.Select(move => Path.GetFileName(Path.GetDirectoryName(move.To)!)).Distinct().Order().ToList();
        var names = folders.Count <= 4 ? string.Join(", ", folders) : $"{folders.Count} folders";
        return ($"{WheelMenu.Count(result.Moved.Count, "file")} organized", Join($"Into {names}", rest));
    }

    private static string Leftovers(IReadOnlyCollection<FileOutcome> rest)
    {
        if (rest.Count == 0) return "";
        var reasons = rest.Select(outcome => outcome.Reason).Distinct().ToList();
        if (rest.Count == 1 || reasons.Count == 1) return $"{WheelMenu.Count(rest.Count, "file")} left alone: {reasons[0]}";
        return $"{rest.Count} files left alone, for example {Path.GetFileName(rest.First().Source)}: {reasons[0]}";
    }

    private static string Join(string first, string second) => string.Join('\n', new[] { first, second }.Where(line => line.Length > 0));
}
