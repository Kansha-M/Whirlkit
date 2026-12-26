using System.Globalization;

namespace Whirlkit.Core;

/// <param name="Pattern">The new name without extension. {name}, {n} and {date} are filled in for each file.</param>
/// <param name="Find">Text to replace inside {name}. Empty for none.</param>
/// <param name="Start">The first number for {n}.</param>
public sealed record RenameRules(string Pattern, string Find = "", string Replace = "", int Start = 1);

/// <param name="Problem">Why this file cannot get this name, or null if it can.</param>
public sealed record RenameStep(string From, string To, string? Problem)
{
    public bool Changes => Problem is null && !string.Equals(From, To, StringComparison.Ordinal);
}

/// <summary>Renames many files at once. Extensions always stay as they are.</summary>
public static class Renamer
{
    private static readonly HashSet<string> WindowsReserved = new(
        ["CON", "PRN", "AUX", "NUL", .. Enumerable.Range(1, 9).SelectMany(n => new[] { $"COM{n}", $"LPT{n}" })],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Works out every new name without touching anything, so it can be shown first.</summary>
    public static IReadOnlyList<RenameStep> Plan(IEnumerable<string> files, RenameRules rules)
    {
        var ordered = files.Order(SafeFile.NaturalOrder).ToList();
        var digits = (rules.Start + ordered.Count - 1).ToString(CultureInfo.InvariantCulture).Length;
        var names = ordered.Select((file, index) =>
            NewName(file, rules, (rules.Start + index).ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0'))).ToList();
        // Not Path.Combine: a name such as "C:\x" would replace the folder instead of being refused below.
        var targets = ordered.Zip(names, (file, name) => $"{Path.GetDirectoryName(file)!.TrimEnd(Path.DirectorySeparatorChar)}{Path.DirectorySeparatorChar}{name}").ToList();

        var moving = new HashSet<string>(ordered, StringComparer.OrdinalIgnoreCase);
        var taken = targets.GroupBy(target => target, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return ordered.Select((from, index) => (from, to: targets[index], name: names[index])).Select(item => new RenameStep(item.from, item.to,
            NameProblem(item.name, Path.GetExtension(item.from))
            ?? (taken.Contains(item.to) ? "Two files would get this name. Add {n}"
                : !moving.Contains(item.to) && Path.Exists(item.to) ? "Another file already has this name" : null))).ToList();
    }

    /// <summary>Renames everything in the plan that has no problem. If one step fails, all are put back.</summary>
    public static IReadOnlyList<MovedFile> Apply(IReadOnlyList<RenameStep> plan)
    {
        var moves = plan.Where(step => step.Changes).Select(step => new MovedFile(step.From, step.To)).ToList();
        MoveTogether(moves);
        return moves;
    }

    public static void Undo(IReadOnlyList<MovedFile> moves) =>
        MoveTogether([.. moves.Select(move => new MovedFile(move.To, move.From))]);

    /// <summary>Goes through temporary names, so files can swap names with each other.</summary>
    private static void MoveTogether(IReadOnlyList<MovedFile> moves)
    {
        var done = new Stack<(string From, string To)>();
        try
        {
            var parked = new List<(string Temp, string To)>();
            foreach (var (from, to) in moves)
            {
                var temp = SafeFile.TempPathIn(Path.GetDirectoryName(from)!);
                Step(from, temp);
                parked.Add((temp, to));
            }

            foreach (var (temp, to) in parked) Step(temp, to);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            while (done.TryPop(out var step))
            {
                try { File.Move(step.To, step.From); }
                catch (Exception inner) when (inner is IOException or UnauthorizedAccessException) { }
            }

            throw;
        }

        void Step(string from, string to)
        {
            File.Move(from, to, overwrite: false);
            done.Push((from, to));
        }
    }

    private static string NewName(string file, RenameRules rules, string number)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        if (rules.Find.Length > 0) name = name.Replace(rules.Find, rules.Replace, StringComparison.OrdinalIgnoreCase);

        // {name} goes in last, so a file that is itself called "{n}" is not filled in twice.
        var filled = rules.Pattern
            .Replace("{n}", number, StringComparison.OrdinalIgnoreCase)
            .Replace("{date}", Organizer.DateOf(file).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{name}", name, StringComparison.OrdinalIgnoreCase);
        return filled.Trim() + Path.GetExtension(file);
    }

    private static string? NameProblem(string fullName, string extension)
    {
        var name = fullName[..^extension.Length];
        if (name.Length == 0) return "The name is empty";
        if (fullName.Any(SafeFile.NotInNames.Contains))
            return OperatingSystem.IsWindows() ? "Windows does not allow \\ / : * ? \" < > | in names" : "A name cannot hold / or :";
        if (name.EndsWith('.') || fullName.EndsWith('.')) return "A name cannot end with a dot";
        if (OperatingSystem.IsWindows() && WindowsReserved.Contains(name.Split('.')[0])) return "Windows keeps this name for itself";
        return fullName.Length > 255 ? "The name is too long" : null;
    }
}
