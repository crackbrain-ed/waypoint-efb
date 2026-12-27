namespace WayPoint.Core.Insights;

/// <summary>One of two groups of flights.</summary>
/// <param name="Count">Its flights where both what groups them and what is counted are known.</param>
/// <param name="Met">How many of them were stable. Null for a pair that has middles, and while a group is too small.</param>
/// <param name="Middle">The middle of their values, as it is shown. Null for a pair that has counts, and while a group is too small.</param>
public sealed record GroupView(string Id, int Count, int? Met = null, double? Middle = null);

/// <summary>Two groups side by side. It says what goes together, never why.</summary>
public sealed record PairView(GroupView First, GroupView Second)
{
    /// <summary>Flights on the type are still to be read or worked out: they may belong in either group.</summary>
    public bool Waits { get; init; }
    /// <summary>Whether the two middles differ: <see cref="Together.There"/>, <see cref="Together.MayBeChance"/> or <see cref="Together.Not"/>. Null without middles.</summary>
    public string? Difference { get; init; }
    /// <summary>Both groups have enough flights, and none waits. Until then there are only the counts.</summary>
    public bool Enough => !Waits && First.Count >= InsightsRules.GroupFlights && Second.Count >= InsightsRules.GroupFlights;
}

/// <summary>A difference between the two groups that is there inside the pilot's types, and not only between them.</summary>
/// <param name="Pair">The plain counts of the flights it rests on.</param>
/// <param name="Types">How many types those flights are on: the ones that have flights in both groups.</param>
/// <param name="OfTypes">How many types are in the book.</param>
public sealed record LinkView(PairView Pair, int Types, int OfTypes)
{
    /// <summary>It as it is said.</summary>
    public string Words => Together.Say(this);
}

/// <summary>The one place that puts two groups of the pilot's own flights side by side: on one type, but for the first page's sentence.</summary>
public static class Together
{
    public const string Late = "late", NotLate = "notLate", Across = "across", Calm = "calm", Night = "night", Day = "day";
    /// <summary>
    /// The middles are far enough apart to name and it is hardly chance; far enough apart, but it may well be chance; not far enough
    /// apart. Only the first may be told as a difference.
    /// </summary>
    public const string There = "there", MayBeChance = "mayBeChance", Not = "not";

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
    public static PairView DescentAndStable(IReadOnlyList<BookRow> rows, string? type)
    {
        var on = rows.Where(r => type is not null && r.Aircraft == type).ToList();
        return Shown(Descents(on) with { Waits = !BookRow.Whole(on, LinkKeys) });
    }

    private static readonly string[] LinkKeys = [.. MetricKeys.Descent, .. MetricKeys.Stable];

    private static PairView Descents(IEnumerable<BookRow> rows)
    {
        var told = rows.Select(r => (Late: IsLate(r), Stable: r.Stable1000)).Where(f => f is { Late: not null, Stable: not null }).ToList();
        GroupView Group(string id, bool late) => new(id, told.Count(f => f.Late == late), told.Count(f => f.Late == late && f.Stable == true));
        return new(Group(Late, true), Group(NotLate, false));
    }

    /// <summary>
    /// The link the first page tells, over all types. Each type's late flights are compared with its own others, so a type
    /// that is flown later and less stable than another makes none by itself. Null: too few flights, one that is still
    /// to be read or worked out, a difference that may well be chance, or plain counts that hardly show it.
    /// </summary>
    /// <param name="rows">The whole book. A flight whose type is not known can't be compared with its own.</param>
    public static LinkView? DescentLink(IReadOnlyList<BookRow> rows)
    {
        if (!BookRow.Whole(rows, LinkKeys)) return null;
        var types = rows.Where(r => r.Aircraft is not null).GroupBy(r => r.Aircraft).Select(Descents).ToList();
        // A type with flights in one group alone says nothing.
        var both = types.Where(p => p.First.Count > 0 && p.Second.Count > 0).ToList();
        GroupView Sum(string id, Func<PairView, GroupView> of) => new(id, both.Sum(p => of(p).Count), both.Sum(p => of(p).Met));
        var all = new PairView(Sum(Late, p => p.First), Sum(NotLate, p => p.Second));
        if (!all.Enough) return null;

        static double Points(PairView p) => 100.0 * p.First.Met!.Value / p.First.Count - 100.0 * p.Second.Met!.Value / p.Second.Count;
        // A type counts by its flights, but by no more than its smaller group can carry.
        static double Weight(PairView p) => (double)p.First.Count * p.Second.Count / (p.First.Count + p.Second.Count);
        // The margin is for the last digit of the divisions alone.
        const double Digit = 1e-9;
        var carried = both.Sum(Weight);
        if (carried < InsightsRules.GroupCarries - Digit) return null;
        var points = both.Sum(p => Weight(p) * Points(p)) / carried;
        return Math.Abs(points) >= InsightsRules.GroupPoints - Digit
            && Math.Sign(points) * Points(all) >= InsightsRules.GroupShown - Digit ? new(all, both.Count, types.Count) : null;
    }

