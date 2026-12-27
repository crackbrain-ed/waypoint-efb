namespace WayPoint.Core.Insights;

/// <summary>One of two groups of flights.</summary>
/// <param name="Count">Its flights where both what groups them and what is counted are known.</param>
/// <param name="Met">How many of them were stable. Null for a pair that has middles, and while a group is too small.</param>
/// <param name="Middle">The middle of their values, as it is shown. Null for a pair that has counts, and while a group is too small.</param>
public sealed record GroupView(string Id, int Count, int? Met = null, double? Middle = null);

/// <summary>Two groups side by side. It says what goes together, never why.</summary>
public sealed record PairView(GroupView First, GroupView Second)
{
    /// <summary>Both groups have enough flights. Until then there are only the counts.</summary>
    public bool Enough => First.Count >= InsightsRules.GroupFlights && Second.Count >= InsightsRules.GroupFlights;
}

/// <summary>The one place that puts two groups of the pilot's own flights side by side: on one type, but for the first page's sentence.</summary>
public static class Together
{
    public const string Late = "late", NotLate = "notLate", Across = "across", Calm = "calm", Night = "night", Day = "day";

    /// <summary>Started down later than the plan by more than the goal allows. Null: can't tell.</summary>
    public static bool? IsLate(BookRow row) =>
        row.Flight.Metric("flight.topOfDescent") - row.Flight.Metric("flight.topOfDescentPlan") is { } late ? late > InsightsRules.DescentMinutes : null;

    /// <summary>In whole knots, as it is shown, without its side. Null: can't tell.</summary>
    public static double? WindAcross(BookRow row) =>
        row.Flight.Metric(MetricKeys.LandingCrosswind) is { } wind ? Math.Round(Math.Abs(wind), MidpointRounding.AwayFromZero) : null;

    /// <summary>Null: can't tell.</summary>
    public static bool? AtNight(BookRow row) =>
        row.Flight.Metric(MetricKeys.LandingSunHeight) is { } sun ? sun < -InsightsRules.NightSunUnder : null;

    /// <summary>Stable at 1,000 ft: flights that started down late, and all others.</summary>
    /// <param name="type">A flight whose type is not known is in no group.</param>
    public static PairView DescentAndStable(IReadOnlyList<BookRow> rows, string? type) =>
        DescentAndStable(rows.Where(r => type is not null && r.Aircraft == type));

    private static PairView DescentAndStable(IEnumerable<BookRow> rows)
    {
        var told = rows.Select(r => (Late: IsLate(r), Stable: r.Stable1000)).Where(f => f is { Late: not null, Stable: not null }).ToList();
        GroupView Group(string id, bool late) => new(id, told.Count(f => f.Late == late), told.Count(f => f.Late == late && f.Stable == true));
        return Shown(Group(Late, true), Group(NotLate, false));
    }

    /// <summary>Feet off the centreline: with a wind across, and with hardly any. Those between are in neither.</summary>
    /// <param name="centrelineTold">As <see cref="Usual.Of"/> asks it.</param>
    public static PairView CrosswindAndCentreline(IReadOnlyList<BookRow> rows, string? type, Func<BookRow, bool> centrelineTold) =>
        Middles(rows, type, Usual.Centreline, centrelineTold, (Across, r => WindAcross(r) >= InsightsRules.CrosswindFrom),
            (Calm, r => WindAcross(r) < InsightsRules.CrosswindUnder));

    /// <summary>The G at touchdown: at night in the sim, and by day.</summary>
    public static PairView NightAndTouchdown(IReadOnlyList<BookRow> rows, string? type) =>
        Middles(rows, type, Usual.Touchdown, _ => true, (Night, r => AtNight(r) == true), (Day, r => AtNight(r) == false));

    /// <summary>
    /// What the first page says, or null: a group is too small, or the difference may well be chance. It is over the flights
    /// on all types together: a look for each type would be one more chance each to be wrong, and would need the flights of
    /// each. The page of the question shows both counts of one type at any difference.
    /// </summary>
    /// <param name="rows">The whole book.</param>
    public static string? Say(IReadOnlyList<BookRow> rows) =>
        DescentAndStable(rows) is { First: { Met: { } a, Count: var ofA }, Second: { Met: { } b, Count: var ofB } }
        && Math.Abs(a * ofB - b * ofA) * 100 >= InsightsRules.GroupPoints * ofA * ofB
            ? FormattableString.Invariant($"Started down more than {InsightsRules.DescentMinutes} min late: stable at 1,000 ft on {a} of {ofA} flights. All others: on {b} of {ofB}.")
            : null;

    private static PairView Middles(IReadOnlyList<BookRow> rows, string? type, string measure, Func<BookRow, bool> centrelineTold,
        (string Id, Func<BookRow, bool> In) first, (string Id, Func<BookRow, bool> In) second)
    {
        var told = Usual.Values(rows, measure, type, centrelineTold).Where(v => v.Value is not null).ToList();
        GroupView Group((string Id, Func<BookRow, bool> In) group)
        {
            var values = told.Where(v => group.In(v.Row)).Select(v => v.Value!.Value).ToList();
            return new(group.Id, values.Count, Middle: Usual.Middle(values, measure));
        }
        return Shown(Group(first), Group(second));
    }

    private static PairView Shown(GroupView first, GroupView second)
    {
        var pair = new PairView(first, second);
        return pair.Enough ? pair : new(first with { Met = null, Middle = null }, second with { Met = null, Middle = null });
    }
}
