using System.Text.RegularExpressions;

namespace WayPoint.Core.Report;

/// <param name="Time">HH:mm:ss, UTC.</param>
/// <param name="Lines">The entry's own line without its time, then the lines without one, as of an exception.</param>
public sealed record LogEntry(string Time, IReadOnlyList<string> Lines);

/// <summary>
/// The run a log ends with: what stands after its last "Started at". Read before this start writes that line, it is the
/// run before this one; read later, it is this one.
/// </summary>
/// <param name="Crashed">
/// Only when proven: a "Crashed:" line and no "Stopped.". A missing "Stopped." alone may be a power cut or Windows closing.
/// </param>
public sealed partial record LastRun(IReadOnlyList<LogEntry> Entries, bool Crashed)
{
    [GeneratedRegex(@"^[0-9]{4}-[0-9]{2}-[0-9]{2}T([0-9]{2}:[0-9]{2}:[0-9]{2})Z (.*)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Timed();

    /// <param name="log">The end of the log. Without a "Started at" it is all one run, of which nothing is said to have crashed.</param>
    public static LastRun Parse(string log)
    {
        List<LogEntry> entries = [];
        var lines = new List<string>();
        var started = false;
        foreach (var line in log.Split('\n').Select(l => l.TrimEnd('\r')))
        {
            if (Timed().Match(line) is { Success: true } timed)
            {
                if (timed.Groups[2].Value.StartsWith("Started at ", StringComparison.Ordinal)) (started, entries) = (true, []);
                lines = [timed.Groups[2].Value];
                entries.Add(new(timed.Groups[1].Value, lines));
            }
            // What stands before the first time is the rest of an entry that was cut off.
            else if (entries.Count > 0 && line.Length > 0) lines.Add(line);
        }
        return new(entries, started && entries.Any(e => e.Lines[0].StartsWith("Crashed:", StringComparison.Ordinal))
            && !entries.Any(e => e.Lines[0] == "Stopped."));
    }
}
