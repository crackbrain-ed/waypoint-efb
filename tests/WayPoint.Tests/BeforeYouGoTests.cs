using System.Diagnostics;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Airports;
using WayPoint.Core.Insights;
using WayPoint.Core.Network;
using WayPoint.Core.Recording;

namespace WayPoint.Tests;

/// <summary>A book for what is said before the next flight. Each airport is at its own place, and flights end where it is.</summary>
internal static class GoBook
{
    // XEXG and XEXH are one airport under two codes. XEXI is 3 nm from XEXF.
    private static readonly Dictionary<string, (double Lat, double Lon)> Places = new()
    {
        ["XEXA"] = (-35, -25), ["XEXB"] = (-36, -25), ["XEXC"] = (-37, -25), ["XEXD"] = (-38, -25), ["XEXE"] = (-39, -25), ["XEXF"] = (-40, -25),
        ["XEXG"] = (-41, -25), ["XEXH"] = (-41, -25), ["XEXI"] = (-40.05, -25),
    };

    public static readonly AirportDirectory Directory = AirportDirectoryTests.Read("# airports\n# countries\nXA\tExampleland\n# list\n"
        + string.Concat(Places.Select(p => FormattableString.Invariant($"{p.Key}\t\tField\tTown\tXA\t{p.Value.Lat}\t{p.Value.Lon}\tM\n"))));

    public static PlacesFlown Known(params AirportSeen[] plans)
    {
        var known = new KnownAirports();
        known.Add(plans);
        return new(Directory, known);
    }

    public static TrackPlace At(string code, double northNm = 0) => new(Places[code].Lat + northNm / 60, Places[code].Lon, Books.Day0);
    public static (double Lat, double Lon) Sim(string code) => Places[code];

    /// <param name="ended">Where it really stopped. Null: at the destination, or for one the directory lacks at no known place.</param>
    /// <param name="landed">False: it was never seen to land.</param>
    public static BookRow Flight(int day, string? from, string? to, string? type = "XTWN", double? air = 200, double? runway = 241, double? across = 9,
        double? g = 1.3, bool? stable = true, double taxi = 6, TrackPlace? ended = null, bool landed = true, string? method = null, bool unreadableAfter = false)
    {
        var row = Books.Row(day, from, to, type: type, stable: stable);
        Metric Value(string key, double? value) => Books.Told(key, value) with { Method = method ?? FlightMetrics.Method };
        return row with
        {
            UnreadableAfter = unreadableAfter,
            Flight = row.Flight with
            {
                FromPlace = from is not null && Places.ContainsKey(from) ? At(from) : null,
                LastPlace = ended ?? (to is not null && Places.ContainsKey(to) ? At(to) : null),
                Landed = landed ? row.Flight.Landed : null,
                OnBlocks = landed ? row.Flight.Landed!.Value.AddMinutes(taxi) : null,
                Metrics = [Value("flight.airTime", air), Value(MetricKeys.LandingRunway, runway), Value(MetricKeys.LandingCrosswind, across), Value("landing.g", g)],
            },
        };
    }

    public static CountedSession Session(int day, string? from, string? to)
    {
        var at = Books.Day0.AddDays(day);
        return new(new(new HistorySession("s" + day, null, at, at.AddHours(1), from, to), "Example", at), at.DateTime);
    }

    public static OwnFlights Own(params BookRow[] rows) => new(rows, 0, 0, [], []);
}

public sealed class BeforeYouGoTests
{
    private static BeforeView View(OwnFlights own, string to = "XEXC", string? type = "XTWN", string? from = "XEXA", DateTimeOffset? began = null,
        double? plan = null, PlacesFlown? places = null, params GoalView[] goals) =>
        BeforeYouGo.Of(new(from, to, type, plan, began), own, places ?? GoBook.Known(), goals);

    private static string? Line(BeforeView view, string id) => BeforeYouGo.Say(view).SingleOrDefault(l => l.Id == id)?.Words;

    private static BookRow Flight(int day, string? to = "XEXC", string? type = "XTWN", double? air = 200, double? runway = 241) =>
        GoBook.Flight(day, "XEXA", to, type, air, runway);

