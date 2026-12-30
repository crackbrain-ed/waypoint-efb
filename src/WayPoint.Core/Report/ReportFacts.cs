using System.Text.Json;
using WayPoint.Core.Tracking;
using WayPoint.Core.Plans;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Starting;

namespace WayPoint.Core.Report;

/// <param name="Name">What the pilot reads beside it.</param>
public sealed record ReportFact(string Id, string Name, string Text);

/// <summary>
/// The closed list of what wayPoint adds to a report of a problem. A value outside the words written here is left out,
/// and free text passes through <see cref="ReportWords"/>. Nothing is read of the plan, the values, the network, the
/// messages, the lists, the settings or a name.
/// </summary>
public static class ReportFacts
{
    private const int MaxEntries = 8, MaxMoreLines = 5, MaxLine = 160;

    /// <summary>These only choose the log's entries; they protect nothing.</summary>
    private static readonly string[] Signs =
        ["failed", "can't", "could not", "couldn't", "didn't", "refused", "unreadable", "stopped", "error", "Crashed", "Exception"];

    private static readonly string[] Asks = [.. Enum.GetValues<AskId>().Select(AskIds.Shown)];
    private static readonly string[] Windows = ["working", "waiting", "stopped", "booked", "limited"];
    private static readonly string[] ToolStates =
        ["running", "notRunning", "cantTell", "starting", "waiting", "wasRunning", "didntStart", "withSim", "planRead", "noPlan"];
    private static readonly string[] StartStates = ["waiting", "starting", "running", "wasRunning", "withSim", "didntStart", "cantTell", "left"];
    private static readonly string[] StartReasons =
        ["notSeen", "needsAdmin", "noFile", "refused", "badOptions", "notRecorded", "off", "unticked", "interrupted", "late", "old", "gone",
         "closed", "notReady", "changed", "stopped"];
    private static readonly string[] StartSims = ["waiting", "notReady", "closed"];
    private static readonly string[] SignIns = ["checking", "signedIn", "signedOut", "cantTell"];

    /// <summary>The one fact of an idea, and the first of a problem.</summary>
    public static ReportFact Version(string version, bool installed) => new("version", "wayPoint", $"{version} ({(installed ? "installer" : "folder")})");

    /// <param name="fromPc">The pilot reports from the PC, not from a phone or tablet.</param>
    /// <param name="entries">The log of the run the report is about.</param>
    /// <param name="programs">Only the ids of what wayPoint was built with are told, never one the snapshot has beside them.</param>
    /// <param name="words">What free text may pass.</param>
    public static IReadOnlyList<ReportFact> From(Snapshot snapshot, string version, bool installed, Version windows, bool fromPc, IReadOnlyList<LogEntry> entries, ProgramList programs, ReportWords words)
    {
        string[] told = [.. programs.All, .. programs.Scenarios.Ids.Select(s => programs.Scenarios.Of(s).Planner).OfType<string>()];
        var ask = snapshot.Flight?.Asks.FirstOrDefault(a => a.State == "current");
        List<ReportFact> facts = [Version(version, installed)];
        void Add(string id, string name, string? text)
        {
            if (!string.IsNullOrEmpty(text)) facts.Add(new(id, name, text));
        }
        Add("windows", "Windows", $"{windows.Major}.{windows.Minor}.{windows.Build}");
        Add("flight", "Flight", Flight(snapshot, programs.Scenarios));
        Add("step", "Step", ask is null ? null : Step(ask));
        // "Start the rest" names the pilot's own apps; the step and the starting say what matters of it.
        Add("shown", "Shown", ask is null or { Id: "startRest" } ? null : Said(words.Clean(ask.Line is "" ? ask.Title : $"{ask.Title} | {ask.Line}", numbers: false)));
        var sim = snapshot.Sim;
        Add("sim", "Sim", $"{Word(sim.State)}, flight loaded {YesNo(sim.FlightLoaded)}, main menu {YesNo(sim.MainMenu)}, loading {YesNo(sim.Loading)}");
        Add("tools", "Tools", string.Join(", ", snapshot.Tools.Where(t => told.Contains(t.Id) && ToolStates.Contains(t.State)).Select(t => $"{t.Id} {t.State}")));
        Add("starting", "Starting", snapshot.Flight?.Starting is { } starting ? Starting(starting, told) : null);
        Add("signIns", "Sign-ins", snapshot.Sessions is { } s ? Listed(SignIns, [.. s.Select(x => (x.Key, x.Value))]) : null);
        Add("recording", "Recording", Word(snapshot.Recorder.State));
        Add("seenFrom", "Seen from", fromPc ? "PC" : "phone or tablet");
        Add(OldNames.TrackerLook, $"{programs.Find(programs.Scenarios.Pilots.Tracker ?? "")?.Name ?? "Tracker"} page", TrackerShape(entries));
        var log = entries.Reverse().Where(e => e.Lines.Any(l => Signs.Any(l.Contains))).Select(e => Entry(e, words)).OfType<string>().Take(MaxEntries).Reverse().ToList();
        for (var i = 0; i < log.Count; i++) Add($"log{i + 1}", "Log", log[i]);
        return facts;
    }

