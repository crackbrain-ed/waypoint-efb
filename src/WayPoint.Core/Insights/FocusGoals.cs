using WayPoint.Core.Recording;
using WayPoint.Core.Session;

namespace WayPoint.Core.Insights;

/// <summary>A goal as the pilot picks it; the band only for the landing rate.</summary>
public sealed record GoalChoice(string? Id, double? From = null, double? To = null);

/// <summary>How often a goal was missed over some flights.</summary>
/// <param name="Judged">The flights it can be judged on, missed or met.</param>
/// <param name="Unjudged">The others: neither missed nor met.</param>
public sealed record MissView(int Missed, int Judged, int Unjudged);

/// <summary>A goal's misses since it was picked, and in the last 20 flights before that.</summary>
/// <param name="Type">The type whose flights are counted. Null: all of them.</param>
/// <param name="OneOfTypes">There are flights on other types, which are not counted here.</param>
public sealed record SinceView(MissView Since, MissView Before, string? Type, bool OneOfTypes)
{
    /// <summary>Both sides have enough flights. That makes it two counts and still no finding.</summary>
    public bool Enough => Since.Judged >= InsightsRules.GroupFlights && Before.Judged >= InsightsRules.GroupFlights;
}

/// <summary>The focus goals that have a measure, and wayPoint's own pick.</summary>
public static class FocusGoals
{
    public const string Stable = "stable", Touchdown = "touchdown", Rate = "rate", Descent = "descent", Pushback = "pushback",
        Threshold = "threshold", Centreline = "centreline";
    public static IReadOnlyList<string> Choices { get; } = [Stable, Touchdown, Rate, Descent, Pushback, Threshold, Centreline];
    /// <summary>Never the softest landing: each band has its floor.</summary>
    public static IReadOnlyList<BandView> Bands { get; } = [new(100, 300), new(100, 250), new(150, 300), new(150, 250)];
    /// <summary>The topics a note can be muted by: the "try" notes.</summary>
    public static IReadOnlyList<string> Topics { get; } = ["slowEarlier", "descentLate"];