    [Fact]
    public void Risk_3_the_time_in_the_air_is_that_of_this_type_alone()
    {
        var own = GoBook.Own(Flight(0, type: "XREG", air: 400), Flight(1, air: 185), Flight(2, type: "XREG", air: 90), Flight(3, air: 211.4), Flight(4, type: null, air: 1),
            // The way back, and another airport, are other routes.
            GoBook.Flight(5, "XEXC", "XEXA", air: 5), Flight(6, "XEXB", air: 7));
        Assert.Equal(new RouteTimes(185, 211, 2, 2, "XTWN"), View(own).AirTime);
        Assert.Equal("3:05 h to 3:31 h over 2 flights on this route on the XTWN.", Line(View(own), "airTime"));
        Assert.Equal((90d, 400d, 2), (View(own, type: "xreg").AirTime!.From, View(own, type: "xreg").AirTime!.To, View(own, type: "xreg").AirTime!.Counted));
        // Not known on which type, or never flown on it: nothing is said.
        Assert.Null(View(own, type: null).AirTime);
        Assert.Null(View(own, type: "XJET").AirTime);
        // The last time there says its type when it was another one.
        Assert.Equal("runway 24L, 9 kt across, 1.30 G, on the XREG.", Line(View(GoBook.Own(Flight(0), Flight(1, type: "XREG"))), "last"));
    }

    [Fact]
    public void First_time_is_said_only_when_nothing_older_may_have_been_there()
    {
        var one = Flight(0, "XEXB");
        Assert.Equal("First time for you.", Line(View(GoBook.Own(one)), "been"));

        void NotFirst(string words, OwnFlights own, string to = "XEXC")
        {
            var view = View(own, to);
            Assert.False(view.Been.First);
            Assert.Null(view.Last);
            Assert.Equal(words, Line(view, "been"));
        }
        const string None1 = "No landing there is known in 1 flight with wayPoint.", None2 = "No landing there is known in 2 flights with wayPoint.";
        NotFirst("No flight with wayPoint yet.", GoBook.Own());
        NotFirst(None1 + " Brought in with this airport: 1 session.", GoBook.Own(one) with { Sessions = [GoBook.Session(-9, "XEXB", "XEXC"), GoBook.Session(-8, "XEXB", "XEXA")] });
        NotFirst(None1 + " Brought in with this airport: 1 session.", GoBook.Own(one) with { Sessions = [GoBook.Session(-9, "XEXC", null)] });
        NotFirst(None1 + " Brought in without both airports: 2 sessions.", GoBook.Own(one) with { Sessions = [GoBook.Session(-9, null, null), GoBook.Session(-8, null, "XEXA")] });
        NotFirst(None1 + " 1 more can't be read, or was not recorded to the end.", GoBook.Own(one) with { Unreadable = 1 });
        NotFirst(None1 + " 2 more can't be read, or were not recorded to the end.", GoBook.Own(one) with { Unreadable = 1, Unfinished = [Books.Day0.AddDays(-3)] });
        NotFirst(None1 + " Still to be read: 40 flights.", GoBook.Own(one) with { ToCome = 40 });
        // No airport and no place; cut off in the air, far away; and one that began there.
        const string May = " 1 of them may have been there.";
        NotFirst(None2 + May, GoBook.Own(Flight(0, null), Flight(1, "XEXB")));
        NotFirst(None2 + May, GoBook.Own(GoBook.Flight(0, "XEXA", "XEXC", ended: GoBook.At("XEXA", 20), landed: false), Flight(1, "XEXB")));
        NotFirst(None2 + " 1 flight began there.", GoBook.Own(GoBook.Flight(0, "XEXC", "XEXB"), Flight(1, "XEXB")));
        NotFirst("No landing there is known in 3 flights with wayPoint. 2 of them may have been there.", GoBook.Own(Flight(0, null), Flight(1, null), Flight(2, "XEXB")));
        NotFirst("No landing there is known in 3 flights with wayPoint. 1 of them may have been there.", GoBook.Own(Flight(0, null), Flight(1, "XEXB"), Flight(2, "XEXB")));
        // Beside flights that were there it is another one.
        NotFirst("No landing there is known in 3 flights with wayPoint. 1 flight began there. 1 other flight may have been there.",
            GoBook.Own(Flight(0, null), GoBook.Flight(1, "XEXC", "XEXB"), Flight(2, "XEXB")));
        Assert.Equal("1 landing there in 3 flights with wayPoint. 2 other flights may have been there.", Line(View(GoBook.Own(Flight(0, null), Flight(1), Flight(2, null))), "been"));
        // No flight that counts is not no flight.
        const string Uncounted = "No flight with wayPoint that can be counted yet.";
        NotFirst(Uncounted + " 1 can't be read, or was not recorded to the end.", GoBook.Own() with { Unreadable = 1 });
        NotFirst(Uncounted + " 1 can't be read, or was not recorded to the end.", GoBook.Own() with { Unfinished = [Books.Day0] });
        NotFirst(Uncounted + " Still to be read: 3 flights.", GoBook.Own() with { ToCome = 3 });
        // It began nobody knows where.
        NotFirst("Your 1 flight with wayPoint may have been there.", GoBook.Own(GoBook.Flight(0, null, "XEXB")));
        NotFirst("Your 1 flight with wayPoint may have been there. 1 more can't be read, or was not recorded to the end.", GoBook.Own(Flight(0, null)) with { Unreadable = 1 });

        // It landed for certain, at no known airport, and far from this one.
        Assert.True(View(GoBook.Own(GoBook.Flight(0, "XEXA", "XEXB", ended: GoBook.At("XEXB", 30)))).Been.First);
    }

