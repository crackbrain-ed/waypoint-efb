using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;

namespace WayPoint.Core.Insights;

/// <summary>What the page of one flight draws, judged by what was before it.</summary>
/// <param name="Flight">Its row in the logbook.</param>
/// <param name="Gaps">Null: its recording can't be read.</param>
/// <param name="Before">The flight before it in the book. Null: it is the first.</param>
/// <param name="After">The one after it. Null: it is the newest.</param>
/// <param name="Inside">What is inside the parts of <paramref name="Account"/>.</param>
/// <param name="Height">Drawn over that of a flight beside it, the landings one above the other.</param>
public sealed record FlightPageView(LogRow Flight, UsualView Usual, AccountView Account, ScoreView Landing, ScoreView Score, IReadOnlyList<GateView> Gates,
    PlaceView Place, WeatherSides Weather, WayWind Wind, GapsView? Gaps, RealTableView Real, string? Before, string? After,
    InsideView Inside, BesideView Beside, HeightLine Height)
{
    /// <summary>Some of its values are still to be worked out.</summary>
    public bool Waits { get; init; }
    /// <summary>Flights of the book that are still to be read: what is usual waits for them.</summary>
    public int Unread { get; init; }
}

/// <summary>The place on the runway and the wind there, as they are shown.</summary>
/// <param name="Runway">The one landed on, and <paramref name="Planned"/> the plan's.</param>
/// <param name="Point">Feet past the threshold.</param>
/// <param name="Side">Feet from the centreline, plus to the right.</param>
/// <param name="Exact">False: it is "about". Null without a place.</param>
/// <param name="Across">Whole knots, plus from the left.</param>
/// <param name="Ahead">Whole knots along the runway, plus from ahead.</param>
/// <param name="PointReason">Why there is no point; null when there is one, and while it is still to come. The same for the side and the wind across.</param>
public sealed record PlaceView(string? Runway, string? Planned, double? Point, double? Side, bool? Exact, double? Across, double? Ahead, string? PointReason, string? SideReason, string? AcrossReason);

/// <summary>The wind along the way, told and met: plus is from behind.</summary>
/// <param name="Points">One for each point of the plan. Empty with a <paramref name="Reason"/>.</param>
/// <param name="Told">The plan's average, and <paramref name="Met"/> the one flown in, in whole knots.</param>
/// <param name="OfOneWay">The two averages are of the same way and may be set side by side.</param>
public sealed record WayWind(IReadOnlyList<WindPoint> Points, ToldSide Told, ToldSide Met, bool OfOneWay, string? Reason);

/// <param name="Minutes">All of them together, a moment in two of them once.</param>
/// <param name="OnlyLastAway">There may have been other times away: see <see cref="FlightGaps"/>.</param>
public sealed record GapsView(IReadOnlyList<Gap> All, double Minutes, bool OnlyLastAway);

/// <summary>What of a flight's page needs its track. The rest is there when the page is opened.</summary>
public static class FlightPage
{
    /// <param name="rows">Oldest first.</param>
    /// <param name="at">Which of them it is.</param>
    public static FlightPageView Of(IReadOnlyList<BookRow> rows, int at, PlanSummary? plan, bool planUnread, RealTableView real)
    {
        var row = rows[at];
        double? Shown(string measure) => Usual.Value(row, measure, BookRow.CentrelineTold);
        string? Why(string key) => row.Flight.WaitsFor(key) ? null : Answers.Why(row, key);
        var (point, side) = (Shown(Usual.Point), LogbookQueries.SideOf(row, BookRow.CentrelineTold));
        // Each flight is judged by the ones before it: those after it change nothing but one thing. That a scenery lies beside wayPoint's
        // data is seen only with several landings there, and then holds for the old ones too: their centreline is no longer told, and their score goes without it.
        var usual = Usual.Of(rows.Take(at + 1).ToList(), BookRow.CentrelineTold)[^1];
        var account = LogbookQueries.Account(row);
        return new(LogbookQueries.Row(row, usual), usual, account, row.Landing, row.Score, row.Flight.Gates,
            new(BeforeYouGo.RunwayOf(row), plan?.DestinationRunway, point, side, LogbookQueries.ExactOf(row), AnswerPages.Told(row, MetricKeys.LandingCrosswind),
                AnswerPages.Told(row, MetricKeys.LandingHeadwind), point is null ? Why(MetricKeys.LandingPoint) : null,
                side is not null ? null : row.SceneryBeside ? Reasons.SceneryBeside : Why(MetricKeys.LandingCentreline),
                row.Flight.Metric(MetricKeys.LandingCrosswind) is null ? Why(MetricKeys.LandingCrosswind) : null),
            WeatherSides.Of(row), new([], InWhole(row, "flight.tailwindPlan"), InWhole(row, "flight.tailwind"), Answers.WindCompares(row),
                planUnread ? Reasons.PlanUnread : plan is null ? Reasons.NoPlan : null), null, real, null, null,
            InsideParts.Of(rows, at, account), Insights.Beside.Of(rows, row), new([], null))
        { Waits = row.Flight.Waits, Unread = row.Unread };
    }

    internal static ToldSide InWhole(BookRow row, string key) =>
        WeatherSides.Side(row, key) is { Value: { } kt } ? new(Answers.Whole(kt), null) : WeatherSides.Side(row, key);

    /// <summary>The page with what its track says.</summary>
    /// <param name="track">Null: it can't be read.</param>
    /// <param name="since">As <see cref="Insights.Gaps.Of"/> asks it.</param>
    public static FlightPageView With(FlightPageView page, StoredFlight flight, PlanSummary? plan, IReadOnlyList<TrackRow>? track, IReadOnlyList<EventRow> events, DateTimeOffset? since)
    {
        if (track is null) return page with { Wind = page.Wind with { Reason = page.Wind.Reason ?? Reasons.Unreadable }, Height = new([], Reasons.Unreadable) };
        var gaps = Insights.Gaps.Of(flight, track, events, since);
        var (_, takeOff, landed, _) = FlightFigures.Times(flight.Stages);
        var wind = page.Wind;
        if (plan is not null && wind.Reason is null)
        {
            IReadOnlyList<WindPoint> points = takeOff is { } off && landed is { } on
                ? ToldAndMet.WindAlong(plan, track, off, on).Select(p => p with { Nm = Tenth(p.Nm), ToldKt = Tenth(p.ToldKt), MetKt = Tenth(p.MetKt) }).ToList() : [];
            wind = wind with
            {
                Points = points,
                Reason = takeOff is null ? Reasons.NoTakeOff : landed is null ? Reasons.NoTimes : points.All(p => p.ToldKt is null) ? Reasons.NoPlanWind : null,
            };
        }
        return page with { Wind = wind, Height = Insights.Beside.HeightOf(track, takeOff, landed), Gaps = new(gaps.All, Tenth(gaps.Total.TotalMinutes), gaps.OnlyLastAway) };
    }

    private static double Tenth(double value) => Math.Round(value, 1, MidpointRounding.AwayFromZero) + 0.0;
    private static double? Tenth(double? value) => value is { } v ? Tenth(v) : null;
}
