using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>Going back, or to another airport than booked: when it is asked, and when it never is.</summary>
public sealed partial class GoingTests : PlanSessionSetUp
{
    // Along 35 degrees south, where a degree east is about 49 NM. XEXC lies beside the way, XEXD is a strip under it.
    private const string Airports = """
        # Invented airports
        # countries
        XA	Exampleland
        XB	Westland
        # airports: icao iata name city country lat lon type
        XEXA	EXA	Example International Airport	Exampleton	XA	-35	-25	L
        XEXB	EXB	Harbour Field	Exampleton	XA	-35	-7.226	L
        XEXC	EXC	Middle Field	Exampleton	XB	-35	-16	M
        XEXD		Lakeside Strip	Lakeside	XA	-35.05	-16.2	S

        """;

    private double _lat = -35, _lon = -25, _feet = 500;

    public GoingTests()
    {
        _t = 2;
        _directory = AirportDirectoryTests.Read(Airports);
        _localTimes = new(_directory, new Zones());
        _session = New(_store);
    }

    private sealed class Zones : WayPoint.Core.Airports.ICountryZones
    {
        public IReadOnlyList<TimeZoneInfo> Of(string country) =>
            [TimeZoneInfo.CreateCustomTimeZone($"Example/{country}", TimeSpan.FromHours(country == "XB" ? 3 : -2), country, country)];
    }

    private static PlanSummary Booked(PlanSummary p, double toLon = -7.226) => p with
    {
        Origin = new("XEXA", -35, -25) { ElevationFt = 500 }, Destination = new("XEXB", -35, toLon) { ElevationFt = 500 }, Alternate = null, InitialAltitudeFt = 35000,
        Fixes = [new("XAAAA", -35, -24.9, 1500, 40, null), new("XAAAB", -35, -24.9 + (toLon + 24.9) / 2, 35000, 4000, null), new("XAAAC", -35, toLon, 3000, 8100, null)],
    };

    private void Begin(Func<PlanSummary, PlanSummary>? change = null, bool plan = true)
    {
        Connect(0);
        _change = p => (change ?? (b => b))(Booked(p));
        if (plan) Picked();
        Run(_t, 5, _ => Ground());
        Run(_t += 5, 10, t => Ground(10, true, lon: -25 + t * 1e-5));
        _t += 10;
    }

    /// <summary>Two seconds a step along a true track.</summary>
    private void Fly(double minutes, double track, double fpm = 0, double kt = 420, Func<int, SimSample, SimSample?>? read = null)
    {
        for (var i = 0; i < minutes * 30; i++, _t += 2)
        {
            _lat += kt / 1800 * Math.Cos(track * Math.PI / 180) / 60;
            _lon += kt / 1800 * Math.Sin(track * Math.PI / 180) / 60 / Math.Cos(_lat * Math.PI / 180);
            _feet = Math.Max(1000, _feet + fpm / 30);
            var sample = Air(_feet, _t, _feet - 500) with { Latitude = _lat, Longitude = _lon, GroundSpeedKt = kt, VerticalSpeedFpm = fpm };
            if ((read is null ? sample : read(i, sample)) is { } seen) _session.Handle(new SimSampled(At(_t), seen));
            _session.Tick(At(_t));
            if (Flight(_t).GoingAsk is { } ask) _asked.Add($"{ask.Kind} {ask.Airport}");
        }
    }

    private readonly HashSet<string> _asked = [];
    private GoingAskView? Ask => Flight(_t).GoingAsk;
    private void UpTo(double feet) => Fly((feet - _feet) / 2500, 90, 2500);

    [Fact]
    public void Turned_back_and_coming_down_it_asks_whether_it_goes_back()
    {
        Begin();
        UpTo(35000);
        Fly(5, 90);
        Fly(2, 270, -1500);
        Assert.Null(Ask);
        Fly(2, 270, -1500);
        Assert.Equal((GoingKind.Back, "XEXA", "Example International Airport"), (Ask!.Kind, Ask.Airport, Ask.Name));
        Assert.Equal([GoingPress.Yes, GoingPress.No], Ask.Answers);
        // It tells nothing: no notification, and nothing in the list of what the evening asks.
        Assert.DoesNotContain(Flight(_t).Alerts ?? [], a => a.Title.Contains("XEXA") || a.Body.Contains("XEXA"));
    }

