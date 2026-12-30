namespace WayPoint.Core.Insights;

/// <summary>The first recorded landing at an airport.</summary>
/// <param name="WithWayPoint">
/// It can only be called the first with wayPoint: a session brought in from before it names the airport, or does not say where it landed.
/// </param>
/// <param name="EarlierUnknown">An earlier recorded flight can't be told where it landed, so it may have been here.</param>
public sealed record FirstLanding(string Id, DateOnly Date, string Code, bool WithWayPoint, bool EarlierUnknown);

/// <summary>The route flown most, both directions together. A local flight has one code twice.</summary>
/// <param name="AsOften">Other routes flown as often. Of those this is the one flown last.</param>
public sealed record MostFlown(string A, string B, int Flights, int AsOften);

/// <summary>A month or a year of the pilot's own time zone, from the recorded flights that began in it.</summary>
/// <param name="Month">Null for a year.</param>
/// <param name="From">The day of its first flight, and <paramref name="Through"/> that of its last so far.</param>
/// <param name="Waiting">Flights whose values are still being worked out. Until it is 0 the rest is not the whole of it.</param>
/// <param name="Imported">Sessions brought in that began in it. They count in nothing else here.</param>
/// <param name="AirMinutes">The air times, added up. Like every figure here it says of how many flights.</param>
/// <param name="Route">Null while no route was flown twice.</param>
/// <param name="Routed">Flights whose two airports are known.</param>
/// <param name="PushbackMinutes">Before off blocks, from Start, added up.</param>
public sealed record ChapterView(
    int Year, int? Month, DateOnly From, DateOnly Through, int Flights, int Waiting, int Imported, Figure AirMinutes,
    IReadOnlyList<FirstLanding> FirstLandings, MostView Longest, MostView Across, MostFlown? Route, int Routed,
    StableShare Stable, Figure PushbackMinutes)
{
    /// <summary>The ways from its counts to their flights.</summary>
    public CountSets? Sets { get; init; }
}

/// <summary>The middle of a year's landings on one type. It is told and has no word: softer is not better.</summary>
/// <param name="G">Over the landings with a G. No value: too few of them to say, or a flight on the type is still being worked out.</param>
/// <param name="Rate">In ft/min, over those of the same landings that have a rate.</param>
/// <param name="Waits">A flight on the type is still being worked out: what is told of it so far is not the whole.</param>
public sealed record TypeTouchdown(string Type, Figure G, Figure Rate, bool Waits);

/// <param name="AirMinutes">January to December. A month without a flight counts 0 of 0; one whose flights can't be told has no value.</param>
/// <param name="Touchdowns">A line for each type, the one flown most first.</param>
/// <param name="NoType">Flights whose type is not known: their landings are in none of the lines.</param>
public sealed record YearView(ChapterView Year, IReadOnlyList<Figure> AirMinutes, IReadOnlyList<TypeTouchdown> Touchdowns, int NoType);

/// <param name="Months">The newest first, as the years. One without a recorded flight is not in it.</param>
/// <param name="Unreadable">Flights that are in none of this, for their rows can't be read: nobody knows of which month they are.</param>
/// <param name="Unread">Flights still to be read. Until it is 0 there is no month and no year.</param>
public sealed record ChaptersView(IReadOnlyList<ChapterView> Months, IReadOnlyList<YearView> Years, int Unreadable, int Unread = 0);