    /// <summary>The last shape of the tracker's window that the log holds, only as wayPoint wrote it: states and counts.</summary>
    private static string? TrackerShape(IReadOnlyList<LogEntry> entries)
    {
        foreach (var entry in entries.Reverse())
            foreach (var line in entry.Lines.Reverse())
            {
                var at = line.IndexOf(LookWords.Mark, StringComparison.Ordinal);
                if (at < 0) continue;
                var shape = line[(at + LookWords.Mark.Length)..].Trim();
                return LookWords.Are(shape) ? shape : null;
            }
        return null;
    }

    private static string Flight(Snapshot snapshot, ScenarioTable scenarios)
    {
        var source = Word(snapshot.Source);
        if (snapshot.Flight is not { } flight) return $"none open, {source}";
        var scenario = flight.Start?.Scenario;
        return string.Join(", ", new[]
        {
            scenarios.Has(scenario) ? scenario : null,
            snapshot.Stage.Id is { } stage ? Word(stage) : null,
            source,
        }.OfType<string>());
    }

    private static string? Step(AskView ask) => !Asks.Contains(ask.Id) ? null : string.Join(", ", new[]
    {
        ask.Id, "current",
        ask.Window is { } window && Windows.Contains(window) ? $"window {window}" : null,
        ask.CanRetry ? "can retry" : null,
        ask.Stalled ? "stalled" : null,
        ask.MayBeBooked ? "may be booked" : null,
        ask.MayBeFiled ? "may be filed" : null,
        ask.Reads ? "reads" : null,
        ask.Amber ? "amber" : null,
        ask.Countdown is not null ? "countdown" : null,
    }.OfType<string>());

    /// <summary>The tools by id; the pilot's own apps only as numbers.</summary>
    private static string Starting(StartingView starting, string[] told)
    {
        bool IsTool(StartingToolView started) => started.Name is null && told.Contains(started.Id);
        var known = starting.Tools.Where(t => StartStates.Contains(t.State)).ToList();
        var own = known.Where(t => !IsTool(t)).GroupBy(t => t.State).Select(g => $"{g.Count()} {g.Key}").ToList();
        return string.Join(", ", new[] { starting.Sim is { } sim && StartSims.Contains(sim) ? $"sim {sim}" : null }.OfType<string>()
            .Concat(known.Where(IsTool).Select(t => $"{t.Id} {t.State}{(t.Why is { } why && StartReasons.Contains(why) ? $" ({why})" : "")}"))
            .Concat(own.Count == 0 ? [] : [$"own apps {string.Join(" and ", own)}"]));
    }

    private static string Listed(string[] words, params (string Id, string? State)[] states) =>
        string.Join(", ", states.Where(s => words.Contains(s.State)).Select(s => $"{s.Id} {s.State}"));

    /// <summary>One entry of the log as it is sent, or null when nothing of it may be said.</summary>
    private static string? Entry(LogEntry entry, ReportWords words)
    {
        // Cut after the cleaning: half a word could be another word.
        var lines = entry.Lines.Take(1 + MaxMoreLines).Select(l => words.Clean(l)).Select(l => l.Length > MaxLine ? l[..MaxLine] : l).ToList();
        return lines.All(ReportWords.SaysNothing) ? null : $"{entry.Time} {string.Join('\n', lines)}";
    }

    private static string? Said(string cleaned) => ReportWords.SaysNothing(cleaned) ? null : cleaned;

    private static string YesNo(bool value) => value ? "yes" : "no";

    private static string Word<T>(T value) where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
}