    [Fact]
    public void Turned_back_from_above_the_planned_level_it_is_asked_before_the_descent_is_told()
    {
        Begin(p => p with { Fixes = [p.Fixes[0], new("TOC", -35, -22, 35000, 1200, null), new("TOD", -35, -10, 35000, 6600, null), p.Fixes[^1]] });
        UpTo(39_400);
        for (var i = 0; i < 40 && Ask is null; i++) Fly(0.1, 270, -2000);
        Assert.Equal((GoingKind.Back, "XEXA"), (Ask!.Kind, Ask.Airport));
        Assert.InRange(_feet, 30_500, 34_000);
        Assert.Equal(FlightStage.Climb, _session.Snapshot(At(_t)).Stage.Id);
        while (_feet > 29_500) Fly(0.1, 270, -2000);
        Assert.Equal(FlightStage.Descent, _session.Snapshot(At(_t)).Stage.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Coming_down_to_another_airport_ahead_or_beside_the_way_it_asks_whether_it_goes_there(bool beside)
    {
        Begin();
        UpTo(35000);
        Fly((Middle - _lon) * 49.15 / 7 - (beside ? 0 : 15), 90);
        if (beside) Fly(12, 0);
        Assert.Empty(_asked);
        // About 3 degrees down: 30 NM out it is too low to be asked.
        for (var i = 0; i < 130 && Ask is null; i++) Fly(0.1, beside ? 180 : 90, -2230);
        Assert.Equal(["Elsewhere XEXC"], _asked);
        Assert.InRange(Geo.DistanceNm(_lat, _lon, -35, Middle), beside ? 50 : 45, 60);
        Assert.True(_feet > 10_500);
        Assert.Equal([GoingPress.Yes, GoingPress.Other, GoingPress.No], Ask!.Answers);
        Assert.Equal([new("XEXC", "Middle Field")], Ask.Airports!);
        // Heading for the booked destination again takes it back: beside the way by the turn, on it by the climb.
        if (beside) Fly(4, 90);
        else Fly(2, 90, 3000);
        Assert.Null(Ask);
    }

    private string Offered => string.Join(' ', Ask!.Airports!.Select(a => a.Icao));

    /// <summary>Airports by their miles east and north of XEXC, and asked on the way down towards it.</summary>
    private void AskedAmong(string? alternate, params (string Icao, double East, double North, char Size)[] others)
    {
        _directory = AirportDirectoryTests.Read(Airports.TrimEnd() + string.Concat(others.Select(o => FormattableString.Invariant($"\n{o.Icao}\t\t{o.Icao} Field\tExampleton\tXA\t{-35 + o.North / 60}\t{Middle + o.East / 49.15}\t{o.Size}"))) + "\n");
        _session = New(_store);
        Begin(p => Booked(p) with { Alternate = alternate });
        UpTo(35000);
        Fly((Middle - _lon) * 49.15 / 7 - 15, 90);
        for (var i = 0; i < 130 && Ask is null; i++) Fly(0.1, 90, -2230);
    }

    [Theory]
    [InlineData("straight on", "XEXC XEXE XEXF")]
    [InlineData("to the side", "XEXC XEXE")]
    [InlineData("behind by 90 degrees", "XEXC XEXE")]
    [InlineData("alternate", "XEXH XEXE XEXC")]
    [InlineData("several large", "XEXF XEXE XEXG")]
    [InlineData("where it comes down", "XEXC XEXE")]
    public void The_airport_of_a_plain_diversion_is_among_the_three(string flown, string offered)
    {
        AskedAmong(flown == "alternate" ? "XEXH" : null, flown switch
        {
            "straight on" => [("XEXE", 0, 30, 'L'), ("XEXF", -20, -40, 'L'), ("XEXG", -45, 30, 'L')],
            "to the side" => [("XEXE", -20, 40, 'M')],
            "behind by 90 degrees" => [("XEXE", -52, 30, 'M'), ("XEXF", -75, 20, 'L')],
            "alternate" => [("XEXE", 2, 3, 'L'), ("XEXF", 3, -3, 'M'), ("XEXH", -2, 5, 'S')],
            "several large" => [("XEXE", 0, 4, 'L'), ("XEXF", -4, 0, 'L'), ("XEXG", 4, 2, 'L')],
            // Too near to come down there, and larger.
            _ => [("XEXE", -40, 1, 'L')],
        });
        Assert.Equal(offered, Offered);
        Assert.Equal(flown is not "behind by 90 degrees", Ask!.AllAhead);
    }

    [Fact]
    public void Passing_an_airport_neither_ends_the_question_nor_uses_up_the_second_one_and_the_three_change_slowly()
    {
        AskedAmong(null, ("XEXE", 40, 0, 'M'), ("XEXF", 70, 5, 'M'), ("XEXG", 100, 0, 'M'));
        var (at, was, changed, ended) = (Ask!.At, Offered, new List<double> { _t }, false);
        while (_lon < Middle + 60 / 49.15)
        {
            Fly(0.05, 90);
            ended |= Ask?.At != at;
            if (Ask is null || Offered == was) continue;
            was = Offered;
            changed.Add(_t);
        }
        Assert.Multiple(() => Assert.False(ended), () => Assert.All(changed.Zip(changed.Skip(1)), c => Assert.True(c.Second - c.First >= 30)), () => Assert.True(changed.Count > 2), () => Assert.DoesNotContain("XEXC", was));
        // Only what was offered in this question can be answered with, also by a screen that still shows it.
        Assert.Equal(CommandResult.GoingOver, Press(GoingPress.Yes, "XEXB", at));
        Assert.Equal(CommandResult.GoingOver, Press(GoingPress.Yes, "XEXG", at.AddSeconds(-1)));
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Yes, "XEXC", at));
        Assert.Equal((GoingKind.Elsewhere, "XEXC"), (Going!.Kind, Going.Airport));
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Undo, "XEXC"));
        Assert.True(_store.LoadUnfinished()!.State.Going!.Again);
    }

    [Fact]
    public void Neither_end_of_the_flight_is_ever_offered()
    {
        PlanSummary? plan = null;
        Begin(p => plan = Booked(p));
        TurnWatch way = new();
        for (var i = 0; i < 20; i++) way.Look(Air(20_000, i * 15, 19_500) with { Latitude = -35, Longitude = -17 + i * 0.02 }, At(i * 15));
        Assert.Equal(["XEXC"], way.Ahead(plan!, _ => new[] { "XEXA", "XEXB", "XEXC" }.Select(_directory.Find).Select(a => a! with { Lat = -35, Lon = -16 }), _ => (-35, -16))!);
    }

    [Fact]
    public void After_a_no_the_flight_on_to_its_booked_destination_is_not_asked_again()
    {
        AskedAmong(null, ("XEXE", 40, 0, 'M'), ("XEXF", 260, 0, 'M'), ("XEXG", 370, 5, 'L'));
        Assert.Equal(CommandResult.Ok, Press(GoingPress.No, "XEXC", Ask!.At));
        _asked.Clear();
        while (_lon < Middle + 30 / 49.15) Fly(0.1, 90, -500);
        Fly(270 / 7d, 90);
        while (_feet > 10_500) Fly(0.1, 90, -700);
        Assert.Empty(_asked);
    }

    [Theory]
    [InlineData(25)]
    [InlineData(-25)]
    public void After_a_no_a_turn_to_an_airport_that_was_not_offered_is_asked_once_more(double track)
    {
        AskedAmong(null, ("XEXE", -20, -30, 'M'), ("XEXF", -50 + 70 * Math.Tan(track * Math.PI / 180), 70, 'M'));
        Assert.DoesNotContain("XEXF", Offered);
        Assert.Equal(CommandResult.Ok, Press(GoingPress.No, "XEXC", Ask!.At));
        _asked.Clear();
        Fly(5, track, -500);
        Assert.Equal(["Elsewhere XEXF"], _asked);
        Assert.Equal(CommandResult.Ok, Press(GoingPress.No, "XEXF", Ask!.At));
        _asked.Clear();
        Fly(5, track + 180, -100);
        Assert.Empty(_asked);
    }

    /// <summary>As the version before kept it: its one airport, and nothing of the way.</summary>
    [Fact]
    public void A_question_kept_without_its_airports_goes_on_and_takes_a_yes_for_its_own()
    {
        OnTheProgramsFile();
        AskedAmong(null);
        while (_feet > 13_000) Fly(0.1, 90, -2230);
        var (id, at) = (_session.FlightId!, Ask!.At);
        var kept = _store.LoadUnfinished()!;
        kept.State.Going = System.Text.Json.JsonSerializer.Deserialize<GoingRecord>($$$"""{"Asked":1,"Open":{"Kind":1,"Airport":"XEXC","At":"{{{at:O}}}"}}""");
        _store.Save(new FlightBatch(kept, [], [], []));
        Reopen();
        // The plan is read anew: its booked airport lies to the west, its level is 25,000 ft.
        Connect(_t);
        Fly(0.2, 270);
        if (Flight(_t).Status == FlightStatus.Interrupted) Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        Fly(0.5, 270);
        Assert.Equal((at, "XEXC"), (Ask!.At, Offered));
        Fly(5, 270);
        Assert.Equal(at, Ask?.At);
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Yes, "XEXC", at));
        Assert.Equal("XEXC", Going!.Airport);
    }

    [Fact]
    public void The_airport_the_question_began_with_is_taken_also_where_three_likelier_ones_stand()
    {
        AskedAmong(null, ("XEXE", 0, 3, 'L'), ("XEXF", -4, 2, 'L'), ("XEXG", -2, -3, 'L'), ("XEXH", 4, 0, 'L'));
        Assert.Equal("XEXH", Ask!.Airport);
        Assert.DoesNotContain("XEXH", Offered);
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Yes, "XEXH", Ask.At));
        Assert.Equal("XEXH", Going!.Airport);
    }

    [Fact]
    public void After_a_restart_the_same_airports_are_offered()
    {
        OnTheProgramsFile();
        AskedAmong(null, ("XEXE", 0, 30, 'L'));
        var (id, at, offered) = (_session.FlightId!, Ask!.At, Offered);
        Reopen();
        Connect(_t);
        Fly(0.2, 90);
        if (Flight(_t).Status == FlightStatus.Interrupted) Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        Fly(0.5, 90);
        Assert.Equal((at, offered), (Ask!.At, Offered));
        Assert.Equal(CommandResult.Ok, Press(GoingPress.Yes, "XEXE", at));
        Assert.Equal("XEXE", Going!.Airport);
    }

    private const double Middle = -16;

    /// <summary>XEXC, a medium one, lies straight ahead, and XEXE, a large one, 40 or 5 degrees off.</summary>
    [Theory]
    [InlineData(29, null, "XEXC")]
    [InlineData(29, "XEXE", "XEXC")]
    [InlineData(3, null, "XEXE")]
    [InlineData(3, "XEXC", "XEXC")]
    public void Of_several_ahead_the_direction_comes_before_the_alternate_and_the_size(double offNm, string? alternate, string asked)
    {
        _directory = AirportDirectoryTests.Read(Airports.TrimEnd() + FormattableString.Invariant($"\nXEXE\t\tNorth Field\tExampleton\tXA\t{-35 + offNm / 60}\t{Middle - 0.46}\tL\n"));
        _session = New(_store);
        Begin(p => Booked(p) with { Alternate = alternate });
        UpTo(35000);
        Fly((Middle - _lon) * 49.15 / 7 - 15, 90);
        for (var i = 0; i < 130 && Ask is null; i++) Fly(0.1, 90, -2230);
        Assert.Equal([$"Elsewhere {asked}"], _asked);
        // The large one is too near to come down there now, so it stands second.
        Assert.Equal(["XEXC", "XEXE"], Ask!.Airports!.Select(a => a.Icao));
    }

    /// <summary>Down early, with XEXC ahead on the way, but not so steeply that it would come down there.</summary>
    [Theory]
    [InlineData(200, 60)]
    [InlineData(182, 60)]
    [InlineData(182, 80)]
    [InlineData(165, 60)]
    public void An_early_descent_that_leads_to_the_destination_is_not_asked_about_an_airport_on_the_way(double ftPerNm, double pastNm)
    {
        var to = Middle + pastNm / 49.15;
        Begin(p => Booked(p, to));
        UpTo(35000);
        Fly((to - _lon) * 49.15 / 7 - 34500 / ftPerNm / 7, 90);
        while (_feet > 10_500) Fly(0.1, 90, -ftPerNm * 7);
        Assert.Empty(_asked);
    }

    /// <summary>At 3 degrees to 19,000 ft about 115 NM before the destination, with XEXC about 55 NM ahead.</summary>
    [Fact]
    public void An_early_level_off_on_the_way_down_is_not_asked()
    {
        var to = Middle + 60 / 49.15;
        Begin(p => Booked(p, to));
        UpTo(35000);
        Fly(((to - _lon) * 49.15 - 167) / 7, 90);
        while (_feet > 19_000) Fly(0.1, 90, -2230);
        Assert.InRange((to - _lon) * 49.15, 110, 120);
        Fly(6, 90);
        Assert.Empty(_asked);
    }

    [Fact]
    public void Where_the_descent_can_t_be_worked_out_an_airport_on_the_way_is_asked_about_30_NM_from_it()
    {
        Begin(p => Booked(p) with { Destination = new("XEXB", -35, -7.226) });
        UpTo(35000);
        Fly((Middle - _lon) * 49.15 / 7 - 15, 90);
        for (var i = 0; i < 130 && Ask is null; i++) Fly(0.1, 90, -2230);
        Assert.Equal(["Elsewhere XEXC"], _asked);
        Assert.InRange((Middle - _lon) * 49.15, 27, 30);
    }

    /// <summary>Comes down at 3 degrees to its own destination, so far past XEXC, and has it ahead when it is low enough to be asked.</summary>
    [Theory]
    [InlineData(45, 0)]
    [InlineData(10, 0)]
    [InlineData(10, 45)]
    public void A_normal_arrival_over_another_airport_or_past_it_is_not_asked(double pastNm, double besideNm)
    {
        var to = Middle + pastNm / 49.15;
        Begin(p => Booked(p, to));
        UpTo(35000);
        if (besideNm > 0) Fly(besideNm / 7, 0);
        Fly((to - _lon) * 49.15 / 7 - 15.5, 90);
        var (low, ahead) = (false, 0d);
        for (var i = 0; i < 100; i++)
        {
            Fly(0.1, 90, -2230);
            ahead = (Middle - _lon) * 49.15;
            low |= _feet is < 20_000 and > 10_500 && Geo.DistanceNm(_lat, _lon, -35, Middle) < TurnWatch.NearNm && ahead > besideNm / 2;
        }
        Assert.True(low);
        Assert.Equal(FlightStage.Descent, _session.Snapshot(At(_t)).Stage.Id);
        Assert.Empty(_asked);
    }

    /// <summary>Each of them looks like a turn back for a while, or can't be read.</summary>
    [Theory]
    [InlineData("departure turn")]
    [InlineData("level-off")]
    [InlineData("hold")]
    [InlineData("vectors")]
    [InlineData("step descent")]
    [InlineData("to its own origin")]
    [InlineData("short")]
    [InlineData("no plan")]
    [InlineData("position not read")]
    [InlineData("gaps")]
    [InlineData("slew")]
    [InlineData("jumps")]
    [InlineData("pauses")]
    [InlineData("planned level, level")]
    [InlineData("low")]
    [InlineData("climbs")]
    public void It_is_not_asked(string flown)
    {
        Begin(flown switch
        {
            "to its own origin" => p => p with { Destination = p.Origin },
            "short" => p => Booked(p, -25 + 30 / 49.15),
            _ => null,
        }, flown != "no plan");
        switch (flown)
        {
            case "departure turn":
                Fly(6, 270, 2300);
                Fly(12, 90);
                break;
            case "level-off":
                UpTo(13000);
                Fly(8, 90);
                break;
            case "hold":
                UpTo(14000);
                for (var i = 0; i < 5; i++) { Fly(1.5, 270); Fly(0.5, 0); Fly(1.5, 90); Fly(0.5, 180); }
                break;
            case "vectors":
                UpTo(35000);
                Fly(56, 90);
                Fly(4, 40, -1200);
                Fly(4, 140, -1200);
                break;
            case "step descent":
                UpTo(35000);
                Fly(37, 90);
                Fly(3, 90, -1500);
                Fly(10, 90);
                break;
            case "planned level, level":
                UpTo(35000);
                Fly(8, 270);
                break;
            case "climbs":
                UpTo(12000);
                Fly(8, 270, 1200);
                break;
            case "low":
                UpTo(9000);
                Fly(4, 90);
                Fly(8, 270);
                break;
            case "short":
                Fly(5, 270, 2300);
                Fly(5, 90);
                break;
            default:
                UpTo(30000);
                Fly(4, 90);
                Fly(8, 270, -1000, read: (i, s) => flown switch
                {
                    "position not read" => i % 45 == 0 ? s with { Latitude = null } : s,
                    "gaps" => i % 60 < 26 ? null : s,
                    "slew" => s with { Slew = true },
                    // Put 10 NM ahead each minute.
                    "jumps" => s with { Longitude = s.Longitude - i / 30 * 0.2 },
                    "pauses" => Paused(i, s),
                    _ => s,
                });
                break;
        }
        Assert.Empty(_asked);
        Assert.Null(_store.LoadUnfinished()?.State.Going);

        SimSample Paused(int i, SimSample s)
        {
            if (i % 60 is 0 or 10) _session.Handle(new SimPaused(At(_t), i % 60 == 0 ? 1u : 0));
            return s;
        }
    }

    /// <summary>From the turn it is quiet after a go-around; asked it is hidden as soon as the quiet of the way down begins.</summary>
    [Fact]
    public void In_the_quiet_nothing_is_asked_and_the_question_is_not_shown()
    {
        Begin();
        UpTo(14000);
        Fly(3, 90);
        Fly(6, 270);
        Assert.NotNull(Ask);
        Fly(2, 270, -2500);
        Assert.True(_feet < 10500 && Flight(_t).Status == FlightStatus.Open);
        Assert.Null(Ask);
        Assert.NotNull(_session.OpenGoing);
    }

    [Fact]
    public void In_an_emergency_the_question_is_gone_and_no_new_one_comes()
    {
        Begin();
        UpTo(30000);
        Fly(8, 90);
        Fly(4, 270, -1000);
        Assert.NotNull(Ask);
        Assert.Equal(CommandResult.Ok, _session.Emergency(_session.FlightId!, true, At(_t)));
        Assert.Null(Ask);
        Fly(4, 270);
        Assert.Null(Ask);
    }

    [Fact]
    public void It_goes_when_the_aircraft_flies_on_and_is_not_asked_again()
    {
        Begin();
        UpTo(30000);
        Fly(8, 90);
        Fly(4, 270, -1000);
        Assert.NotNull(Ask);
        Fly(4, 90);
        Assert.Null(Ask);
        Fly(5, 270, -1000);
        Assert.Null(Ask);
    }

    [Fact]
    public void After_a_restart_in_the_air_it_is_the_same_question_and_asked_once()
    {
        OnTheProgramsFile();
        Begin();
        UpTo(30000);
        Fly(8, 90);
        Fly(4, 270, -1000);
        var (ask, id) = (Ask!, _session.FlightId!);
        Reopen();
        Connect(_t);
        Fly(0.2, 270);
        if (Flight(_t).Status == FlightStatus.Interrupted) Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        Fly(0.5, 270);
        Assert.Equal((id, ask with { Answers = [] }), (_session.FlightId, Ask! with { Answers = [] }));
        Fly(4, 90);
        Fly(5, 270, -1000);
        Assert.Null(Ask);
    }

    /// <summary>Flown at about 2,300 ft: the way back is never high enough to be asked about.</summary>
    [Fact]
    public void The_flight_that_came_back_low_is_not_asked()
    {
        Connect(0);
        _change = p => Booked(p);
        Picked();
        var signals = Flown.Fixture("returned-flight.jsonl").Signals().ToList();
        var shift = At(5) - signals[0].At;
        var descends = false;
        foreach (var signal in signals.OfType<SimSampled>())
        {
            _session.Handle(new SimSampled(signal.At + shift, signal.Sample));
            _session.Tick(signal.At + shift);
            var now = _session.Snapshot(signal.At + shift);
            descends |= now.Stage.Id is FlightStage.Descent or FlightStage.Approach;
            Assert.Null(now.Flight?.GoingAsk);
        }
        Assert.True(descends);
    }
}
