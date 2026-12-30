using WayPoint.Core.Insights;
using WayPoint.Core.Network;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;

namespace WayPoint.Tests;

public sealed class FlownRoutesTests
{
    private static LogbookFlight Flight(int day, string from, string to, int blockMinutes, bool done = true)
    {
        var at = Books.Day0.AddDays(day);
        return new()
        {
            Id = "f" + day, At = at, FirstSampleAt = at, Departure = from, Destination = to, OffBlocks = at,
            OnBlocks = done ? at.AddMinutes(blockMinutes) : null,
        };
    }

    [Fact]
    public void Directed_counts_last_and_median()
    {
        var routes = FlownRoutes.From(
            [Flight(0, "XEXA", "XEXB", 50), Flight(1, "XEXA", "XEXB", 70), Flight(2, "XEXA", "XEXB", 60), Flight(3, "XEXB", "XEXA", 40), Flight(4, "XEXA", "XEXC", 30, done: false)],
            null);
        Assert.Equal(2, routes.Count);
        var out1 = Assert.Single(routes, r => r.From == "XEXA" && r.To == "XEXB");
        Assert.Equal(3, out1.Times);
        Assert.Equal(60, out1.BlockMinutes);
        Assert.Equal(DateOnly.FromDateTime(Books.Day0.AddDays(2).UtcDateTime), out1.Last);
        Assert.Equal(1, Assert.Single(routes, r => r.From == "XEXB").Times);
    }

    [Theory]
    [InlineData(null, 2)]
    [InlineData(EndKind.Arrived, 2)]
    [InlineData(EndKind.NotKnown, 2)]
    [InlineData(EndKind.Returned, 1)]
    [InlineData(EndKind.Diverted, 1)]
    [InlineData(EndKind.AwayFromAirport, 1)]
    public void A_flight_that_ended_elsewhere_flew_no_route_to_its_planned_destination(EndKind? kind, int times)
    {
        var judged = Flight(1, "XEXA", "XEXB", 90) with { Judged = kind is { } k ? new(k, true, null, SaidBy.WayPoint, SaidBy.Pilot, null, null) : null };
        var route = FlownRoutes.From([Flight(0, "XEXA", "XEXB", 50), judged], null).Single();
        Assert.Equal((times, times == 2 ? 70 : 50), (route.Times, route.BlockMinutes));
    }

    [Fact]
    public void Each_registration_has_the_airlines_its_callsigns_named()
    {
        LogbookFlight With(int day, string? registration, string? callsign) => Flight(day, "XEXA", "XEXB", 50) with { Registration = registration, Callsign = callsign };
        var airlines = FlownRoutes.Airlines([With(0, "X-EXMP", "YMP4"), With(1, "x-exmp", "XMP12"), With(2, "X-EXMP", "XMP9"), With(3, "X-EXMQ", "XEXMQ"), With(4, null, "XMP1")]);
        Assert.Equal(["XMP", "YMP"], Assert.Single(airlines).Value);
        Assert.True(airlines.ContainsKey("X-EXMP"));
    }

    [Fact]
    public void From_airport_first()
    {
        var routes = FlownRoutes.From([Flight(5, "XEXB", "XEXA", 40), Flight(1, "XEXA", "XEXB", 50)], "XEXA");
        Assert.Equal("XEXA", routes[0].From);
    }

    [Fact]
    public void Another_airport_than_the_suggested_one_has_its_routes_too()
    {
        // Six newer routes from the suggested airport leave no room out for the older ones from another.
        var flights = Enumerable.Range(0, 6).Select(i => Flight(20 + i, "XEXA", "XTA" + (char)('A' + i), 50));
        var routes = FlownRoutes.From([.. flights, Flight(1, "XEXD", "XEXB", 40), Flight(2, "XEXD", "XEXC", 40)], "XEXA");
        Assert.Equal(["XTAF", "XTAE", "XTAD", "XTAC", "XTAB"], routes.Take(5).Where(r => r.From == "XEXA").Select(r => r.To));
        Assert.Equal([("XEXD", "XEXC"), ("XEXD", "XEXB")], routes.Skip(5).Select(r => (r.From, r.To)));
    }

    [Fact]
    public void A_large_logbook_is_held_to_its_limits()
    {
        // 20 airports with 19 routes each, 5700 flights; the higher the letter the later the flight.
        static string Airport(int i) => "XTA" + (char)('A' + i);
        LogbookFlight[] book = [.. from round in Enumerable.Range(0, 15) from a in Enumerable.Range(0, 20) from b in Enumerable.Range(0, 20) where a != b
            select Flight(round * 400 + a * 20 + b, Airport(a), Airport(b), 50)];
        // The suggested one was flown from longest ago: it is there beside the eight.
        var routes = FlownRoutes.From(book, Airport(0));
        Assert.Equal([0, 19, 18, 17, 16, 15, 14, 13, 12], routes.Select(r => r.From[^1] - 'A').Distinct());
        Assert.All(routes.GroupBy(r => r.From), g => Assert.Equal(FlownRoutes.PerAirport, g.Count()));
        Assert.Equal(45, routes.Count);
        Assert.True(routes.Zip(routes.Skip(1)).Where(p => p.First.From != Airport(0)).All(p => p.First.Last >= p.Second.Last));
        // One of the eight is suggested, or none: there is no ninth.
        Assert.Equal((40, 40), (FlownRoutes.From(book, Airport(19)).Count, FlownRoutes.From(book, null).Count));
        // What the largest offer adds to a snapshot.
        Assert.InRange(System.Text.Encoding.UTF8.GetByteCount(System.Text.Json.JsonSerializer.Serialize(routes, WayPoint.Core.Session.Snapshot.Json)), 2000, 4000);
    }

    [Fact]
    public void Imported_logbook_counts()
    {
        var session = new HistorySession("k", "XAMPLE1", Books.Day0, Books.Day0.AddMinutes(90), "XEXA", "XEXB");
        var routes = FlownRoutes.From([], null, imported: [new(new ImportedSession(session, "VATSIM", Books.Day0), Books.Day0.DateTime)]);
        var route = Assert.Single(routes);
        Assert.Equal((1, 90), (route.Times, route.BlockMinutes));
    }
}
