using WayPoint.Core.Insights;
using WayPoint.Core.Network;
using WayPoint.Core.Recording;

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
    public void Imported_logbook_counts()
    {
        var session = new HistorySession("k", "XAMPLE1", Books.Day0, Books.Day0.AddMinutes(90), "XEXA", "XEXB");
        var routes = FlownRoutes.From([], null, imported: [new(new ImportedSession(session, "VATSIM", Books.Day0), Books.Day0.DateTime)]);
        var route = Assert.Single(routes);
        Assert.Equal((1, 90), (route.Times, route.BlockMinutes));
    }
}
