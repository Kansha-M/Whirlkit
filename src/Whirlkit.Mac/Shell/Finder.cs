using Whirlkit.Core;

namespace Whirlkit.Shell;

/// <summary>Asks Finder what is selected. The first time, the Mac asks the user whether Whirlkit may.</summary>
internal static class Finder
{
    /// <summary>The Mac's number for "the user said no".</summary>
    private const int NotAllowed = -1743;

    /// <summary>The open folder comes first, behind an "@", and then one line for each selected thing.</summary>
    private const string Question = """
        with timeout of 5 seconds
            tell application "Finder"
                set answer to {}
                try
                    set end of answer to "@" & POSIX path of (insertion location as alias)
                end try
                repeat with thing in (get selection)
                    try
                        set end of answer to POSIX path of (thing as alias)
                    end try
                end repeat
            end tell
            set AppleScript's text item delimiters to linefeed
            return answer as text
        end timeout
        """;

    private static nint _script;

    /// <param name="refused">True if the user does not let Whirlkit ask Finder.</param>
    public static Selection Read(RunningProgram? front, out bool refused)
    {
        refused = false;
        if (front?.IsFinder != true) return Selection.Empty;
        var (text, error) = Run();
        refused = error == NotAllowed;
        return text is null ? Selection.Empty : Parse(text);
    }

    internal static Selection Parse(string answer)
    {
        var lines = answer.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var folder = lines.FirstOrDefault(line => line[0] == '@')?[1..];
        // Finder ends folders with a slash.
        var things = lines.Where(line => line[0] != '@').Select(line => line.Length > 1 ? line.TrimEnd('/') : line).ToList();
        return new Selection(folder is { Length: > 1 } ? folder.TrimEnd('/') : folder, [.. things.Where(File.Exists)], [.. things.Where(Directory.Exists)]);
    }

    private static unsafe (string? Text, int Error) Run()
    {
        using var pool = new ObjC.Pool();
        if (_script == 0) _script = ObjC.Send(ObjC.Send(ObjC.Class("NSAppleScript"), "alloc"), "initWithSource:", ObjC.Text(Question));
        nint problem = 0;
        var answer = ObjC.Send(_script, "executeAndReturnError:", (nint)(&problem));
        if (answer != 0) return (ObjC.Text(ObjC.Send(answer, "stringValue")), 0);
        var number = problem == 0 ? 0 : ObjC.Send(problem, "objectForKey:", ObjC.Text("NSAppleScriptErrorNumber"));
        return (null, number == 0 ? -1 : (int)ObjC.Send(number, "intValue"));
    }
}