    [Fact]
    public void A_diverted_flight_counts_where_it_landed()
    {
        var own = GoBook.Own(GoBook.Flight(0, "XEXA", "XEXB", ended: GoBook.At("XEXC", 1)));
        Assert.Equal("f0", View(own).Last!.Id);
        Assert.Equal(0, View(own, "XEXB").Been.Landings);
        Assert.True(View(own, "XEXB").Been.First);
        // It was going elsewhere: its time in the air is not that of this route.
        Assert.Null(View(own).AirTime);
        Assert.Equal(new RouteTimes(185, 185, 1, 1, "XTWN"), View(GoBook.Own([.. own.Rows, Flight(1, air: 185)])).AirTime);
    }

    [Fact]
    public void An_airport_known_by_two_codes_is_one_place()
    {
        Assert.Equal(1, View(GoBook.Own(Flight(0, "XEXG")), "XEXH").Been.Landings);
        Assert.Equal(1, View(GoBook.Own(Flight(0, "XEXG")), "XEXH").AirTime!.Counted);
        // Two fields 3 nm apart are two.
        Assert.True(View(GoBook.Own(Flight(0, "XEXF")), "XEXI").Been.First);
        // An old code the file lacks, placed by its plan a little beside the new one.
        var plan = new AirportSeen("XOLD", -37.005, -25, Books.Day0);
        Assert.Equal(1, View(GoBook.Own(Flight(0, "XOLD")), places: GoBook.Known(plan)).Been.Landings);
        // One that nobody can place may be the same airport.
        Assert.Equal((0, 1), (View(GoBook.Own(Flight(0, "XOLD"))).Been.Landings, View(GoBook.Own(Flight(0, "XOLD"))).Been.MayHaveBeen));
    }

