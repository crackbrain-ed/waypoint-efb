namespace WayPoint.Core.Insights;

/// <summary>The flight that has the most of something.</summary>
/// <param name="Value">As it is shown: whole minutes or whole knots.</param>
/// <param name="To">Null when the landing place can't be told.</param>
/// <param name="G">The G at touchdown. Null: can't tell.</param>
public sealed record MostFlight(string Id, DateOnly Date, string? From, string? To, double Value, double? G);

/// <summary>The most of something, over the flights it can be told of.</summary>
/// <param name="Flight">The first that had it. Null: none had any, or with <paramref name="Counted"/> 0 it can't be told of one flight.</param>
/// <param name="Counted">Flights it can be told of, out of <paramref name="Of"/>. The most is the most of these alone.</param>
/// <param name="AsMuch">Later flights with the same value, as it is shown.</param>
public sealed record MostView(MostFlight? Flight, int Counted, int Of, int AsMuch)
{
    /// <summary>The value of one of the flights is still to come: none is named until it is there.</summary>
    public bool Waits { get; init; }
}

/// <param name="Flights">The next round number of flights.</param>
public sealed record RoundNumber(int Flights, int ToGo);

/// <summary>The pilot's marks, from recorded flights alone.</summary>
/// <param name="Longest">By air time, in minutes.</param>
/// <param name="Across">The wind across the runway at the landing, in knots, without its side.</param>
/// <param name="Ahead">The average wind from ahead over the flight, in knots.</param>
/// <param name="Run">The most soft or good landings in a row there ever were, and nothing of how a run goes now. Null under two, and while flights wait.</param>
/// <param name="Waiting">Flights whose values are still being worked out: a mark can change by them.</param>
/// <param name="Unreadable">Flights that are in none of this, for their rows can't be read.</param>
public sealed record MarksView(MostView Longest, MostView Across, MostView Ahead, int? Run, RoundNumber Next, int Waiting, int Unreadable);

/// <summary>The one place that says what was most. A flight without the value never has it, and the counts say how many are without.</summary>
public static class Marks
{
    /// <param name="rows">Oldest first.</param>
    /// <returns>Null while there are too few flights for a mark, and while flights are still to be read.</returns>
    public static MarksView? Of(IReadOnlyList<BookRow> rows, int unreadable) => rows.Count < InsightsRules.MarkFlights || rows.Any(r => r.Unread > 0) ? null
        : new(Longest(rows), Across(rows), Ahead(rows),
            BookRow.Whole(rows, MetricKeys.Touchdown) && Milestones.TouchdownRun(rows).Longest is >= 2 and var run ? run : null,
            Next(rows.Count), rows.Count(IsWaiting), unreadable);

    /// <summary>By the air time, which a pause and a go-around are no part of.</summary>
    internal static MostView Longest(IReadOnlyList<BookRow> rows) => Most(rows, r => r.Flight.Metric("flight.airTime"), "flight.airTime");

    internal static MostView Across(IReadOnlyList<BookRow> rows) => Most(rows, Together.WindAcross, MetricKeys.LandingCrosswind);

    private static MostView Ahead(IReadOnlyList<BookRow> rows) => Most(rows, r => -r.Flight.Metric("flight.tailwind"), "flight.tailwind");

    internal static bool IsWaiting(BookRow row) => row.Flight.Waits;

    /// <summary>A value that rounds to nothing is told, but is the most of nothing.</summary>
    private static MostView Most(IReadOnlyList<BookRow> rows, Func<BookRow, double?> of, string key)
    {
        var told = rows.Select(r => (Row: r, Value: of(r) is { } v && FlightWords.Sane(v) ? Math.Round(v, MidpointRounding.AwayFromZero) : (double?)null))
            .Where(f => f.Value is not null).ToList();
        if (!BookRow.Whole(rows, key)) return new(null, told.Count, rows.Count, 0) { Waits = true };
        var most = told.Select(f => f.Value!.Value).DefaultIfEmpty().Max();
        if (most < 1) return new(null, told.Count, rows.Count, 0);
        var row = told.First(f => f.Value == most).Row;
        return new(new(row.Flight.Id, row.Date, row.Flight.Departure, row.To, most, row.Touchdown.G),
            told.Count, rows.Count, told.Count(f => f.Value == most) - 1);
    }

    private static RoundNumber Next(int flights)
    {
        var next = (flights / InsightsRules.RoundFlights + 1) * InsightsRules.RoundFlights;
        return new(next, next - flights);
    }
}
