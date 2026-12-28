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
/// <param name="Type">The type whose flights are counted: the one flown last when it was picked. Null: all flights.</param>
/// <param name="Mixed">All flights are counted, and they are on more than one type.</param>
public sealed record SinceView(MissView Since, MissView Before, string? Type, bool Mixed)
{
    /// <summary>Flights it counts are still to be read or worked out: the counts are not whole.</summary>
    public bool Waits { get; init; }
    /// <summary>The ways from its counts to their flights.</summary>
    public CountSets? Sets { get; init; }
    /// <summary>Both sides have enough flights. That makes it two counts and still no finding.</summary>
    public bool Enough => !Waits && Since.Judged >= InsightsRules.GroupFlights && Before.Judged >= InsightsRules.GroupFlights;
    /// <summary>It as it is said.</summary>
    public string Words => FocusGoals.Say(this);
}

/// <summary>The goal wayPoint names, and the type whose flights it was missed on. Null: all types.</summary>
public sealed record NamedGoal(GoalChoice Goal, string? Type);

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

    /// <summary>What a goal is judged by. The time before off blocks is there as soon as a flight is read.</summary>
    internal static string[] KeysOf(string? goal) => goal switch
    {
        Stable => MetricKeys.Stable, Touchdown => MetricKeys.Touchdown, Rate => ["landing.rate"], Descent => MetricKeys.Descent,
        Threshold => [MetricKeys.LandingPoint], Centreline => [MetricKeys.LandingCentreline], _ => [],
    };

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
            // A landing before the threshold is not past it, however near: that goes by the value before it is rounded.
            Threshold => flight.Metric(MetricKeys.LandingPoint) is { } raw && Usual.Value(row, Usual.Point, centrelineTold) is { } feet
                ? raw >= 0 && feet <= InsightsRules.GoalPointFeet : null,
            Centreline => Usual.Value(row, Usual.Centreline, centrelineTold) is { } off ? off <= InsightsRules.GoalCentrelineFeet : null,
            _ => null,
        };
    }

    /// <summary>The goal of the landing rate with the band it is judged by: the pilot's own, or without one wayPoint's.</summary>
    public static GoalChoice RateOf(IReadOnlyList<GoalChoice> chosen, ScoreDraft draft) =>
        chosen.FirstOrDefault(g => g.Id == Rate) ?? new(Rate, draft.BandFromFpm, draft.BandToFpm);

    /// <summary>The goals among the stored rows.</summary>
    public static IReadOnlyList<GoalChoice> Chosen(IReadOnlyList<CoachingRow> stored) =>
        stored.Where(r => r.Kind == "goal" && Choices.Contains(r.Topic)).Select(r => new GoalChoice(r.Topic, r.BandFrom, r.BandTo)).ToList();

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
    /// The goal missed most often in the last 20 flights of the type flown last, at least 3 times and judged five times. Where
    /// that type has under 10 flights it is over all types, and then only what every type is flown to alike. It is looked for
    /// anew at a step alone: when the goals open, at 20 flights in all and at each full 20 after that. In between it stays,
    /// with its type, whatever is flown; where nothing was missed that often at the step, the first flight after it that makes
    /// it so names it. Dispatch to off blocks is a fact, never picked; nor is a band of the landing rate, which stays the
    /// pilot's own choice.
    /// </summary>
    /// <param name="rows">Oldest first. Null while one of the flights it looks at waits: it may turn on that one.</param>
    public static NamedGoal? Suggest(IReadOnlyList<BookRow> rows, Func<BookRow, bool> centrelineTold) => Pick(rows, centrelineTold).Named;

    /// <summary>Waiting: how many of the flights it has to look at are still to be read or worked out. Then none is named.</summary>
    private static (NamedGoal? Named, int Waiting) Pick(IReadOnlyList<BookRow> rows, Func<BookRow, bool> centrelineTold)
    {
        if (rows.FirstOrDefault(r => r.Unread > 0) is { } part) return (null, part.Unread);
        var step = rows.Count / InsightsRules.GoalFlights * InsightsRules.GoalFlights;
        for (var count = Math.Max(step, InsightsRules.GoalTypeFlights); count <= rows.Count; count++)
        {
            var flown = rows.Take(count).ToList();
            if (!IsOpen(flown, count)) continue;
            var (named, waiting) = MostMissed(flown, centrelineTold);
            if (named is not null || waiting > 0) return (named, waiting);
        }
        return (null, 0);
    }

    /// <summary>The last 20 flights on the type flown last, or of all types while that one has under 10.</summary>
    private static (string? Type, IReadOnlyList<BookRow> Last) LookedAt(IReadOnlyList<BookRow> rows)
    {
        var type = rows.Count == 0 ? null : rows[^1].Aircraft;
        var last = rows.Where(r => type is not null && r.Aircraft == type).ToList();
        return last.Count < InsightsRules.GoalTypeFlights ? (null, rows.TakeLast(InsightsRules.Last).ToList()) : (type, last.TakeLast(InsightsRules.Last).ToList());
    }

    private static (NamedGoal? Named, int Waiting) MostMissed(IReadOnlyList<BookRow> rows, Func<BookRow, bool> centrelineTold)
    {
        var (type, last) = LookedAt(rows);
        string[] goals = type is null ? [Stable, Touchdown, Descent] : [Stable, Touchdown, Descent, Threshold, Centreline];
        if (last.Count(r => r.Flight.WaitsFor([.. goals.SelectMany(KeysOf)])) is > 0 and var waiting) return (null, waiting);
        // The first of equals: they are in their order.
        return (goals.Select(id => (Goal: new GoalChoice(id), Misses: Misses(new(id), last, centrelineTold)))
            .Where(g => g.Misses.Judged >= InsightsRules.GoalWindow && g.Misses.Missed >= InsightsRules.GoalMisses)
            .OrderByDescending(g => g.Misses.Missed).Select(g => new NamedGoal(g.Goal, type)).FirstOrDefault(), 0);
    }

    /// <summary>
    /// A goal's misses since the pilot picked it, and before, on the type that was flown last at that moment. The time before
    /// off blocks has nothing to do with the type, and where that type is not known there is none to go by: all flights then.
    /// A flight belongs to the side it was started on.
    /// </summary>
    /// <param name="rows">Oldest first.</param>
    /// <param name="ways">Finds the ways to the flights of its counts. Null: it has none.</param>
    public static SinceView Since(GoalChoice goal, DateTimeOffset picked, IReadOnlyList<BookRow> rows, Func<BookRow, bool> centrelineTold, SetWays? ways = null)
    {
        var type = goal.Id == Pushback ? null : (rows.LastOrDefault(r => r.Flight.At < picked) ?? rows.FirstOrDefault())?.Aircraft;
        var counted = type is null ? rows : rows.Where(r => r.Aircraft == type).ToList();
        var (since, before) = (counted.Where(r => r.Flight.At >= picked).ToList(), counted.Where(r => r.Flight.At < picked).TakeLast(InsightsRules.Last).ToList());
        var waits = !BookRow.Whole(counted, KeysOf(goal.Id));
        (string, string?)[] on = type is null ? [] : [("type", type)];
        var (waySince, wayBefore) = ways is null || waits ? default : (MissWays(ways, goal, since, centrelineTold, [.. on, ("since", FlightSet.Moment(picked))]),
            MissWays(ways, goal, before, centrelineTold, [.. on, ("before", FlightSet.Moment(picked)), ("last", "20")]));
        return new(Misses(goal, since, centrelineTold), Misses(goal, before, centrelineTold), type, counted.Select(r => r.Aircraft).Distinct().Count() > 1)
        {
            Waits = waits,
            Sets = CountSets.Of(("since.missed", waySince.Missed), ("since.judged", waySince.Judged), ("before.missed", wayBefore.Missed), ("before.judged", wayBefore.Judged)),
        };
    }

    /// <summary>The ways of a <see cref="MissView"/> over these flights.</summary>
    private static (string? Missed, string? Judged) MissWays(SetWays ways, GoalChoice goal, IReadOnlyList<BookRow> flights, Func<BookRow, bool> centrelineTold,
        (string, string?)[] on)
    {
        var judged = flights.Select(r => (Row: r, Met: Judge(goal, r, centrelineTold))).Where(j => j.Met is not null).ToList();
        return (ways.To(judged.Where(j => j.Met == false).Select(j => j.Row), [.. on, ("missed", goal.Id)]), ways.To(judged.Select(j => j.Row), on));
    }

    /// <summary>The two counts, over which flights, and that they are no finding. Nothing is credited with a difference.</summary>
    public static string Say(SinceView view)
    {
        static string Of(MissView m) => FormattableString.Invariant($"{m.Missed} of {m.Judged} {(m.Judged == 1 ? "flight" : "flights")}");
        if (view.Waits) return "Some of these flights are still being worked out. Until then nothing is counted.";
        var (since, before) = (view.Since, view.Before);
        var unjudged = since.Unjudged + before.Unjudged;
        var others = since.Judged + before.Judged > 0 ? "more" : unjudged == 1 ? "flight" : "flights";
        return string.Join(" ", new[]
        {
            since.Judged == 0 ? "No flight since you picked it that can be judged." : $"Missed on {Of(since)} since you picked it.",
            before.Judged == 0 ? "None before it that can be judged." : $"Before: on {Of(before)}.",
            view.Type is { } type ? $"Counted on the {type} alone." : view.Mixed ? "Counted over all your types." : "",
            unjudged == 0 ? "" : FormattableString.Invariant($"{unjudged} {others} can't be judged."),
            view.Enough ? ByChance : "Too few to call it a change.",
        }.Where(s => s != ""));
    }

    private const string ByChance =
        "Two counts, not a change. A goal is often picked after a weak stretch, and then part of a difference comes by itself.";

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
        var chosen = Chosen(stored);
        var ways = new SetWays(rows, new(centrelineTold, RateOf(chosen, draft)));
        CountSets? Sets(GoalChoice goal, string? type, IReadOnlyList<BookRow> last)
        {
            var way = MissWays(ways, goal, last, centrelineTold, type is null ? [("last", "20")] : [("type", type), ("last", "20")]);
            return CountSets.Of(("misses.missed", way.Missed), ("misses.judged", way.Judged));
        }
        // The pilot's own goals are counted over all flights, as they always were; a named one on the type it was named for.
        var (pick, waiting) = open && chosen.Count == 0 ? Pick(rows, centrelineTold) : (null, 0);
        IReadOnlyList<NamedGoal> goals = !open ? [] : chosen.Count > 0 ? chosen.Select(g => new NamedGoal(g, null)).ToList() : pick is not null ? [pick] : [];
        var latest = rows.Count == 0 ? null : rows[^1].Flight;
        var notes = latest is null ? [] : CoachNotes.From(latest.Metrics, FlightScores.Gates(latest.Metrics, draft), [], draft, muted);
        GoalView Goal(NamedGoal named)
        {
            var (goal, type) = named;
            var counted = type is null ? rows : rows.Where(r => r.Aircraft == type).ToList();
            List<bool> judged = [];
            var (unjudged, waits) = (0, false);
            // Newest first, until there are enough. One that waits may be among them: then nothing is counted yet.
            for (var i = counted.Count - 1; i >= 0 && judged.Count < InsightsRules.GoalWindow && !waits; i--)
            {
                if (counted[i].Flight.WaitsFor(KeysOf(goal.Id))) waits = true;
                else if (Judge(goal, counted[i], centrelineTold) is { } met) judged.Insert(0, met);
                else unjudged++;
            }
            waits |= judged.Count < InsightsRules.GoalWindow && rows.Any(r => r.Unread > 0);
            if (waits) (judged, unjudged) = ([], 0);
            var twenty = counted.TakeLast(InsightsRules.Last).ToList();
            var whole = BookRow.Whole(twenty, KeysOf(goal.Id));
            var picked = stored.FirstOrDefault(r => r.Kind == "goal" && r.Topic == goal.Id)?.At;
            var topic = goal.Id switch { Stable => "slowEarlier", Descent => "descentLate", _ => null };
            return new(goal.Id!, chosen.Count > 0, type, goal.From, goal.To, judged, judged.Count(m => m), unjudged,
                goal.Id == Touchdown ? rows.Count == 0 ? null : CoachNotes.Place(rows[^1]) : notes.FirstOrDefault(n => n.Kind == "try" && n.Topic == topic))
            {
                Waits = waits,
                Flights = whole ? twenty.Select(r => new GoalFlight(r.Flight.Id, Judge(goal, r, centrelineTold))).ToList() : [],
                Misses = whole ? Misses(goal, twenty, centrelineTold) : null,
                Sets = whole ? Sets(goal, type, twenty) : null,
                Since = chosen.Count > 0 && picked is { } at ? Since(goal, at, rows, centrelineTold, ways) : null,
            };
        }
        // The place on the runway is known of few flights at first, and of none without a list of runways.
        bool Offered(string id) => id is not (Threshold or Centreline) || chosen.Any(g => g.Id == id)
            || rows.Any(r => Judge(new(id), r, centrelineTold) is not null);
        var offered = Choices.Where(Offered).ToList();
        var (lookedType, looked) = LookedAt(rows);
        GoalMisses Missed(string id)
        {
            var goal = id == Rate ? RateOf(chosen, draft) : chosen.FirstOrDefault(g => g.Id == id) ?? new GoalChoice(id);
            return BookRow.Whole(looked, KeysOf(id))
                ? new(id, goal.From, goal.To, lookedType, Misses(goal, looked, centrelineTold)) { Sets = Sets(goal, lookedType, looked) }
                : new(id, goal.From, goal.To, lookedType, null);
        }
        return new(Version(stored), open, goals.Select(Goal).ToList(), offered, Bands,
            stored.Where(r => r.Kind == "mute" && muted.Contains(r.Topic)).Select(r => new MutedView(r.Topic,
                r.Until is { } until ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(until, zone).DateTime) : null)).ToList())
            { Waiting = waiting, Missed = open ? offered.Select(Missed).ToList() : [] };
    }
}
