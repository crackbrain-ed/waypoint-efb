using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Insights;
using WayPoint.Core.Network;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;

namespace WayPoint.Tests;

/// <summary>What the imported sessions count for, and what they never touch.</summary>
public sealed class ImportedHistoryTests
{
    /// <summary>The flight of day 0: blocks 18:40 to 19:40.</summary>
    private static readonly DateTimeOffset Off = Books.Day0.AddMinutes(40);

    private static ImportedSession Session(DateTimeOffset start, double minutes = 60, string? callsign = null, string? from = null,
        string? to = null, DateTimeOffset? at = null) =>
        new(new HistorySession(start.ToString("o") + callsign + from, callsign, start, start.AddMinutes(minutes), from, to),
            "VATSIM", at ?? Books.Day0.AddDays(60));

    private static BookRow Row(string? connected = null, string? planned = null, string? scenario = "justFly")
    {
        var row = Books.Row(0, scenario: scenario);
        return row with { Flight = row.Flight with { Callsign = planned, NetworkCallsign = connected } };
    }

    private static InsightsView View(IReadOnlyList<BookRow> rows, TimeZoneInfo? zone, params ImportedSession[] sessions) =>
        LogbookQueries.View(rows, rows.Count, 0, new("", false, [], [], [], []),
            new(Books.Today.ToDateTime(new(20, 0)), TimeSpan.Zero), zone ?? TimeZoneInfo.Utc, ScoreDraft.Current, sessions);

    private static bool Matched(BookRow row, ImportedSession session) => View([row], null, session).Imported!.AlsoRecorded == 1;

    [Theory]
    // planned, connected, session callsign, session from, session to, matched
    [InlineData("XMP1", null, "xmp1 ", null, null, true)]
    [InlineData("XMP1", "XMP2", "XMP2", null, null, true)]
    [InlineData("XMP1", "XMP2", "XMP1", null, null, true)]
    [InlineData("XMP1", null, "XMP9", "XEXA", "XEXB", true)]
    [InlineData("XMP1", null, "XMP9", "XEXA", "XEXC", false)]
    [InlineData("XMP1", null, "XMP9", null, null, false)]
    [InlineData(null, null, "XMP9", "XEXC", null, false)]
    [InlineData(null, null, "XMP9", "XEXA", null, true)]
    [InlineData(null, null, "XMP9", null, null, true)]
    [InlineData("XMP1", null, null, null, null, true)]
    public void A_session_over_a_flight_matches_by_what_can_be_compared(
        string? planned, string? connected, string? callsign, string? from, string? to, bool matched) =>
        Assert.Equal(matched, Matched(Row(connected, planned), Session(Off, 60, callsign, from, to)));

    [Fact]
    public void The_connected_callsign_matches()
    {
        var row = Row(connected: "XMP2", planned: "XMP1");
        Assert.True(Matched(row, Session(Off, 60, "XMP2")));
        Assert.False(Matched(row, Session(Off, 60, "XMP3")));
    }

    [Theory]
    // Minutes from off blocks, minutes long, matched: half of the flight or half of the session.
    [InlineData(30, 120, true)]
    [InlineData(31, 120, false)]
    [InlineData(-90, 120, true)]
    [InlineData(-91, 120, false)]
    [InlineData(40, 30, true)]
    [InlineData(46, 30, false)]
    [InlineData(61, 30, false)]
    public void The_overlap_is_half_of_the_flight_or_of_the_session(int start, int minutes, bool matched) =>
        Assert.Equal(matched, Matched(Row(), Session(Off.AddMinutes(start), minutes)));

    [Fact]
    public void One_session_can_match_two_flights_and_two_sessions_one()
    {
        var second = Books.Row(0) with { };
        second = second with { Flight = second.Flight with { Id = "g", OffBlocks = Off.AddMinutes(70), OnBlocks = Off.AddMinutes(130) } };
        var over = View([Books.Row(0), second], null, Session(Off, 130)).Imported!;
        Assert.Equal((0, 1), (over.Sessions, over.AlsoRecorded));

        var two = View([Books.Row(0)], null, Session(Off, 25), Session(Off.AddMinutes(30), 30)).Imported!;
        Assert.Equal((0, 2), (two.Sessions, two.AlsoRecorded));
    }

    [Fact]
    public void Without_a_stored_session_there_is_no_imported_part() => Assert.Null(View([Books.Row(0)], null).Imported);