    /// <summary>Feet off the centreline: with a wind across, and with hardly any. Those between are in neither.</summary>
    /// <param name="centrelineTold">As <see cref="Usual.Of"/> asks it.</param>
    public static PairView CrosswindAndCentreline(IReadOnlyList<BookRow> rows, string? type, Func<BookRow, bool> centrelineTold) =>
        Middles(rows, type, Usual.Centreline, MetricKeys.LandingCrosswind, centrelineTold, (Across, r => WindAcross(r) >= InsightsRules.CrosswindFrom),
            (Calm, r => WindAcross(r) < InsightsRules.CrosswindUnder));

    /// <summary>The G at touchdown of the same two groups. The two middles alone: nothing is said of what lies between them.</summary>
    public static PairView CrosswindAndTouchdown(IReadOnlyList<BookRow> rows, string? type) =>
        Middles(rows, type, Usual.Touchdown, MetricKeys.LandingCrosswind, _ => true, (Across, r => WindAcross(r) >= InsightsRules.CrosswindFrom),
            (Calm, r => WindAcross(r) < InsightsRules.CrosswindUnder)) with { Difference = null };

    /// <summary>The G at touchdown: at night in the sim, and by day.</summary>
    public static PairView NightAndTouchdown(IReadOnlyList<BookRow> rows, string? type) =>
        Middles(rows, type, Usual.Touchdown, MetricKeys.LandingSunHeight, _ => true, (Night, r => AtNight(r) == true), (Day, r => AtNight(r) == false));

    /// <summary>Feet off the centreline: at night in the sim, and by day.</summary>
    /// <param name="centrelineTold">As <see cref="Usual.Of"/> asks it.</param>
    public static PairView NightAndCentreline(IReadOnlyList<BookRow> rows, string? type, Func<BookRow, bool> centrelineTold) =>
        Middles(rows, type, Usual.Centreline, MetricKeys.LandingSunHeight, centrelineTold, (Night, r => AtNight(r) == true), (Day, r => AtNight(r) == false));

    /// <summary>What the first page says of a link: the plain counts, and over which types when there is more than one.</summary>
    public static string Say(LinkView link)
    {
        var (late, others) = link.Pair;
        var over = link.OfTypes == 1 ? "" : link.Types == link.OfTypes ? " Counted over all your types."
            : FormattableString.Invariant($" Counted over {link.Types} of your {link.OfTypes} types.");
        return FormattableString.Invariant($"Started down more than {InsightsRules.DescentMinutes} min late: stable at 1,000 ft on {late.Met} of {late.Count} flights. All others: on {others.Met} of {others.Count}.") + over;
    }

    private static PairView Middles(IReadOnlyList<BookRow> rows, string? type, string measure, string groupedBy, Func<BookRow, bool> centrelineTold,
        (string Id, Func<BookRow, bool> In) first, (string Id, Func<BookRow, bool> In) second)
    {
        var told = Usual.Values(rows, measure, type, centrelineTold).Where(v => v.Value is not null).ToList();
        List<double> Of(Func<BookRow, bool> group) => told.Where(v => group(v.Row)).Select(v => v.Value!.Value).ToList();
        var (one, two) = (Of(first.In), Of(second.In));
        var pair = Shown(new(new(first.Id, one.Count, Middle: Usual.Middle(one, measure)), new(second.Id, two.Count, Middle: Usual.Middle(two, measure)))
            { Waits = !Usual.Whole(rows, measure, type, groupedBy) });
        if (!pair.Enough) return pair;
        // Rounded: the difference of two middles is a hair off the figures that are shown.
        var apart = Math.Round(Math.Abs(pair.First.Middle!.Value - pair.Second.Middle!.Value), 2);
        return pair with
        {
            Difference = apart < (measure == Usual.Centreline ? InsightsRules.CentrelineFeet : InsightsRules.TouchdownG) ? Not
                : Spreads(one, two) >= InsightsRules.GroupSpreads ? There : MayBeChance,
        };
    }

    /// <summary>
    /// How often a value of the one group is above one of the other, against the half that chance gives, in spreads of chance
    /// (Mann and Whitney, with equal values counted as half). 0 when all are equal.
    /// </summary>
    private static double Spreads(List<double> one, List<double> two)
    {
        double all = one.Count + two.Count, pairs = (double)one.Count * two.Count;
        var above = one.Sum(a => two.Sum(b => a > b ? 1 : a == b ? 0.5 : 0));
        var equal = one.Concat(two).CountBy(v => v).Sum(v => Math.Pow(v.Value, 3) - v.Value);
        var spread = Math.Sqrt(pairs / 12 * (all + 1 - equal / (all * (all - 1))));
        return spread > 0 ? Math.Abs(above - pairs / 2) / spread : 0;
    }

    private static PairView Shown(PairView pair) =>
        pair.Enough ? pair : pair with { First = pair.First with { Met = null, Middle = null }, Second = pair.Second with { Met = null, Middle = null } };
}
