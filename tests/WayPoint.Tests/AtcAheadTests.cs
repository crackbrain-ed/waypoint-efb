using WayPoint.Core.Network;
using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Plugins.Vatsim;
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
        Assert.Equal(("cantTell", "You are more than 50 NM from the planned route.", 1, 0), (off.State, off.Why, off.Here.Count, off.Next.Count));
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

    /// <summary>The spans with every area of the invented squares known: kind or callsign, from, to, and whether the aircraft is in it.</summary>
    private static AtcAhead Cut(double lon, string[] online, IReadOnlyList<Outline>? areas = null, PlanSummary? plan = null, double lat = 0.5) =>
        new([.. online.Select(c => SectorsTests.On(c))], plan ?? Plan, lat, lon, 360, false, areas ?? SectorsTests.Made().Areas);

    private static string Told(AtcAhead ahead) =>
        string.Join(", ", ahead.View.Spans.Select(s => $"{s.Callsign ?? s.Kind} {Math.Round(s.FromNm)}-{Math.Round(s.ToNm)}{(s.Here ? " here" : "")}"));

    [Fact]
    public void The_route_is_cut_into_who_is_online_nobody_seen_and_not_known()
    {
        // One degree is 60 nm. No centre's area covers the last half degree, only the approach's.
        var ahead = Cut(0.5, ["XEXX_CTR", "XEZZ_CTR"]);
        Assert.Equal("XEXX_CTR 0-31 here, noneSeen 31-150, XEZZ_CTR 150-211, unknown 211-240", Told(ahead));
        Assert.Equal(new AtcSpan("station", 0, ahead.View.Spans[0].ToNm, true, "XEXX_CTR", "Example", "134.350"), ahead.View.Spans[0]);
        Assert.All(ahead.View.Spans.Where(s => s.Kind != "station"), s => Assert.Equal((null, null, null), (s.Callsign, s.Name, s.Frequency)));
        // Nothing is left out between two of them.
        Assert.All(ahead.View.Spans.Zip(ahead.View.Spans.Skip(1)), pair => Assert.Equal(pair.First.ToNm, pair.Second.FromNm));
        // The one that goes offline leaves a stretch where nobody is seen.
        Assert.Equal("noneSeen 0-150 here, XEZZ_CTR 150-211, unknown 211-240", Told(Cut(0.5, ["XEZZ_CTR"])));
    }

    [Fact]
    public void Without_an_area_nobody_is_ever_said_to_be_missing()
    {
        Assert.Equal("XEYY_CTR 90-151", Told(Cut(0.5, ["XEYY_CTR"], [])).Split(", ")[1]);
        Assert.DoesNotContain(Cut(0.5, ["XEYY_CTR"], []).View.Spans, s => s.Kind == "noneSeen");
        Assert.Equal("unknown", Assert.Single(Look(0.5, []).View.Spans).Kind);
        // A gap between two areas.
        Assert.Equal("noneSeen 0-30 here, unknown 30-91, noneSeen 91-210, unknown 210-240", Told(Cut(0.5, [], [.. SectorsTests.Made().Areas.Where(o => o.Id != "XEXX-N")])));
    }

    [Fact]
    public void A_station_that_can_t_be_placed_makes_the_route_near_it_unknown_and_without_a_clue_all_of_it()
    {
        // All the areas on the route begin with the same two letters as XEQQ.
        Assert.Equal("unknown 0-240 here", Told(Cut(0.5, ["XEQQ_CTR"])));
        Assert.Equal("unknown 0-240 here", Told(Cut(0.5, ["XEQQ_APP"])));
        Assert.Equal("unknown 0-240 here", Told(Cut(0.5, ["ZZZZ_CTR"])));
        Assert.Equal("unknown 0-90 here, XEYY_CTR 90-151, unknown 151-240", Told(Cut(0.5, ["XEYY_CTR", "ZZZZ_CTR"])));
        var near = SectorsTests.On("XEQQ_CTR") with { Near = [SectorsTests.Made().Areas.Single(o => o.Id == "XEYY")] };
        Assert.Equal("noneSeen 0-90 here, unknown 90-151, noneSeen 151-210, unknown 210-240", Told(new AtcAhead([near], Plan, 0.5, 0.5, 360, false, SectorsTests.Made().Areas)));
    }

    [Fact]
    public void An_approach_without_an_outline_makes_a_circle_round_its_airport_unknown()
    {
        Outline all = new("XEWW", [[[-20, -10, 20, -10, 20, 10, -20, 10]]]);
        var along = Plan with { Origin = new("XEXA", 0, -15), Destination = new("XEXB", 0, 15), Fixes = [new("XAAAB", 0, -14.9, null, null, null), new("XAAAC", 0, 14.9, null, null, null)] };
        AtcAhead At(double lon, double airport, string callsign = "XEQQ_APP") => new([SectorsTests.On(callsign) with { Near = [all] }], along, 0, lon, 360, false, [all],
            icao => icao == "XEQQ" ? (airport, 0) : null);
        // 210 nm beside the route only the edge of the circle is on it: 66 nm to each side.
        var edge = At(-15, 3.5).View;
        Assert.Equal(["noneSeen", "unknown", "noneSeen"], edge.Spans.Select(s => s.Kind));
        Assert.InRange(edge.Spans[1].FromNm, 832, 836);
        Assert.InRange(edge.Spans[1].ToNm, 964, 968);
        Assert.Empty(edge.NearUnplaced);
        Assert.Equal(["XEQQ_APP"], At(0, 3.5).View.NearUnplaced);
        Assert.Equal("noneSeen", Assert.Single(At(-15, 3.7).View.Spans).Kind);
        // A centre has no airport: its areas count as before.
        Assert.Equal(("unknown", 1), (Assert.Single(At(-15, 3.5, "XEQQ_CTR").View.Spans).Kind, At(-15, 3.5, "XEQQ_CTR").View.NearUnplaced.Count));
    }

    [Fact]
    public void A_tower_online_leaves_the_route_at_its_airport_unknown()
    {
        Assert.Equal("noneSeen 0-234 here", Told(Cut(0.1, [])).Split(", ")[0]);
        Assert.Equal("unknown 0-10 here, noneSeen 10-234", string.Join(", ", Told(Cut(0.1, ["XEXA_TWR"])).Split(", ")[..2]));
        // Arriving under a known area.
        var arrival = Plan with { Destination = new("XEXB", 0.5, 3.9), Fixes = [Plan.Fixes[0], Plan.Fixes[1] with { Lon = 3.8 }] };
        Assert.Equal("noneSeen 0-54 here", Told(Cut(3, [], plan: arrival)));
        Assert.Equal("noneSeen 0-44 here, unknown 44-54", Told(Cut(3, ["XEXB_GND"], plan: arrival)));
        // Any other airport's says nothing of the route.
        Assert.Equal("noneSeen 0-54 here", Told(Cut(3, ["XEXC_TWR"], plan: arrival)));
    }

    [Fact]
    public void What_overlaps_has_its_own_start_and_end_the_centre_first()
    {
        Assert.Equal("noneSeen 0-150 here, XEZZ_CTR 150-211, XEXC_APP 180-196, unknown 211-240", Told(Cut(0.5, ["XEXC_APP", "XEZZ_CTR"])));
        Assert.Equal("XEYY_CTR 0-31 here, XE-U_CTR 0-91 here, unknown 91-120", Told(Cut(2.5, ["XEYY_CTR", "XE-U_CTR"])));
        Assert.StartsWith("XEZZ_CTR 0-25 here, XEXC_APP 0-10 here, ", Told(Cut(3.6, ["XEXC_APP", "XEZZ_CTR"])));
    }

    [Fact]
    public void A_sector_flown_twice_has_two_spans()
    {
        var back = Plan with { Destination = new("XEXB", 0.9, 0.3), Fixes = [Plan.Fixes[0], new("XAAAC", 0.5, 1.5, null, null, null)] };
        var spans = Cut(0.1, ["XEXX_CTR"], plan: back).View.Spans;
        Assert.Equal(["XEXX_CTR", "noneSeen", "XEXX_CTR"], spans.Select(s => s.Callsign ?? s.Kind));
        Assert.Equal([true, false, false], spans.Select(s => s.Here));
        Assert.Equal((spans[0].ToNm, spans[1].ToNm), (spans[1].FromNm, spans[2].FromNm));
        Assert.InRange(spans[1].FromNm, 54, 56);
        Assert.InRange(spans[1].ToNm, 112, 118);
    }

    [Fact]
    public void Off_the_route_there_are_no_spans_and_beside_it_the_aircraft_is_not_in_the_one_of_the_route()
    {
        Assert.Equal(("cantTell", 0), (Cut(0.5, ["XEXX_CTR"], lat: 1.5).View.State, Cut(0.5, ["XEXX_CTR"], lat: 1.5).View.Spans.Count));
        Assert.Empty(Cut(0.5, [], plan: Plan with { Fixes = [] }).View.Spans);
        Assert.Empty(Look(null, ["XEXX_CTR"]).View.Spans);
        Assert.Empty(AtcAheadView.Unread("VATSIM").Spans);
        // 36 nm north of it, outside every area.
        Assert.Equal("XEXX_CTR 0-31, noneSeen 31-210, unknown 210-240", Told(Cut(0.5, ["XEXX_CTR"], lat: 1.1)));
        Assert.StartsWith("noneSeen 0-210, ", Told(Cut(0.5, [], lat: 1.1)));
    }

    [Fact]
    public void A_corner_of_a_mile_and_more_is_seen_and_a_border_is_the_station_s()
    {
        var corner = new Station("XEQQ_CTR", "134.350", StationKind.Centre, null, null, [new("XEQQ", [[[1.02, 0, 1.04, 0, 1.04, 1, 1.02, 1]]])], null, []);
        var ahead = new AtcAhead([corner], Plan, 0.5, 0.5, 360, false, SectorsTests.Made().Areas);
        Assert.All(ahead.View.Next.Zip(new AtcAhead([corner], Plan, 0.5, 0.5, 360, false, SectorsTests.Made().Areas, simRate: 4).View.Next),
            p => Assert.Equal(p.First.Minutes!.Value / 4, p.Second.Minutes!.Value, 6));
        var span = Assert.Single(ahead.View.Spans, s => s.Kind == "station");
        Assert.True(span.FromNm <= 0.52 * 60 && span.ToNm >= 0.54 * 60 && span.ToNm - span.FromNm < 4, $"{span}");
    }

    [Fact]
    public void The_spans_go_on_across_the_180th_meridian()
    {
        var across = Plan with { Origin = new("XEXA", 0, 178), Destination = new("XEXB", 0, -178), Fixes = [new("XAAAB", 0, 178.2, null, null, null), new("XAAAC", 0, -178.2, null, null, null)] };
        Outline Area(string id, double west, double east) => new(id, [[[west, -1, east, -1, east, 1, west, 1]]]);
        var (west, east) = (Area("XEWW", 175, 180), Area("XEEE", -180, -175));
        var station = new Station("XEEE_CTR", "134.350", StationKind.Centre, null, null, [east], null, []);
        Assert.Equal("noneSeen 0-60 here, XEEE_CTR 60-180", Told(new AtcAhead([station], across, 0, 179, 360, false, [west, east])));
    }

    /// <summary>The page draws it as text; the core changes nothing of it and reads nothing into it.</summary>
    [Fact]
    public void A_callsign_holding_markup_goes_through_as_it_is()
    {
        const string name = "<img src=x onerror=alert(1)>_CTR";
        var span = new AtcAhead([SectorsTests.On("XEXX_CTR") with { Callsign = name, Name = "<b>Example</b>" }], Plan, 0.5, 0.5, 360, false).View.Spans[0];
        var said = System.Text.Json.JsonSerializer.SerializeToNode(span, Snapshot.Json)!;
        Assert.Equal((name, "<b>Example</b>"), ((string?)said["callsign"], (string?)said["name"]));
    }

    /// <summary>The work is counted, not timed: a busy PC changes nothing of it.</summary>
    [Fact]
    public void Four_hundred_controllers_on_a_long_route_ask_few_outlines()
    {
        var sectors = Sectors.Shipped();
        var names = sectors.Areas.Select(o => o.Id).Where(id => id.Length == 4).Distinct().Take(400).ToList();
        Assert.Equal(400, names.Count);
        List<Station> stations = [.. names.Select(id => new Station(id + "_CTR", "134.350", StationKind.Centre, id, null, [.. sectors.Areas.Where(o => o.Id == id)], id, []))];
        // Frankfurt to Buenos Aires, over 6,000 nm.
        var plan = Plan with { Origin = new("XEXA", 50, 8.5), Destination = new("XEXB", -34.8, -58.5), Fixes = [new("XAAAB", 49, 8, null, null, null), new("XAAAC", -34, -58, null, null, null)] };
        var ahead = new AtcAhead(stations, plan, 50, 8.5, 450, false, sectors.Areas);
        var points = ahead.View.Spans[^1].ToNm / AtcSpans.StepNm;
        Assert.InRange(points, 6000, 7000);
        // Every point against every outline would be over a thousand each.
        Assert.InRange(ahead.Asked, points, points * 30);
    }

    private sealed class Watched
    {
        private readonly AtcWatch _watch;
        public readonly FlightAlerts Alerts = new();
        public Watched() => _watch = new(Alerts);
        public List<string> Titles => Alerts.View(false)?.Select(a => a.Title).ToList() ?? [];
        public string Body(string title) => Alerts.View(false)!.Single(a => a.Title == title).Body;

        public bool Landed { set => _watch.Landed = value; }
        public void Quietly(int t, double lon, params string[] online) => _watch.Look(Look(lon, online), true, At(t), At(t), NetworkPace.Round * 4, quiet: true);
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
    public void In_a_critical_phase_the_ATC_ahead_waits_and_then_says_the_minutes_left()
    {
        double? Left(Watched w) => w.Titles.SingleOrDefault(t => t.StartsWith("ATC ahead", StringComparison.Ordinal)) is { } t ? double.Parse(t.Split(' ')[^2], System.Globalization.CultureInfo.InvariantCulture) : null;
        var (told, held) = (new Watched(), new Watched());
        var lon = 0.0;
        int t = 0;
        for (; Left(told) is null; t += 15, lon += 0.02)
        {
            Assert.True(lon < 3, "it never comes near");
            told.Feed(t, lon, "XEYY_CTR");
            if (t == 0) held.Feed(t, lon, "XEYY_CTR");
            else held.Quietly(t, lon, "XEYY_CTR");
        }
        Assert.Null(Left(held));
        held.Quietly(t, lon + 0.2, "XEYY_CTR");
        Assert.Null(Left(held));
        held.Feed(t + 15, lon + 0.2, "XEYY_CTR");
        Assert.InRange(Left(held)!.Value, 1, Left(told)!.Value - 1);
    }

    [Fact]
    public void After_the_landing_only_the_destination_and_the_alternate_are_news()
    {
        var w = new Watched();
        w.Feed(0, 1.5);
        w.Feeds(15, 90, 1.5, "XEYY_CTR", "XEXB_APP");
        Assert.Equal(2, w.Titles.Count(t => t.EndsWith("is online", StringComparison.Ordinal)));
        // After a gap of the feed too.
        w.Feed(400, 1.5, "XEYY_CTR", "XEXB_APP");
        w.Landed = true;
        Assert.Equal(["XEXB_APP is online"], w.Titles);
        w.Feeds(415, 600, 1.5, "XEYY_CTR", "XEXB_APP", "XEZZ_CTR", "XEXB_TWR");
        Assert.Equal(["XEXB_APP is online", "XEXB_TWR is online"], w.Titles.Order());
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
        Assert.Equal(("ATC ahead in about 9 min", "XEYY_CTR · Second · 134.350. Likely: sector levels aren't known.", ToastKind.AtcAhead), (alert.Title, alert.Body, alert.Kind));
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
        Assert.Equal(["ATC ahead in about 9 min"], w.Titles);
    }

    [Fact]
    public void A_station_of_interest_comes_and_goes()
    {
        var w = new Watched();
        w.Feed(0, 0.5);
        w.Feed(15, 0.5, "XEZZ_CTR", "XEXB_TWR", "XEXC_TWR", "XEXA_TWR", "XEQQ_CTR", "ZZZZ_TWR");
        Assert.Equal(["XEXB_TWR is online", "XEXC_TWR is online", "XEZZ_CTR is online"], w.Titles.Order());
        Assert.Equal("134.350 · at XEXB, your destination", w.Body("XEXB_TWR is online"));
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
        Assert.Equal("It was at XEXB, your destination.", w.Body("XEXB_TWR went offline"));
        // Back: no longer true, and told again only ten minutes after the last time.
        w.Feeds(390, 960, 0.5, "XEXB_TWR");
        Assert.Empty(w.Titles);
        w.Feed(975, 0.5, "XEXB_TWR");
        Assert.Equal(["XEXB_TWR is online"], w.Titles);
    }
}