    /// <summary>
    /// Met, not met, or null where the flight can't be judged. Every count of misses goes by this. The G and the place on the
    /// runway are judged as they are shown.
    /// </summary>
    /// <param name="centrelineTold">As <see cref="Usual.Of"/> asks it.</param>
    public static bool? Judge(GoalChoice goal, BookRow row, Func<BookRow, bool> centrelineTold)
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
            // A landing before the threshold is not past it.
            Threshold => Usual.Value(row, Usual.Point, centrelineTold) is { } feet ? feet is >= 0 and <= InsightsRules.GoalPointFeet : null,
            Centreline => Usual.Value(row, Usual.Centreline, centrelineTold) is { } off ? off <= InsightsRules.GoalCentrelineFeet : null,
            _ => null,
        };
    }

    /// <summary>The one place that counts a goal's misses.</summary>
    public static MissView Misses(GoalChoice goal, IEnumerable<BookRow> rows, Func<BookRow, bool> centrelineTold)
    {
        var judged = rows.Select(r => Judge(goal, r, centrelineTold)).ToList();
        return new(judged.Count(m => m == false), judged.Count(m => m is not null), judged.Count(m => m is null));
    }

    public static bool IsValid(IReadOnlyList<GoalChoice> goals) =>
        goals.Count <= 2 && goals.Select(g => g.Id).Distinct().Count() == goals.Count
        && goals.All(g => g.Id is { } id && Choices.Contains(id)
            && (id != Rate || Bands.Any(b => b.From == g.From && b.To == g.To)));

    /// <summary>There are flights enough for a goal.</summary>
    /// <param name="completed">Every completed flight, also those that can't be read.</param>
    public static bool IsOpen(IReadOnlyList<BookRow> rows, int completed) => completed >= InsightsRules.GoalFlights
        || rows.Where(r => r.Aircraft is not null).GroupBy(r => r.Aircraft).Any(t => t.Count() >= InsightsRules.GoalTypeFlights);

    /// <summary>
    /// The flights a goal is counted on: those of the type flown last, once it has 10, else all. The time before off blocks
    /// has nothing to do with the type.
    /// </summary>
    /// <returns>Oldest first, and the type. Null: all types.</returns>
    public static (IReadOnlyList<BookRow> Rows, string? Type) Counted(IReadOnlyList<BookRow> rows, string? goal = null)
    {
        if (goal == Pushback || rows.Count == 0 || rows[^1].Aircraft is not { } type) return (rows, null);
        var same = rows.Where(r => r.Aircraft == type).ToList();
        return same.Count >= InsightsRules.GoalTypeFlights ? (same, type) : (rows, null);
    }

    /// <summary>
    /// The goal missed most often in the last 20 of the counted flights, at least 3 times and judged five times. It is named
    /// at 10 flights, at 20 and at each full 20 after that, and stays put in between; where nothing is missed that often
    /// then, with the first flight after it that makes it so. Over all types only what every type is flown to alike is
    /// named. Dispatch to off blocks is a fact, never picked; nor is a band of the landing rate, which stays the pilot's own
    /// choice.
    /// </summary>
    /// <param name="rows">Oldest first.</param>
    public static GoalChoice? Suggest(IReadOnlyList<BookRow> rows, Func<BookRow, bool> centrelineTold)
    {
        var (counted, type) = Counted(rows);
        string[] goals = type is null ? [Stable, Touchdown, Descent] : [Stable, Touchdown, Descent, Threshold, Centreline];
        var full = counted.Count / InsightsRules.GoalFlights * InsightsRules.GoalFlights;
        for (var count = Math.Max(full, InsightsRules.GoalTypeFlights); count <= counted.Count; count++)
        {
            var last = counted.Take(count).TakeLast(InsightsRules.Last).ToList();
            // The first of equals: they are in their order.
            var most = goals.Select(id => (Goal: new GoalChoice(id), Misses: Misses(new(id), last, centrelineTold)))
                .Where(g => g.Misses.Judged >= InsightsRules.GoalWindow && g.Misses.Missed >= InsightsRules.GoalMisses)
                .OrderByDescending(g => g.Misses.Missed).FirstOrDefault();
            if (most.Goal is not null) return most.Goal;
        }
        return null;
    }

    /// <summary>A goal's misses since the pilot picked it, and before. A flight belongs to the side it was started on.</summary>
    /// <param name="rows">Oldest first.</param>
    public static SinceView Since(GoalChoice goal, DateTimeOffset picked, IReadOnlyList<BookRow> rows, Func<BookRow, bool> centrelineTold)
    {
        var (counted, type) = Counted(rows, goal.Id);
        return new(Misses(goal, counted.Where(r => r.Flight.At >= picked), centrelineTold),
            Misses(goal, counted.Where(r => r.Flight.At < picked).TakeLast(InsightsRules.Last), centrelineTold),
            type, type is not null && counted.Count < rows.Count);
    }

    /// <summary>The two counts, and that they are no finding. Neither the goal nor the pilot is credited with a difference.</summary>
    public static string Say(SinceView view)
    {
        static string Of(MissView m) => FormattableString.Invariant($"{m.Missed} of {m.Judged} {(m.Judged == 1 ? "flight" : "flights")}");
        var (since, before) = (view.Since, view.Before);
        var unjudged = since.Unjudged + before.Unjudged;
        return string.Join(" ", new[]
        {
            since.Judged == 0 ? "No flight since you picked it that can be judged." : $"Missed on {Of(since)} since you picked it.",
            before.Judged == 0 ? "None before it that can be judged." : $"Before: on {Of(before)}.",
            view.OneOfTypes ? $"Counted on the {view.Type} alone." : "",
            unjudged == 0 ? "" : FormattableString.Invariant($"{unjudged} more can't be judged."),
            view.Enough ? ByChance : "Too few to call it a change.",
        }.Where(s => s != ""));
    }

    /// <summary>A goal is named after a bad run, and a bad run is followed by fewer misses by itself. The tests work the two figures out.</summary>
    private const string ByChance =
        "Two counts, not a change: of 10 pilots who do nothing differently, 6 to 9 miss a goal less often after it was picked than before.";

    /// <summary>The goals as they are stored. One that was held already, with the same band, keeps the moment it was picked.</summary>
    public static IReadOnlyList<CoachingRow> Rows(IReadOnlyList<GoalChoice> goals, IReadOnlyList<CoachingRow> held, DateTimeOffset now) =>
        goals.Select(g =>
        {
            var (from, to) = g.Id == Rate ? (g.From, g.To) : (null, null);
            return held.FirstOrDefault(r => r.Kind == "goal" && r.Topic == g.Id && r.BandFrom == from && r.BandTo == to)
                ?? new CoachingRow("goal", g.Id!, now, null, from, to);
        }).ToList();

    /// <summary>The stored goals as a text: what a change has to have seen.</summary>
    public static string Version(IReadOnlyList<CoachingRow> rows) => string.Join(";", rows.Where(r => r.Kind == "goal")
        .Select(r => FormattableString.Invariant($"{r.Topic}:{r.At.ToUnixTimeMilliseconds()}:{r.BandFrom}:{r.BandTo}")));

    /// <summary>The topics muted at this moment.</summary>
    public static IReadOnlySet<string> Muted(IReadOnlyList<CoachingRow> rows, DateTimeOffset now) =>
        rows.Where(r => r.Kind == "mute" && (r.Until is null || r.Until > now)).Select(r => r.Topic).ToHashSet();

    /// <param name="rows">Oldest first.</param>
    /// <param name="centrelineTold">As <see cref="Usual.Of"/> asks it.</param>
    public static CoachingView View(IReadOnlyList<BookRow> rows, int completed, IReadOnlyList<CoachingRow> stored,
        DateTimeOffset now, TimeZoneInfo zone, ScoreDraft draft, Func<BookRow, bool> centrelineTold)
    {
        var open = IsOpen(rows, completed);
        var muted = Muted(stored, now);
        var chosen = stored.Where(r => r.Kind == "goal" && Choices.Contains(r.Topic))
            .Select(r => new GoalChoice(r.Topic, r.BandFrom, r.BandTo)).ToList();
        var goals = !open ? [] : chosen.Count > 0 ? chosen
            : Suggest(rows, centrelineTold) is { } picked ? [picked] : [];
        var latest = rows.Count == 0 ? null : rows[^1].Flight;
        var notes = latest is null ? [] : CoachNotes.From(latest.Metrics, FlightScores.Gates(latest.Metrics, draft), [], draft, muted);
        GoalView Goal(GoalChoice goal)
        {
            List<bool> judged = [];
            var unjudged = 0;
            // Newest first, until there are enough.
            for (var i = rows.Count - 1; i >= 0 && judged.Count < InsightsRules.GoalWindow; i--)
            {
                if (Judge(goal, rows[i], centrelineTold) is { } met) judged.Insert(0, met);
                else unjudged++;
            }
            var topic = goal.Id switch { Stable => "slowEarlier", Descent => "descentLate", _ => null };
            return new(goal.Id!, chosen.Count > 0, goal.From, goal.To, judged, judged.Count(m => m), unjudged,
                goal.Id == Touchdown ? rows.Count == 0 ? null : CoachNotes.Place(rows[^1]) : notes.FirstOrDefault(n => n.Kind == "try" && n.Topic == topic));
        }
        // The place on the runway is known of few flights at first, and of none without a list of runways.
        bool Offered(string id) => id is not (Threshold or Centreline) || chosen.Any(g => g.Id == id)
            || rows.Any(r => Judge(new(id), r, centrelineTold) is not null);
        return new(Version(stored), open, goals.Select(Goal).ToList(), Choices.Where(Offered).ToList(), Bands,
            stored.Where(r => r.Kind == "mute" && muted.Contains(r.Topic)).Select(r => new MutedView(r.Topic,
                r.Until is { } until ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(until, zone).DateTime) : null)).ToList());
    }
}
