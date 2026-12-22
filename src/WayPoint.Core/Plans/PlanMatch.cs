using WayPoint.Core.Aircraft;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Plans;

/// <summary>What was found among the plans of a planner that keeps no tag.</summary>
/// <param name="Plan">The flight's; null when none fits or two fit equally.</param>
/// <param name="Equal">Two fit equally well: which one is the flight's can't be told.</param>
public sealed record MatchedPlan(PlanAnswer.Got? Plan, bool Equal = false);

/// <summary>
/// The flight's plan without a tag: by route, aircraft and time. A plan for another route or another aircraft, or for another
/// time of the day, is refused. What one side does not say is not held against the plan, and does not speak for it.
/// </summary>
public static class PlanMatch
{
    /// <summary>How far the plan's off blocks may be from the departure the pilot chose. Placeholder value.</summary>
    public static readonly TimeSpan OffBlocksWithin = TimeSpan.FromHours(2);

    /// <param name="accepted">The id of a plan the pilot chose by name. When it is among them it is the one.</param>
    /// <param name="usable">Whether a plan may be the flight's at all: not one of a flight flown or cancelled.</param>
    public static MatchedPlan Of(PlanAnswer.Got read, StartInfo start, FlightPick? pick, string? accepted, Func<PlanSummary, bool> usable)
    {
        List<PlanAnswer.Got> all = [read with { Earlier = [] }, .. read.Earlier];
        if (accepted is not null && all.Find(g => g.Plan.RequestId == accepted) is { } chosen) return new(chosen);
        var best = all.Where(g => usable(g.Plan)).Select(g => (Got: g, Rank: RankOf(g.Plan, start, pick))).Where(g => g.Rank is not null)
            .OrderByDescending(g => g.Rank!.Value).Take(2).ToList();
        return best.Count == 0 ? new(null) : best.Count == 2 && best[0].Rank == best[1].Rank ? new(null, Equal: true) : new(best[0].Got);
    }

    /// <summary>A plan made for this flight comes first, then the one that says more of the aircraft, then the nearer off blocks. Null: it does not fit.</summary>
    private static (bool SinceStart, int Aircraft, long Near)? RankOf(PlanSummary plan, StartInfo start, FlightPick? pick)
    {
        if (start.From == "" || plan.Origin.Icao != start.From || plan.Destination.Icao != start.To) return null;
        if (Same(plan.AircraftIcao, pick?.AircraftType) is not { } type || Same(plan.Registration, pick?.Registration) is not { } registration) return null;
        var apart = Apart(plan, pick);
        if (apart > OffBlocksWithin) return null;
        return (plan.MadeAt > start.At, type + registration, -(apart ?? OffBlocksWithin).Ticks);
    }

    private static TimeSpan? Apart(PlanSummary plan, FlightPick? pick) =>
        pick is not null && (plan.Times.SchedOut ?? plan.Times.EstOut) is { } off ? (off - pick.DepartureTime).Duration() : null;

    /// <summary>1 when the two are the same, 0 when one is not known, null when they differ. Case, hyphens and spaces do not count.</summary>
    private static int? Same(string? a, string? b)
    {
        static string Plain(string? text) => new string([.. (text ?? "").Where(char.IsLetterOrDigit)]).ToUpperInvariant();
        var (x, y) = (Plain(a), Plain(b));
        return x == "" || y == "" ? 0 : x == y ? 1 : null;
    }

    /// <summary>What the plan in use was matched by, for the page: only what both sides say.</summary>
    public static string By(PlanSummary plan, FlightPick? pick)
    {
        List<string> by = ["route"];
        if (Same(plan.AircraftIcao, pick?.AircraftType) == 1 || Same(plan.Registration, pick?.Registration) == 1) by.Add("aircraft");
        if (Apart(plan, pick) <= OffBlocksWithin) by.Add("time");
        return by.Count == 1 ? by[0] : $"{string.Join(", ", by[..^1])} and {by[^1]}";
    }
}
