using System.Text.Json;
using WayPoint.Core.Session;

namespace WayPoint.Tests.Net;

/// <summary>What a run says of itself: to be read without the code.</summary>
internal static class RunReport
{
    private static readonly JsonSerializerOptions Written = new(Snapshot.Json) { WriteIndented = true };
    private const int LogLines = 100;

    public static string Of(Played run)
    {
        var first = run.Breaks.FirstOrDefault();
        var step = first?.Step ?? run.Steps;
        List<string> text =
        [
            $"RUN {run.Script.Name}   seed -   step {step} of {run.Script.Limit}   {(run.Red ? "RED" : "GREEN")}",
            .. run.Hung is { } hung ? new[] { $"HANGS {hung}" } : [], .. run.Wrong.Select(w => $"WRONG {w}"), .. run.Breaks.Select(b => b.ToString()),
            $"START {string.Join(' ', run.Script.Start)} (all else default)", "TIMELINE", .. run.Timeline.Select(t => "  " + t),
        ];
        if (Seen(run, step) is { } state) text.Add($"STATE at step {step}: {Short(state)}");
        var truth = run.World.Truth;
        text.Add($"TRUTH {string.Join(", ", truth.Bookings.Select(b => $"booking {b.From} {b.To} {(b.Flown ? "flown" : b.Gone ? "gone" : "open")}").DefaultIfEmpty("no booking"))}, plans {truth.Plans.Count}, filings {truth.Filings.Count}, tracker sessions {truth.Trackings.Count}, reports {truth.Reports.Count}");
        var acts = run.World.Ledger.All;
        text.Add($"LEDGER {acts.Count} acts, {acts.Count(e => e.Who != Ledger.Pilot && Rule1.Once(e))} presses that book, file or report");
        text.Add("LOG");
        text.AddRange(run.Log.TakeLast(LogLines).Select(l => "  " + l));
        return string.Join('\n', text);
    }

    /// <summary>Beside the results of the test run, the whole state as well.</summary>
    /// <returns>The text.</returns>
    public static string Write(Played run)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "TestResults", "net");
        Directory.CreateDirectory(folder);
        var text = Of(run);
        File.WriteAllText(Path.Combine(folder, run.Script.Name + ".txt"), text);
        if (Seen(run, run.Breaks.FirstOrDefault()?.Step ?? run.Steps) is { } state) File.WriteAllText(Path.Combine(folder, run.Script.Name + ".json"), JsonSerializer.Serialize(state, Written));
        return text;
    }

    private static Snapshot? Seen(Played run, int step) => run.Moments.LastOrDefault(m => m.Step <= step && m.State is not null)?.State;

    private static string Short(Snapshot s) => string.Join("; ", new[]
    {
        s.Flight is { } f ? $"flight {f.Status}, stage {f.Stages.LastOrDefault()?.Id.ToString() ?? "-"}" : "no flight",
        $"asks {string.Join(", ", Waits.Questions(s).Select(q => q.At).DefaultIfEmpty("nothing"))}", $"waits {string.Join(", ", Waits.All(s).Select(w => $"{w.At} on {w.On ?? "?"}").DefaultIfEmpty("for nothing"))}", $"sim {s.Sim.State}",
    });

    /// <summary>The steps in which something changed, and what. A flight goes by its number, as its own name is another in every run.</summary>
    public static IReadOnlyList<string> Timeline(Played run)
    {
        List<(int Step, int Of, string Says)> all = [];
        var began = run.Moments[0].At;
        foreach (var e in run.World.Ledger.All)
            all.Add((At(run, e.At), 0, $"{e.Who,-6} {e.Act.ToString().ToLowerInvariant()} {e.On}: {e.What}"));
        foreach (var core in run.Moments.GroupBy(m => m.Core))
        {
            HashSet<string> before = [];
            var runs = 0;
            foreach (var m in core)
            {
                if (m.Run != runs && !m.Down) all.Add((m.Step, 1, $"{core.Key,-6} started"));
                runs = m.Down ? 0 : m.Run;
                HashSet<string> now = m.State is { } state ? [.. Says(state)] : ["is not there"];
                all.AddRange(Asked(before).Except(Asked(now)).Select(ask => (m.Step, 2, $"{core.Key,-6} asks {ask} no more")));
                all.AddRange(now.Except(before).Select(says => (m.Step, 2, $"{core.Key,-6} {says}")));
                before = now;
            }
        }
        all.AddRange(run.Breaks.Select(b => (b.Step, 3, $"rule   {b.Rule} {b.At}")));
        var ids = run.Moments.Select(m => m.State?.Flight?.Id).OfType<string>().Distinct().ToList();
        return [.. all.OrderBy(a => a.Step).ThenBy(a => a.Of).Select(a => $"{TimeSpan.FromSeconds(a.Step):hh\\:mm\\:ss} {ids.Select((id, i) => (id, i)).Aggregate(a.Says, (text, id) => text.Replace(id.id, $"flight-{id.i + 1}", StringComparison.Ordinal))}")];
    }

    private static IEnumerable<string> Asked(IEnumerable<string> says) => says.Where(s => s.StartsWith("asks ", StringComparison.Ordinal)).Select(s => s.Split(' ')[1]);

    private static int At(Played run, DateTimeOffset at) => run.Moments.FirstOrDefault(m => m.At >= at)?.Step ?? run.Steps;

    private static IEnumerable<string> Says(Snapshot s)
    {
        yield return $"sim {s.Sim.State}";
        if (s.Closing is { } closing) yield return $"closing {closing.State}, {string.Join(' ', closing.Tools.Select(t => $"{t.Id}={t.State}"))}";
        if (s.Flight is not { } f) yield break;
        yield return $"flight {f.Status}{(f.Closed ? ", put away" : "")}";
        if (f.Stages.LastOrDefault()?.Id is { } stage) yield return $"stage {stage}";
        if (f.Plan is { } plan) yield return $"plan {plan.RequestId}";
        if (f.Report is { } report) yield return $"report to send{(report.MayBeSent ? ", may be sent" : "")}";
        if (f.Starting is { } starting) yield return $"starting {(starting.Held ? $"held for {starting.HeldFor}, " : "")}sim {starting.Sim ?? "-"}, {string.Join(' ', starting.Tools.Select(t => $"{t.Id}={t.State}"))}";
        foreach (var ask in Waits.Open(f)) yield return $"asks {ask.Id} \"{ask.Title}\" {ask.Activity?.At} {ask.Line}".TrimEnd();
        if (f.Away is { } away) yield return $"away {away.Step}";
    }
}