    [Fact]
    public void The_last_time_says_what_can_not_be_told()
    {
        var view = View(GoBook.Own(GoBook.Flight(0, "XEXA", "XEXC", runway: null, across: null, g: null)));
        Assert.Equal("wayPoint doesn't know the runway, nor the wind across, nor the G.", Line(view, "last"));
        var onAnother = View(GoBook.Own(GoBook.Flight(0, "XEXA", "XEXC", runway: null, across: null)), type: "XPRP");
        Assert.EndsWith(" G, on the XTWN. wayPoint doesn't know the runway, nor the wind across.", Line(onAnother, "last"));
        // Each says its own reason: no runway fits, none is known there, or it is still to come.
        var there = Flight(5);
        static BookRow With(BookRow row, params Metric[] metrics) => row with { Flight = row.Flight with { Metrics = metrics } };
        foreach (var (reason, said) in new[] { (Reasons.NoRunwayMatch, "no single one fits the landing"), (Reasons.NoRunwayData, "it has no runway data there") })
        {
            Metric None(string key) => Books.Told(key, null) with { Reason = reason };
            Assert.Equal($"1.30 G. wayPoint doesn't know the runway ({said}), nor the wind across without the runway.",
                Line(View(GoBook.Own(With(there, None(MetricKeys.LandingRunway), None(MetricKeys.LandingCrosswind), Books.Told("landing.g", 1.3) with { Method = FlightMetrics.Method }))), "last"));
        }
        Assert.StartsWith("runway not worked out yet, wind across not worked out yet, ", Line(View(GoBook.Own(there with { Flight = there.Flight with { Metrics = [], NotWorkedOut = true } })), "last"));
        Assert.Equal(Books.Day0.UtcDateTime.Date, BeforeYouGo.Say(view).Single(l => l.Id == "last").On!.Value.ToDateTime(default));

        const string Unsure = "The last landing wayPoint knows enough about: runway 24L, 9 kt across, 1.30 G.", Sure = "runway 24L, 9 kt across, 1.30 G.";
        Assert.Equal(Sure, Line(View(GoBook.Own(Flight(0, null), there, Flight(6, "XEXB"))), "last"));
        Assert.Equal(Unsure, Line(View(GoBook.Own(there, Flight(6, null))), "last"));
        // With nothing known of it, it is not one wayPoint knows enough about.
        Assert.StartsWith("wayPoint doesn't know the runway", Line(View(GoBook.Own(With(there, new Metric[] { Books.Told(MetricKeys.LandingRunway, null), Books.Told(MetricKeys.LandingCrosswind, null), Books.Told("landing.g", null) }), Flight(6, null))), "last"));
        Assert.Equal(Unsure, Line(View(GoBook.Own(there with { UnreadableAfter = true }) with { Unreadable = 1 }), "last"));
        // One that can't be read, before the first row or nobody knows where; and one that lies before it for certain.
        Assert.Equal(Unsure, Line(View(GoBook.Own(there) with { Unreadable = 1 }), "last"));
        Assert.Equal(Sure, Line(View(GoBook.Own(Flight(0) with { UnreadableAfter = true }, there) with { Unreadable = 1 }), "last"));
        Assert.Equal(Unsure, Line(View(GoBook.Own(there) with { Unfinished = [Books.Day0.AddDays(6)] }), "last"));
        Assert.Equal(Unsure, Line(View(GoBook.Own(there) with { Sessions = [GoBook.Session(6, "XEXB", "XEXC")] }), "last"));
        Assert.Equal(Sure, Line(View(GoBook.Own(there) with { Unfinished = [Books.Day0], Sessions = [GoBook.Session(1, "XEXB", "XEXC"), GoBook.Session(6, "XEXC", "XEXB")] }), "last"));
    }

    [Theory]
    [InlineData(241.0, "24L")]
    [InlineData(60.0, "06")]
    [InlineData(363.0, "36R")]
    [InlineData(92.0, "09C")]
    [InlineData(3.0, null)]
    [InlineData(245.0, null)]
    [InlineData(1e300, null)]
    [InlineData(null, null)]
    public void The_name_of_a_runway(double? code, string? name) => Assert.Equal(name, BeforeYouGo.RunwayOf(Flight(0, runway: code)));

    [Fact]
    public void Runways_from_2_landings_and_the_middles_from_3_each_with_its_count()
    {
        BookRow Landing(int day, double? runway, double taxi, bool? stable) => GoBook.Flight(day, "XEXA", "XEXC", runway: runway, taxi: taxi, stable: stable);
        var one = View(GoBook.Own(Landing(0, 241, 6, true)));
        Assert.Equal((null, null, null), (one.Runways, one.TaxiIn, one.Stable));
        Assert.Equal("3:20 h, on 1 flight on this route on the XTWN.", Line(one, "airTime"));

        var two = View(GoBook.Own(Landing(0, 241, 6, true), Landing(1, 60, 9, true)));
        // As often: the one of the last landing first.
        Assert.Equal("06 on 1 of 2 landings, 24L on 1.", Line(two, "runways"));
        Assert.Equal((null, null), (two.TaxiIn, two.Stable));
        Assert.Equal("3:20 h on each of 2 flights on this route on the XTWN.", Line(two, "airTime"));

        var four = View(GoBook.Own(Landing(0, 241, 6, true), Landing(1, 60, 9, false), Landing(2, null, 4, null), Landing(3, 241, 0, true)), plan: 5);
        Assert.Equal("24L on 2 of 4 landings, 06 on 1. Can't tell on 1.", Line(four, "runways"));
        Assert.Equal("6 min, the middle of 3 landings. The plan gives 5 min. Can't tell on 1.", Line(four, "taxiIn"));
        Assert.Equal("Stable at 1,000 ft on 2 of 3 landings. Can't tell on 1.", Line(four, "stable"));
        Assert.Equal("4 landings there in 4 flights with wayPoint.", Line(four, "been"));
    }