/// <summary>What happened in a month and in a year. A flight belongs to the day it began on, also when it lands on the next.</summary>
public static class Chapters
{
    /// <param name="rows">Oldest first.</param>
    /// <param name="counted">The sessions brought in, without those that are recorded flights.</param>
    public static ChaptersView Of(IReadOnlyList<BookRow> rows, int unreadable, IReadOnlyList<CountedSession>? counted = null)
    {
        if (rows.FirstOrDefault(r => r.Unread > 0) is { } part) return new([], [], unreadable, part.Unread);
        var sessions = counted ?? [];
        var firsts = Milestones.FirstLandings(BookRow.Counted(rows), unreadable, sessions).ToDictionary(f => f.Id);

        var ways = new SetWays(BookRow.Counted(rows), new(BookRow.CentrelineTold));

        ChapterView Chapter(IReadOnlyList<BookRow> flown, int year, int? month)
        {
            var flights = BookRow.Counted(flown);
            var (route, routed) = Route(flights);
            (string, string?) on = month is { } m ? ("month", FormattableString.Invariant($"{year:0000}-{m:00}")) : ("year", FormattableString.Invariant($"{year:0000}"));
            var way = route is { } most ? ways.To(flights.Where(r => Between(r) == (most.A, most.B)), [on, .. SetWays.Route(most.A, most.B)]) : null;
            return new(year, month, flown.Min(r => r.Date), flown.Max(r => r.Date), flown.Count, flown.Count(Marks.IsWaiting),
                sessions.Count(s => s.Date.Year == year && (month is null || s.Date.Month == month)),
                AirTime(flown), flights.Select(r => firsts.GetValueOrDefault(r.Flight.Id)).OfType<FirstLanding>().ToList(),
                Marks.Longest(flights), Marks.Across(flights), route, routed,
                LogbookQueries.StableOf(flights.Select(r => r.Stable1000).ToList()),
                LogbookQueries.SumOf(flights.Select(r => Evenings.Minutes(r.Flight)).ToList()))
            {
                Sets = CountSets.Of([("flights", ways.To(flown, on)), .. ways.Stable(flights, on),
                    ("route.flights", way)]),
            };
        }

        return new(
            rows.GroupBy(r => (r.Date.Year, r.Date.Month)).OrderByDescending(g => g.Key)
                .Select(g => Chapter(g.ToList(), g.Key.Year, g.Key.Month)).ToList(),
            rows.GroupBy(r => r.Date.Year).OrderByDescending(g => g.Key).Select(g =>
            {
                var (flown, flights) = (g.ToList(), BookRow.Counted(g.ToList()));
                return new YearView(Chapter(flown, g.Key, null),
                    Enumerable.Range(1, 12).Select(m => AirTime(flown.Where(r => r.Date.Month == m).ToList())).ToList(),
                    Touchdowns(flights), flights.Count(r => r.Aircraft is null));
            }).ToList(),
            unreadable);
    }

    private static Figure AirTime(IReadOnlyList<BookRow> flights) => LogbookQueries.SumOf(flights.Select(r => r.Flight.Metric("flight.airTime")).ToList());

    /// <summary>The airport a flight began at and the one it landed at, whichever way it went. Null: one is not known.</summary>
    private static (string A, string B)? Between(BookRow r) => r is not { Flight.Departure: { } from, End: { } to } ? null : string.CompareOrdinal(from, to) <= 0 ? (from, to) : (to, from);

    private static (MostFlown? Route, int Routed) Route(IReadOnlyList<BookRow> flights)
    {
        var routed = flights.Select(Between).OfType<(string A, string B)>().ToList();
        var routes = routed.Select((way, i) => (Way: way, At: i))
            .GroupBy(r => r.Way).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Max(r => r.At)).ToList();
        if (routes.Count == 0 || routes[0].Count() is not (>= 2 and var most)) return (null, routed.Count);
        return (new(routes[0].Key.A, routes[0].Key.B, most, routes.Count(g => g.Count() == most) - 1), routed.Count);
    }

    private static IReadOnlyList<TypeTouchdown> Touchdowns(IReadOnlyList<BookRow> flights) => flights
        .Where(r => r.Aircraft is not null).GroupBy(r => r.Aircraft!)
        .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
        .Select(g =>
        {
            var landings = g.Where(r => r.Touchdown.G is not null).ToList();
            var whole = BookRow.Whole(g, MetricKeys.Touchdown);
            Figure Middle(IEnumerable<double?> values, int of, int digits)
            {
                var told = values.OfType<double>().ToList();
                var middle = !whole || told.Count < InsightsRules.MiddleLandings ? null : LogbookQueries.Median(told);
                return new(middle is { } m ? Math.Round(m, digits, MidpointRounding.AwayFromZero) : null, told.Count, of);
            }
            return new TypeTouchdown(g.Key, Middle(landings.Select(r => r.Touchdown.G), g.Count(), 2), Middle(landings.Select(r => r.Rate), landings.Count, 0), !whole);
        }).ToList();
}
