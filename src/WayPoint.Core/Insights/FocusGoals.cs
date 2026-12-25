using WayPoint.Core.Recording;
using WayPoint.Core.Session;

namespace WayPoint.Core.Insights;

/// <summary>A goal as the pilot picks it; the band only for the landing rate.</summary>
public sealed record GoalChoice(string? Id, double? From = null, double? To = null);

/// <summary>The focus goals that have a measure, and wayPoint's own pick.</summary>
public static class FocusGoals
{
    public const string Stable = "stable", Touchdown = "touchdown", Rate = "rate", Descent = "descent", Pushback = "pushback";
    public static IReadOnlyList<string> Choices { get; } = [Stable, Touchdown, Rate, Descent, Pushback];
    /// <summary>Never the softest landing: each band has its floor.</summary>
    public static IReadOnlyList<BandView> Bands { get; } = [new(100, 300), new(100, 250), new(150, 300), new(150, 250)];
    /// <summary>The topics a note can be muted by: the "try" notes.</summary>
    public static IReadOnlyList<string> Topics { get; } = ["slowEarlier", "descentLate"];

    /// <summary>Met, not met, or null where the flight can't be judged.</summary>
    public static bool? Judge(GoalChoice goal, BookRow row)
    {
        var flight = row.Flight;
        return goal.Id switch
        {
            Stable => row.Stable1000,
            Touchdown => Insights.Touchdown.IsSoftOrGood(row.Touchdown.Word),
            Rate => row.Rate is { } rate && goal is { From: { } from, To: { } to } ? rate >= from && rate <= to : null,
            Descent => flight.Metric("flight.topOfDescent") is { } top && flight.Metric("flight.topOfDescentPlan") is { } plan
                ? Math.Abs(top - plan) <= InsightsRules.DescentMinutes : null,
            Pushback => Evenings.Minutes(flight) is { } minutes ? minutes <= InsightsRules.PushbackMinutes : null,
            _ => null,
        };
    }

    public static bool IsValid(IReadOnlyList<GoalChoice> goals) =>
        goals.Count <= 2 && goals.Select(g => g.Id).Distinct().Count() == goals.Count
        && goals.All(g => g.Id is { } id && Choices.Contains(id)
            && (id != Rate || Bands.Any(b => b.From == g.From && b.To == g.To)));

    /// <summary>
    /// From the flights up to the last full multiple of 20, so it stays put for 20 flights: the measure least often
    /// met, among those judged five times in the last 20 of them. Pushback is a fact, never picked; nor is
    /// a band of the landing rate, which stays the pilot's own choice.
    /// </summary>
    /// <param name="rows">Oldest first.</param>
    public static GoalChoice? Suggest(IReadOnlyList<BookRow> rows)
    {
        var stretch = rows.Count / InsightsRules.GoalFlights * InsightsRules.GoalFlights;
        if (stretch == 0) return null;
        var last = rows.Take(stretch).TakeLast(InsightsRules.Last).ToList();
        GoalChoice? lowest = null;
        var share = double.MaxValue;
        foreach (var goal in new GoalChoice[] { new(Stable), new(Touchdown), new(Descent) })
        {
            var judged = last.Select(r => Judge(goal, r)).OfType<bool>().ToList();
            if (judged.Count < InsightsRules.GoalWindow) continue;
            var met = (double)judged.Count(m => m) / judged.Count;
            if (met < share) (lowest, share) = (goal, met);
        }
        return lowest;
    }

    /// <summary>The stored goals as a text: what a change has to have seen.</summary>
    public static string Version(IReadOnlyList<CoachingRow> rows) => string.Join(";", rows.Where(r => r.Kind == "goal")
        .Select(r => FormattableString.Invariant($"{r.Topic}:{r.At.ToUnixTimeMilliseconds()}:{r.BandFrom}:{r.BandTo}")));

    /// <summary>The topics muted at this moment.</summary>
    public static IReadOnlySet<string> Muted(IReadOnlyList<CoachingRow> rows, DateTimeOffset now) =>
        rows.Where(r => r.Kind == "mute" && (r.Until is null || r.Until > now)).Select(r => r.Topic).ToHashSet();

    /// <param name="rows">Oldest first.</param>
    public static CoachingView View(IReadOnlyList<BookRow> rows, int completed, IReadOnlyList<CoachingRow> stored,
        DateTimeOffset now, TimeZoneInfo zone, ScoreDraft draft)
    {
        var open = completed >= InsightsRules.GoalFlights;
        var muted = Muted(stored, now);
        var chosen = stored.Where(r => r.Kind == "goal" && Choices.Contains(r.Topic))
            .Select(r => new GoalChoice(r.Topic, r.BandFrom, r.BandTo)).ToList();
        var goals = !open ? [] : chosen.Count > 0 ? chosen
            : Suggest(rows) is { } picked ? [picked] : [];
        var latest = rows.Count == 0 ? null : rows[^1].Flight;
        var notes = latest is null ? [] : CoachNotes.From(latest.Metrics, FlightScores.Gates(latest.Metrics, draft), [], draft, muted);
        GoalView Goal(GoalChoice goal)
        {
            List<bool> judged = [];
            var unjudged = 0;
            // Newest first, until there are enough.
            for (var i = rows.Count - 1; i >= 0 && judged.Count < InsightsRules.GoalWindow; i--)
            {
                if (Judge(goal, rows[i]) is { } met) judged.Insert(0, met);
                else unjudged++;
            }
            var topic = goal.Id switch { Stable => "slowEarlier", Descent => "descentLate", _ => null };
            return new(goal.Id!, chosen.Count > 0, goal.From, goal.To, judged, judged.Count(m => m), unjudged,
                notes.FirstOrDefault(n => n.Kind == "try" && n.Topic == topic));
        }
        return new(Version(stored), open, goals.Select(Goal).ToList(), Choices, Bands,
            stored.Where(r => r.Kind == "mute" && muted.Contains(r.Topic)).Select(r => new MutedView(r.Topic,
                r.Until is { } until ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(until, zone).DateTime) : null)).ToList());
    }
}
