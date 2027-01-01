using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Session;

namespace WayPoint.Tests;

/// <summary>
/// The airline's lists as the page is sent them, one view per state, from invented rows. The web tests render these files,
/// so the C# and TypeScript shapes can't drift apart. WAYPOINT_UPDATE_FIXTURES=1 writes them anew.
/// </summary>
public sealed class AirlineListsViewTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 10, 10, 0, 0, TimeSpan.Zero);

    private static FlightRow Row(int i, string departs) => ListText.Flight(
        new("XEXB", "XEXA", $"XAMPLE{100 + i}", "Example Air", "XTWN", departs, "21:05", "2:00", "Daily", ["UTC"]), Now);

    private static AirlineListsView View(ListsAt at, bool read, IReadOnlyList<FlightRow> flights, FleetView? fleet = null) =>
        new("example-version", at, read ? Now : null, read ? "XEXA" : null, flights.Count > 2, flights, fleet);

    public static TheoryData<string> Names => ["ready", "reading", "signed-out", "unreadable", "empty", "long", "open-booking", "airlines", "one-airline"];

    [Theory]
    [MemberData(nameof(Names))]
    public void Each_state_is_sent_as_the_page_reads_it(string name)
    {
        FlightRow[] two = [Row(1, "19:05"), Row(2, "20:30")];
        var fleet = new FleetView(new("XEXB", "XAMPLE101", "19:05"), ListsAt.Ready, Now, "XEXA",
            [new("X-EXMP", "Example Twinjet", false), new("X-OTHR", null, true)], new("120", "340", "XEXC"));
        var view = name switch
        {
            "ready" => View(ListsAt.Ready, true, two, fleet) with { Airline = new("Example Air", "operator", null) },
            "reading" => View(ListsAt.Reading, false, []),
            "signed-out" => View(ListsAt.SignedOut, false, []),
            // A failed "Check again": the old list stays, with its time.
            "unreadable" => View(ListsAt.Unreadable, true, two),
            // The menu has no "Flights From": the rows say no airport, and the list only its name.
            "open-booking" => View(ListsAt.Ready, true, [.. two.Select(f => f with { From = null })]) with
                { From = null, Airline = new("Example Air", "operator", null), Open = new("XEXA", "XEXC", "Example Coast Airport", "XEXC") },
            // The pilot's airlines as the choice page lists them: two, the first active; and one.
            "airlines" => View(ListsAt.Ready, true, two, fleet) with { Airline = new("Example Air", "select", 2) { List = [new("901", "Example Air", "XEXA", true), new("902", "Sample Air", "XEXB", false)] } },
            "one-airline" => View(ListsAt.Ready, true, two, fleet) with { Airline = new("Example Air", "select", 1) { List = [new("901", "Example Air", "XEXA", true)] } },
            "empty" => View(ListsAt.Ready, true, []),
            _ => View(ListsAt.Ready, true, Enumerable.Range(1, 60).Select(i => Row(i, "19:05")).ToList()),
        };
        StageSnapshotTests.Matches("airline", name, JsonSerializer.SerializeToNode(view, Snapshot.Json)!);
    }
}
