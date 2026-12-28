using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Insights;
using WayPoint.Core.Recording;

namespace WayPoint.Tests;

/// <summary>Logbook rows made by hand, one day apart from 1 March 2026.</summary>
internal static class Books
{
    public static readonly DateTimeOffset Day0 = new(2026, 3, 1, 18, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly Today = new(2026, 5, 1);

    public static Metric Told(string key, double? value) => value is { } v
        ? new(key, v, null, Confidence.Measured, null, FlightMetrics.Method, "track")
        : new(key, null, null, Confidence.CantTell, Reasons.NotRecorded, FlightMetrics.Method, "track");

    /// <summary>A flight of 60 block minutes with a Start 40 minutes before off blocks.</summary>
    public static BookRow Row(int day, string? from = "XEXA", string? to = "XEXB", double? rate = 150, bool? stable = true,
        string? type = "XTWN", int? score = null, string? registration = "X-EXMP", string? scenario = "justFly", double? g = null)
    {
        var at = Day0.AddDays(day);
        var off = at.AddMinutes(40);
        var flight = new LogbookFlight
        {
            Id = "f" + day, At = at, FirstSampleAt = at, Departure = from, Destination = to, Type = type, Registration = registration,
            Scenario = scenario, On = scenario is null ? FlightPlugins.None : Roles.Of(scenario), StartAt = at, OffBlocks = off, TakeOff = off.AddMinutes(8), Landed = off.AddMinutes(55),
            OnBlocks = off.AddMinutes(60), Metrics = g is null ? [Told("landing.rate", rate)] : [Told("landing.rate", rate), Told("landing.g", g)],
            Gates = [new(1000, stable, null, []), new(500, stable, null, [])],
        };
        return new(flight)
        {
            To = to, Aircraft = type, Local = at.DateTime,
            Landing = new("landing", score is null ? "partsOnly" : "scored", score, 1, 1, []),
        };
    }

    public static IReadOnlyList<BookRow> Rows(int count, Func<int, BookRow>? of = null) =>
        Enumerable.Range(0, count).Select(of ?? (i => Row(i))).ToList();

    public static InsightsView View(IReadOnlyList<BookRow> rows, DateOnly? today = null, TimeZoneInfo? zone = null) =>
        LogbookQueries.View(rows, rows.Count, 0, new("", false, [], [], [], []),
            new((today ?? Today).ToDateTime(new(20, 0)), TimeSpan.Zero), zone ?? TimeZoneInfo.Utc, ScoreDraft.Current);
}