    [Fact]
    public void Hours_days_hour_cells_and_airports_count_what_is_not_recorded()
    {
        var alone = Books.Day0.AddDays(3).AddHours(-12);
        var view = View([Row()], null,
            Session(Off, 60), // recorded
            Session(alone, 90, from: "XEXA", to: "XHAA", at: Books.Day0.AddDays(61)),
            Session(alone.AddDays(1), 30));

        var imported = view.Imported!;
        Assert.Equal(("imported 1", "VATSIM", Books.Day0.AddDays(61)), (imported.Method, imported.Source, imported.BroughtInAt));
        Assert.Equal((2, 1, 1, 1, 120d, (DateOnly?)new DateOnly(2026, 3, 4), 1), (imported.Sessions, imported.AlsoRecorded,
            imported.WithRoute, imported.NoRoute, imported.OnlineMinutes, imported.Since, imported.Airports));
        Assert.Equal(
        [
            new ImportedRow(new(2026, 3, 5), null, null, 30), new ImportedRow(new(2026, 3, 4), "XEXA", "XHAA", 90),
        ], imported.Rows);
        Assert.Equal(
        [
            new DayCount(new(2026, 3, 1), 1, 0), new DayCount(new(2026, 3, 4), 0, 1), new DayCount(new(2026, 3, 5), 0, 1),
        ], view.You.Calendar.Days.Select(d => d with { Sets = null }));
        // Sunday 18:00 recorded; Wednesday and Thursday 06:00 imported.
        Assert.Equal([new HourCell(2, 6, 0, 1), new HourCell(3, 6, 0, 1), new HourCell(6, 18, 1, 0)], view.You.Hours.Cells);
        Assert.Equal((6, 22), (view.You.Hours.FirstHour, view.You.Hours.LastHour));
        Assert.Equal(3, view.You.Airports);
        Assert.Equal([("XEXA", 0, 1, 1), ("XEXB", 1, 1, 0), ("XHAA", 0, 0, 1)],
            view.Airports.Airports.Select(a => (a.Code, a.Visits, a.Flights, a.Imported)));
        Assert.Empty(view.Airports.Airports[^1].Log);
        Assert.DoesNotContain(view.Airports.Places, p => p.Code == "XHAA");
    }

    [Fact]
    public void An_imported_session_stretches_the_hours_shown()
    {
        var view = View([], null, Session(Books.Day0.AddHours(-16), 30), Session(Books.Day0.AddHours(5), 30));
        Assert.Equal((2, 24), (view.You.Hours.FirstHour, view.You.Hours.LastHour));
    }

    [Fact]
    public void The_online_share_counts_a_matched_just_fly_flight_and_every_imported_session()
    {
        var offline = Books.Row(10, scenario: "simbriefOffline");
        var view = View([Row(), offline], null, Session(Off, 60), Session(Books.Day0.AddDays(5)));
        Assert.Equal(new OnlineShare(2, 3), view.Imported!.Online);
        // The recorded figure stays what it was.
        Assert.Equal(0, view.You.Online);
    }

    [Fact]
    public void A_day_is_the_local_one()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("x", TimeSpan.FromHours(7), "x", "x");
        var view = View([], zone, Session(Books.Day0));
        Assert.Equal(new DateOnly(2026, 3, 2), Assert.Single(view.You.Calendar.Days).Date);
        Assert.Equal(new HourCell(0, 0, 0, 1), Assert.Single(view.You.Hours.Cells));
    }

    [Fact]
    public void With_every_session_recorded_nothing_is_added()
    {
        var view = View([Row()], null, Session(Off));
        Assert.Equal((0, 1, 0d, (DateOnly?)null, 0), (view.Imported!.Sessions, view.Imported.AlsoRecorded, view.Imported.OnlineMinutes,
            view.Imported.Since, view.Imported.Rows.Count));
        Assert.Equal(new OnlineShare(1, 1), view.Imported.Online);
    }

    [Fact]
    public void An_imported_session_never_counts_for_the_run()
    {
        var sessions = new[] { Off.AddDays(1).AddHours(5), Off.AddDays(20) }.Select(at => Session(at, from: "XEXC", to: "XEXD")).ToArray();
        Assert.Null(View(Books.Rows(2), null, sessions).Home.Run);
        var view = View(Books.Rows(3, i => Books.Row(i, g: 1.3)), null, sessions);
        Assert.Equal((2, new RunView(3, 3)), (view.Imported!.Sessions, view.Home.Run));
    }

    [Fact]
    public void Nothing_else_of_the_view_changes()
    {
        var rows = Books.Rows(25);
        var without = JsonSerializer.SerializeToNode(View(rows, null), Snapshot.Json)!;
        var with = JsonSerializer.SerializeToNode(View(rows, null,
            Session(Books.Day0.AddDays(40), 500, from: "XHAA", to: "XEXA")), Snapshot.Json)!;

        foreach (var node in new[] { without, with })
        {
            var you = node["you"]!.AsObject();
            you.Remove("calendar");
            you.Remove("hours");
            you.Remove("airports");
            node["airports"]!.AsObject().Remove("airports");
            node.AsObject().Remove("imported");
            // A month says how many sessions began in it, and counts them in nothing else.
            foreach (var month in node["chapters"]!["months"]!.AsArray().Concat(node["chapters"]!["years"]!.AsArray().Select(y => y!["year"])))
                month!.AsObject().Remove("imported");
        }
        Assert.Equal(without.ToJsonString(), with.ToJsonString());
    }
}
