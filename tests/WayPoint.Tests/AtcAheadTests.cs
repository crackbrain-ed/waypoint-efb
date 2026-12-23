using WayPoint.Core.Network;
using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Session;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The invented squares of <see cref="SectorsTests"/>: one degree each, the route through the middle of them.</summary>
public sealed class AtcAheadTests
{
    private static readonly PlanSummary Plan = Plans.Read("matching.json").Plan with
    {
        Origin = new("XEXA", 0.5, 0.1), Destination = new("XEXB", 0.5, 4.5), Alternate = "XEXC",
        Fixes = [new("XAAAB", 0.5, 0.2, null, null, null), new("XAAAC", 0.5, 4.4, null, null, null)],
    };

    private static AtcAhead Look(double? lon, string[] online, double? speed = 360, PlanSummary? plan = null, double lat = 0.5, bool ground = false) =>
        new([.. online.Select(c => SectorsTests.On(c))], plan ?? Plan, lon is null ? null : lat, lon, speed, ground);

    [Fact]
    public void The_station_here_and_the_ones_the_route_enters_next_nearest_first()
    {
        var view = Look(0.5, ["XEZZ_CTR", "XEYY_CTR", "XEXX_CTR", "XEXB_TWR", "XEXB_APP"]).View;
        Assert.Equal("ok", view.State);
        Assert.Equal(new AtcRow("XEXX_CTR", "Example", "134.350", null, null, false), Assert.Single(view.Here));
        Assert.Equal(["XEYY_CTR", "XEZZ_CTR", "XEXB_APP"], view.Next.Select(n => n.Callsign));
        Assert.Equal([false, false, true], view.Next.Select(n => n.AtArrival));
        // One and a half degrees, and up to one step more.
        Assert.InRange(view.Next[0].DistanceNm!.Value, 90, 95);
        Assert.Equal(view.Next[0].DistanceNm!.Value / 6, view.Next[0].Minutes!.Value, 6);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void Without_an_alternate_no_station_is_at_it(string? none)
    {
        // The network's own text: an airport that it names with nothing.
        var nowhere = new Station("XEQQ_TWR", "134.350", StationKind.Tower, null, "", [], null, []);
        var ahead = new AtcAhead([nowhere], Plan with { Alternate = none }, 0.5, 0.5, 360, false);
        Assert.Null(ahead.Concerns(nowhere));
    }

    [Fact]
    public void What_is_behind_is_not_ahead_and_slow_has_no_minutes()
    {
        Assert.Equal("none", Look(1.5, ["XEXX_CTR"]).View.State);
        Assert.Null(Look(0.5, ["XEYY_CTR"], speed: 20).View.Next[0].Minutes);
        Assert.Null(Look(0.5, ["XEYY_CTR"], speed: null).View.Next[0].Minutes);
    }

    [Fact]
    public void What_cant_be_told_says_why_and_the_station_here_still_shows()
    {
        var off = Look(0.5, ["XEXX_CTR", "XEYY_CTR"], plan: Plan with { Origin = new("XEXA", 5, 0), Destination = new("XEXB", 5, 4), Fixes = [.. Plan.Fixes.Select(f => f with { Lat = 5 })] }).View;
        Assert.Equal(("cantTell", "You are more than 50 nm from the plan route.", 1, 0), (off.State, off.Why, off.Here.Count, off.Next.Count));
        Assert.Equal("The plan has no route to place you on.", Look(0.5, [], plan: Plan with { Fixes = [] }).View.Why);
        var nowhere = Look(null, ["XEXX_CTR"]).View;
        Assert.Equal(("cantTell", "The aircraft doesn't report its position.", false, 0), (nowhere.State, nowhere.Why, nowhere.HereKnown, nowhere.Here.Count));
    }

    [Fact]
    public void An_unplaced_station_is_told_only_where_it_could_cover_the_aircraft()
    {
        Assert.Equal(["XEQQ_CTR", "XEQQ_APP"], Look(0.5, ["XEQQ_CTR", "XEQQ_APP", "XEQQ_TWR", "ZZZZ_CTR"]).View.NearUnplaced);
        Assert.Empty(Look(0.5, ["XEQQ_CTR"], lat: -20).View.NearUnplaced);
    }

    [Fact]
    public void The_rest_of_the_route_is_walked_in_steps_from_the_aircraft_across_the_180th_meridian_too()
    {
        var points = Assert.IsType<IReadOnlyList<RoutePoint>>(PlanRoute.Remaining(Plan, 0.5, 4), exactMatch: false);
        Assert.Equal([0, 5, 10, 15, 20, 24, 29, 30], points.Select(p => Math.Round(p.Nm)));
        Assert.Equal((0.5, 4.5), (points[^1].Lat, points[^1].Lon));
        var across = Plan with { Origin = new("XEXA", 0, 179), Destination = new("XEXB", 0, -179), Fixes = [new("XAAAB", 0, 179.2, null, null, null), new("XAAAC", 0, -179.2, null, null, null)] };
        Assert.All((IReadOnlyList<RoutePoint>)PlanRoute.Remaining(across, 0, 179.5), p => Assert.InRange(Math.Abs(p.Lon), 179, 180));
    }

    /// <summary>One flight's watch, with the alerts it raises.</summary>
    private sealed class Watched
    {
        private readonly AtcWatch _watch;
        public readonly FlightAlerts Alerts = new();
        public Watched() => _watch = new(Alerts);
        public List<string> Titles => Alerts.View(false)?.Select(a => a.Title).ToList() ?? [];
        public string Body(string title) => Alerts.View(false)!.Single(a => a.Title == title).Body;

        public void Feed(int t, double lon, params string[] online) => _watch.Look(Look(lon, online), true, At(t), At(t), NetworkPace.Round * 4);
        public void Ground(int t, params string[] online) => _watch.Look(Look(0.1, online, 0, ground: true), false, At(t), At(t), NetworkPace.Round * 4);
        public void Loaded(int t, double lon, params string[] online) => _watch.Look(Look(lon, online), false, At(t), At(t), NetworkPace.Round * 4);
        public void Moved(int feed, int t, double lon, params string[] online) => _watch.Look(Look(lon, online), true, At(feed), At(t), NetworkPace.Round * 4);
        /// <summary>The same every 15 s.</summary>
        public void Feeds(int from, int to, double lon, params string[] online)
        {
            for (var t = from; t <= to; t += 15) Feed(t, lon, online);
        }
    }

    [Fact]
    public void The_first_feed_and_the_first_after_a_gap_tell_nothing()
    {
        var w = new Watched();
        w.Feed(0, 1.5, "XEYY_CTR", "XEZZ_CTR");
        Assert.Empty(w.Titles);
        w.Feed(75, 1.6, "XEYY_CTR", "XEXB_APP");
        w.Feeds(90, 300, 1.6, "XEYY_CTR", "XEXB_APP");
        Assert.Empty(w.Titles);
    }

    [Fact]
    public void Ten_minutes_before_a_sector_and_on_leaving_it_between_feeds_too()
    {
        var w = new Watched();
        w.Feed(0, 0.1, "XEYY_CTR");
        w.Moved(0, 10, 1.1, "XEYY_CTR");
        var alert = Assert.Single(w.Alerts.View(false)!);
        Assert.Equal(("ATC ahead in 9 min", "XEYY_CTR · Second · 134.350. Likely: sector heights aren't known.", ToastKind.AtcAhead), (alert.Title, alert.Body, alert.Kind));
        w.Feed(15, 2.1, "XEYY_CTR");
        Assert.Empty(w.Titles);
        w.Feed(30, 3.1, "XEYY_CTR");
        Assert.Equal(["Leaving XEYY_CTR"], w.Titles);
        Assert.Equal("You have likely left its airspace.", w.Body("Leaving XEYY_CTR"));
        // Once per station and flight.
        w.Feed(45, 1.5, "XEYY_CTR");
        w.Feed(60, 2.5, "XEYY_CTR");
        w.Feed(75, 3.5, "XEYY_CTR");
        Assert.Empty(w.Titles);
    }

    [Fact]
    public void An_aircraft_that_has_not_moved_is_told_neither_ahead_nor_leaving()
    {
        var w = new Watched();
        w.Loaded(0, 2.1, "XEYY_CTR");
        w.Loaded(15, 1.1, "XEYY_CTR");
        w.Loaded(30, 1.1, "XEYY_CTR");
        Assert.Empty(w.Titles);
        // Moved on: what is ahead is told then.
        w.Feed(45, 1.1, "XEYY_CTR");
        Assert.Equal(["ATC ahead in 9 min"], w.Titles);
    }

    [Fact]
    public void A_station_of_interest_comes_and_goes()
    {
        var w = new Watched();
        w.Feed(0, 0.5);
        w.Feed(15, 0.5, "XEZZ_CTR", "XEXB_TWR", "XEXC_TWR", "XEXA_TWR", "XEQQ_CTR", "ZZZZ_TWR");
        Assert.Equal(["XEXB_TWR is online", "XEXC_TWR is online", "XEZZ_CTR is online"], w.Titles.Order());
        Assert.Equal("134.350 · at XEXB, your arrival", w.Body("XEXB_TWR is online"));
        Assert.Equal("134.350 · at XEXC, your alternate", w.Body("XEXC_TWR is online"));
        Assert.Equal("134.350 · on your route, likely in 26 min", w.Body("XEZZ_CTR is online"));
    }

    [Fact]
    public void The_departure_airport_counts_before_take_off()
    {
        var w = new Watched();
        w.Ground(0);
        w.Ground(15, "XEXA_TWR");
        Assert.Equal("134.350 · at XEXA, your departure", w.Body("XEXA_TWR is online"));
    }

    [Fact]
    public void Gone_is_told_after_two_minutes_and_a_station_back_before_that_is_not_told()
    {
        var w = new Watched();
        w.Feeds(0, 60, 0.5, "XEXB_TWR");
        w.Feeds(75, 180, 0.5);
        Assert.Empty(w.Titles);
        w.Feeds(195, 240, 0.5, "XEXB_TWR");
        Assert.Empty(w.Titles);
        w.Feeds(255, 375, 0.5);
        Assert.Equal(["XEXB_TWR went offline"], w.Titles);
        Assert.Equal("It was at XEXB, your arrival.", w.Body("XEXB_TWR went offline"));
        // Back: no longer true, and told again only ten minutes after the last time.
        w.Feeds(390, 960, 0.5, "XEXB_TWR");
        Assert.Empty(w.Titles);
        w.Feed(975, 0.5, "XEXB_TWR");
        Assert.Equal(["XEXB_TWR is online"], w.Titles);
    }
}