    [Fact]
    public void A_book_still_being_worked_out_says_nothing_of_what_is_usual()
    {
        BookRow[] rows = [.. Enumerable.Range(0, 4).Select(i => Flight(i))];
        void Waits(int flights, OwnFlights own)
        {
            var view = View(own);
            Assert.Equal((flights, null, null, null, null), (view.Waiting, view.Runways, view.TaxiIn, view.Stable, view.AirTime));
            Assert.StartsWith($"Still being worked out: {flights} flight", Line(view, "waiting"));
            // What the last landing was is no "usual".
            Assert.NotNull(view.Last);
        }
        Waits(1, GoBook.Own([.. rows, GoBook.Flight(4, "XEXA", "XEXC", method: "metrics 0")]));
        Waits(1, GoBook.Own([.. rows, rows[0] with { Flight = rows[0].Flight with { PlanUnread = true } }]));
        Waits(30, GoBook.Own(rows) with { ToCome = 30 });
        // One as 1.0.15 kept it lacks the runway alone.
        var kept = GoBook.Flight(4, "XEXA", "XEXC");
        kept = kept with { Flight = kept.Flight with { Metrics = MetricMethods.All[0].Keys.Select(k => (kept.Flight.Metrics.FirstOrDefault(m => m.Key == k) ?? Books.Told(k, null)) with { Method = "metrics 1" }).ToList() } };
        var view = View(GoBook.Own([.. rows, kept]));
        Assert.True(view is { Waiting: 1, Runways: null, TaxiIn: not null, Stable: not null, AirTime.Of: 5 });
        Assert.Equal("Still being worked out: 1 flight. Until then the runways there are not told.", Line(view, "waiting"));
        // One of another airport changes nothing here.
        Assert.Equal(0, View(GoBook.Own([.. rows, GoBook.Flight(4, "XEXA", "XEXB", method: "metrics 0")])).Waiting);
    }

    [Fact]
    public void The_flight_itself_is_not_the_last_time()
    {
        var began = Books.Day0.AddDays(3);
        var own = GoBook.Own(Flight(0, "XEXB"), Flight(3)) with { Unfinished = [began], Sessions = [GoBook.Session(3, "XEXA", "XEXC")] };
        Assert.True(View(own, began: began).Been.First);
        Assert.Equal("f3", View(own).Last!.Id);
        // A flight begun the same day before it does count.
        Assert.Equal(1, View(own, began: began.AddHours(3)).Been.Landings);
    }

    [Fact]
    public void The_goal_says_its_count_and_its_type()
    {
        GoalView Goal(string id, string? type, params bool[] last) => new(id, true, type, null, null, last, last.Count(m => m), 0, null);
        var view = View(GoBook.Own(Flight(0)), goals: [Goal("descent", "XTWN", true, false, true), Goal("centreline", null)]);
        Assert.Equal("Met on 2 of your last 3 flights that can be judged, on the XTWN.", Line(view, "goal:descent"));
        Assert.Equal("No flight yet that can be judged.", Line(view, "goal:centreline"));
    }

    [Fact]
    public void A_book_of_1000_flights_is_quick()
    {
        string[] codes = ["XEXA", "XEXB", "XEXC", "XEXD", "XEXE", "XEXF", "XEXG", "XEXH", "XEXI"];
        // One in ten is diverted, each to a place of its own.
        var own = GoBook.Own([.. Enumerable.Range(0, 1000).Select(i => GoBook.Flight(i, codes[i % 9], codes[(i * 5 + 1) % 9], i % 3 == 0 ? "XREG" : "XTWN",
            ended: i % 10 == 0 ? GoBook.At("XEXD", i / 1000.0) : null))]) with { Sessions = [.. Enumerable.Range(0, 1000).Select(i => GoBook.Session(i, codes[i % 9], "XEXB"))] };
        var places = new PlacesFlown(AirportDirectory.Shipped(), new());
        var watch = Stopwatch.StartNew();
        foreach (var p in new[] { places, GoBook.Known() })
        {
            Assert.Equal(1000, View(own, places: p).Been.Flights);
            FlyNext.Of(own, p, null);
        }
        Assert.True(watch.ElapsedMilliseconds < 1000, $"{watch.ElapsedMilliseconds} ms");
    }
}
