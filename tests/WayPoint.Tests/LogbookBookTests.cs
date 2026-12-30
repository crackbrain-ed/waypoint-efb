using WayPoint.Tests.Plugins;
using System.Text.Json.Nodes;
using WayPoint.Core.Insights;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>A real store and a session: which flights count, and that a row says what its debrief says.</summary>
public sealed class LogbookBookTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private static FlightSession Session(IFlightStore store) => new(new FlightRecorder(store), new StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);
    private static void Save(IFlightStore store, string id, int daysEarlier, string source = "real",
        FlightStatus status = FlightStatus.Completed) => DebriefSessionTests.Store(store, id, daysEarlier, source, status);

    private static InsightsView View(FlightSession session)
    {
        session.WorkOutBook();
        var (result, view) = session.Insights(At(3000), TimeZoneInfo.Utc);
        Assert.Equal(CommandResult.Ok, result);
        return view!;
    }

    /// <summary>A plan with only these airports; no position when the latitude is null.</summary>
    private static void Plan(IFlightStore store, string id, string? from, string? to, double? lat = -35, double? lon = -20.965)
    {
        var root = (JsonObject)JsonNode.Parse(Plans.Text("matching.json"))!;
        root["origin"]!["icao_code"] = from;
        root["destination"] = new JsonObject
        {
            ["icao_code"] = to, ["pos_lat"] = lat?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["pos_long"] = lat is null ? null : lon?.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        store.SavePlan(id, new("1", null, At(0), At(0), root.ToJsonString()));
    }

    [Fact]
    public void Only_completed_flights_of_this_source_count()
    {
        using var store = FlightStore.Open(_folder.Db);
        Save(store, "a", 3);
        Save(store, "b", 2);
        Save(store, "incomplete", 1, status: FlightStatus.Incomplete);
        Save(store, "replay", 1, source: "replay");
        var session = Session(store);

        var view = View(session);
        Assert.Equal((2, 0), (view.Flights, view.Unreadable));
        Assert.Equal(["b", "a"], view.Logbook.Select(r => r.Id));
        Assert.Equal("insights 1", view.Method);

        store.Discard("b");
        Assert.Equal(["a"], View(session).Logbook.Select(r => r.Id));
    }

    [Theory]
    [InlineData("alone")]
    [InlineData("unreadable on the type")]
    [InlineData("an earlier flight added later")]
    public void A_row_says_what_its_debrief_says(string name)
    {
        using var store = FlightStore.Open(_folder.Db);
        for (var day = 3; day >= 1; day--) Save(store, "f" + day, day);
        Save(store, "tonight", 0);
        var session = Session(store);
        if (name == "unreadable on the type") Sql("UPDATE stage_changes SET basis = 'nonsense' WHERE flight_id = 'f2'");
        if (name == "an earlier flight added later")
        {
            session.FillBook(10);
            Save(store, "split", 10);
        }

        var view = View(session);
        foreach (var row in view.Logbook)
        {
            var debrief = session.Debrief(row.Id, At(3000)).Debrief!;
            Assert.Equal((debrief.Landing!.State, debrief.Landing.Number), (row.Landing.State, row.Landing.Number));
            Assert.Equal((debrief.Flight!.State, debrief.Flight.Number), (row.Flight.State, row.Flight.Number));
            Assert.Equal((debrief.Metrics["landing.rate"].Value, debrief.Gates[0].Stable, debrief.Gates[1].Stable),
                (row.Rate, row.Stable1000, row.Stable500));
        }
        Assert.Equal(name == "unreadable on the type" ? 1 : 0, view.Unreadable);
        Assert.Equal("scored", view.Logbook[0].Landing.State);
    }

    private static Milestone? Streak(InsightsView view) => view.You.Milestones.SingleOrDefault(m => m.Kind == "bandStreak");

    [Theory]
    [InlineData("f6", 6, 6)]
    [InlineData("f2", 2, 10)]
    [InlineData("f0", 0, 12)]
    public void A_flight_that_cant_be_read_ends_the_run(string unreadable, int now, int longest)
    {
        using var store = FlightStore.Open(_folder.Db);
        for (var day = 12; day >= 0; day--) Save(store, "f" + day, day);
        Assert.Equal((new RunView(13, 13), 13), (View(Session(store)).Home.Run, Streak(View(Session(store)))!.Count));
        Sql($"UPDATE stage_changes SET basis = 'nonsense' WHERE flight_id = '{unreadable}'");

        var view = View(Session(store));

        Assert.Equal((12, 1), (view.Flights, view.Unreadable));
        Assert.Equal(new RunView(now, longest), view.Home.Run);
        Assert.Equal(new NextStreak(10, 10 - now), view.You.Next!.Streak);
        Assert.Equal(now >= 5 ? now : null, Streak(view)?.Count);
    }

    [Fact]
    public void Risk_4_a_book_from_before_is_judged_by_the_g_and_nothing_in_it_is_written_anew()
    {
        using var store = FlightStore.Open(_folder.Db);
        double?[] peaks = [1.05, 1.45, 1.3, 1.6, 1.9, null];
        for (var i = 0; i < peaks.Length; i++)
            DebriefSessionTests.Store(store, "f" + i, 9 - i, type: "XTWN", change: s => s with { PeakG = peaks[i] });
        // As the version before left it: the metrics stored, and a goal of the landing rate.
        Session(store).WorkOutBook();
        store.SaveCoaching("goal", [new("goal", "rate", At(5), null, 100, 250)]);
        string Held() => System.Text.Json.JsonSerializer.Serialize(new { Metrics = peaks.Select((_, i) => store.LoadMetrics("f" + i)), Coaching = store.LoadCoaching() });
        var before = Held();
        Assert.Contains("landing.g", before);

        var session = Session(store);
        var view = View(session);
        PartView Touchdown(string id) => session.Debrief(id, At(3000)).Debrief!.Landing!.Parts.Single(p => p.Id == "touchdown");

        Assert.Equal([25d, 25, 25, 15, 0, 25], peaks.Select((_, i) => Math.Round(Touchdown("f" + i).Points!.Value, 6)));
        // The last one has no G: by its 150 ft/min, as before.
        Assert.Equal(["g"], Touchdown("f5").Missing);
        Assert.All(view.Logbook, r => Assert.Equal(session.Debrief(r.Id, At(3000)).Debrief!.Landing!.Number, r.Landing.Number));
        Assert.Equal(new RunView(0, 3), view.Home.Run);
        Assert.Equal(before, Held());
    }

    [Fact]
    public void Risk_1_the_goals_of_a_book_of_1_0_14_are_the_same_two_and_are_judged_as_before()
    {
        // 8, 7 and 7 flights on three types, and a goal of the landing rate with its own band.
        CoachingRow[] goals = [new("goal", "rate", At(5), null, 150, 250), new("goal", "touchdown", At(6), null, null, null)];
        using (var rig = new Rig(_folder))
        {
            for (var day = 21; day >= 0; day--)
                DebriefSessionTests.Store(rig.Store, "f" + day, day, type: new[] { "XTWN", "XQAD", "XTRI" }[day % 3], change: s => s with { PeakG = day is 1 or 3 ? 1.6 : 1.3 });
            rig.Store.SaveCoaching("goal", goals);
            rig.Query(OldBooks.Back(10));
        }
        using var store = FlightStore.Open(_folder.Db);
        var session = Session(store);

        var coaching = View(session).Coaching;

        Assert.True(coaching.Open);
        Assert.Equal([("rate", true, 150d, 250d), ("touchdown", true, null, null)], coaching.Goals.Select(g => (g.Id, g.Chosen, g.From, g.To)));
        Assert.Equal([[true, true, true, true, true], [true, false, true, false, true]], coaching.Goals.Select(g => g.Last));
        Assert.Equal(goals, store.LoadCoaching());
        // Another second goal leaves the first with its band and its moment.
        var (result, saved) = session.SaveGoals([new("rate", 150, 250), new("descent")], coaching.Version, At(4000), TimeZoneInfo.Utc);
        Assert.Equal((CommandResult.Ok, "rate", "descent"), (result, saved!.Goals[0].Id, saved.Goals[1].Id));
        Assert.Equal([goals[0], new("goal", "descent", At(4000), null, null, null)], store.LoadCoaching());
    }

    [Theory]
    [InlineData(1.9, null)]
    [InlineData(1.3, 6)]
    public void A_firm_landing_by_its_g_ends_the_run_in_the_band_of_a_landing_without_one(double third, int? count)
    {
        using var store = FlightStore.Open(_folder.Db);
        // Not stable at 1,000 ft, so the note is about the landing.
        for (var day = 5; day >= 0; day--)
            DebriefSessionTests.Store(store, "f" + day, day, type: "XTWN", change: s => s with { PeakG = day == 0 ? null : day == 3 ? third : 1.3 });
        Session(store).WorkOutBook();
        var note = Session(store).Debrief("f0", At(3000)).Debrief!.Notes.Single(n => n.Kind == "good");
        Assert.Equal(("inBand", count), (note.Topic, note.Count));
    }

    private void Sql(string sql)
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_folder.Db};Pooling=False");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    [Theory]
    [InlineData("plain", 7, 3)]
    [InlineData("unreadable", 7, 3)]
    [InlineData("done waiting", 6, 2)]
    public void The_book_is_read_in_steps(string name, int flights, int turns)
    {
        using var store = FlightStore.Open(_folder.Db);
        for (var day = flights; day >= 1; day--) Save(store, "f" + day, day);
        if (name == "unreadable") Sql("UPDATE stage_changes SET basis = 'nonsense' WHERE flight_id = 'f2'");
        var counting = new Counting(store);
        var session = Session(counting);
        if (name == "done waiting")
        {
            // A flight completed in this run, not yet done.
            foreach (var signal in Flown.Fixture("example-flight-approach.jsonl").Signals())
            {
                session.Handle(signal);
                if (session.Snapshot(signal.At).Flight is { Status: FlightStatus.Completed }) break;
            }
            counting.Loads = 0;
        }

        var taken = 0;
        bool more;
        do
        {
            var before = counting.Loads;
            (var result, more) = session.FillBook(3);
            Assert.Equal(CommandResult.Ok, result);
            Assert.InRange(counting.Loads - before, 0, 3);
            Assert.True(++taken < 10);
        } while (more);
        Assert.Equal(turns, taken);
    }

    /// <summary>Counts the flights read.</summary>
    private sealed class Counting(IFlightStore inner) : Wrapped(inner)
    {
        public int Loads;
        public override StoredFlight? Load(string id) { Loads++; return base.Load(id); }
    }

    [Theory]
    // The plan's destination against where the recording ends, at -35, -20.965.
    [InlineData(-35.0, -21.0, "XEXD", null)]
    [InlineData(-30.0, -21.0, null, "endedElsewhere")]
    // No position anywhere: the code stands.
    [InlineData(null, null, "XEXD", null)]
    public void An_arrival_the_recording_contradicts_cant_be_told(double? lat, double? lon, string? to, string? reason)
    {
        using var store = FlightStore.Open(_folder.Db);
        Save(store, "a", 0);
        Plan(store, "a", "XEXC", "XEXD", lat, lon);
        var row = View(Session(store)).Logbook.Single();
        Assert.Equal(("XEXC", to, reason), (row.From, row.To, row.ToReason));
    }

    [Fact]
    public void A_diverted_flight_counts_at_the_airport_it_landed_at()
    {
        using var store = FlightStore.Open(_folder.Db);
        Save(store, "a", 1);
        Save(store, "b", 0);
        Plan(store, "a", "XEXC", "XEXE");
        Plan(store, "b", "XEXC", "XEXD", -30, -21);
        var session = Session(store);
        var view = View(session);
        var row = view.Logbook[0];
        Assert.Equal(("b", null, "endedElsewhere", "XEXE", "XEXD"), (row.Id, row.To, row.ToReason, row.LandedAt, row.PlannedTo));
        Assert.Equal((null, null), (view.Logbook[1].LandedAt, view.Logbook[1].PlannedTo));
        Assert.Equal((2, 2), (view.Airports.Airports.Single(a => a.Code == "XEXE").Visits, view.Airports.Airports.Single(a => a.Code == "XEXE").Log.Count));
        Assert.DoesNotContain(view.Airports.Airports, a => a.Code == "XEXD");
        // The plan was for another airport: only the other flight is held against its own.
        Assert.Equal((2, 1), view.Airports.Routes.Select(r => (r.Flights, r.AgainstPlan.Counted)).Single());
        Assert.Equal(("to=XEXE", "route=XEXC-XEXE"), (view.Airports.Airports.Single(a => a.Code == "XEXE").Sets!["visits"], view.Airports.Routes.Single().Sets!["flights"]));
        // Opened, each holds both flights.
        Assert.All(new[] { "to=XEXE", "route=XEXC-XEXE" }, set => Assert.Equal(["b", "a"], session.FlightsOf(FlightSet.Read(set)!, TimeZoneInfo.Utc).View!.Ids));
        Assert.Equal(2, view.You.Airports);
    }

    private void Judged(string id, EndKind kind, string? airport) =>
        Sql($"UPDATE flights SET detector_state = json_set(detector_state, '$.End', json('{System.Text.Json.JsonSerializer.Serialize(new { Kind = (int)kind, Final = true, Airport = airport })}')) WHERE id = '{id}'");

    /// <summary>Each stands within reach of its planned destination, so the place alone would say that it arrived.</summary>
    [Theory]
    [InlineData(EndKind.Arrived, "XEXB", "XEXB", null, null, null)]
    [InlineData(EndKind.NotKnown, null, "XEXB", null, null, null)]
    [InlineData(EndKind.Returned, "XEXC", null, "endedElsewhere", "XEXC", "XEXB")]
    [InlineData(EndKind.Diverted, "XEXE", null, "endedElsewhere", "XEXE", "XEXB")]
    [InlineData(EndKind.AwayFromAirport, null, null, "endedElsewhere", null, "XEXB")]
    public void A_flight_counts_as_it_was_judged_to_end_and_its_landing_stays(EndKind kind, string? airport, string? to, string? reason, string? landedAt, string? plannedTo)
    {
        using var store = FlightStore.Open(_folder.Db);
        Save(store, "old", 1);
        Save(store, "a", 0);
        foreach (var id in new[] { "old", "a" }) Plan(store, id, "XEXC", "XEXB");
        Judged("a", kind, airport);
        var session = Session(store);
        var view = View(session);
        var (row, old) = (view.Logbook[0], view.Logbook[1]);
        Assert.Equal((2, "a", to, reason, landedAt, plannedTo), (view.Flights, row.Id, row.To, row.ToReason, row.LandedAt, row.PlannedTo));
        Assert.Equal(("XEXB", null, null), (old.To, old.ToReason, old.Ended));
        Assert.Equal((old.BlockMinutes, old.Rate, old.Landing, old.G), (row.BlockMinutes, row.Rate, row.Landing, row.G));

        var asPlanned = to is not null;
        Assert.Equal(asPlanned ? null : new EndedView(kind, airport), row.Ended);
        Assert.Equal(asPlanned ? 2 : 1, view.Airports.Routes.Sum(r => r.AgainstPlan.Counted));
        Assert.Equal((to ?? landedAt) == "XEXB" ? 2 : 1, view.Airports.Airports.Single(a => a.Code == "XEXB").Visits);

        var (debrief, before) = (session.Debrief("a", At(3000)).Debrief!, session.Debrief("old", At(3000)).Debrief!);
        Assert.Equal((row.Ended, null), (debrief.Ended, before.Ended));
        Assert.Equal(before.Words!.Landing, debrief.Words!.Landing);
        Assert.Equal((true, asPlanned), (before.Words.AirTime is not null, debrief.Words.AirTime is not null));
        Assert.Equal((true, asPlanned), (before.Plan!.Times.Landing is not null, debrief.Plan!.Times.Landing is not null));
        Assert.Multiple(
            () => Assert.Equal((true, asPlanned), (before.Plan.Times.OnBlocks is not null, debrief.Plan.Times.OnBlocks is not null)),
            () => Assert.All(new[] { "flight.airTimePlan", "flight.airTimeExpected", "flight.topOfClimbPlan", "flight.topOfDescentPlan", "flight.levelPlan", "flight.onBlocksLate" },
                key => Assert.Equal((key, !asPlanned), (key, debrief.Metrics[key].Reason == Reasons.NotAsPlanned))));
        // What is kept is what was measured.
        Assert.Equal(store.LoadMetrics("old").Select(m => (m.Key, m.Value)), store.LoadMetrics("a").Select(m => (m.Key, m.Value)));
    }

    [Fact]
    public void A_flight_without_a_plan_landed_where_it_was_judged_to_end()
    {
        using var store = FlightStore.Open(_folder.Db);
        Save(store, "a", 0);
        Judged("a", EndKind.EndedAt, "XEXE");
        var row = View(Session(store)).Logbook.Single();
        Assert.Equal((null, "noAirport", "XEXE", null), (row.To, row.ToReason, row.LandedAt, row.Ended));
    }

    /// <summary>Beside three that count, one stopped between them and one after them: all that is counted is the same to the letter.</summary>
    [Theory]
    [InlineData(EndKind.StoppedInFlight, null)]
    [InlineData(EndKind.StoppedAfterLanding, "XEXE")]
    public void A_stopped_flight_is_listed_and_counts_in_nothing_but_the_hours(EndKind kind, string? airport)
    {
        using var store = FlightStore.Open(_folder.Db);
        foreach (var day in new[] { 6, 4, 2 }) Save(store, "f" + day, day);
        foreach (var day in new[] { 6, 4, 2 }) Plan(store, "f" + day, "XEXC", "XEXB");
        // What is counted, without the hours and the flights they are of.
        static string Counted(InsightsView v) => System.Text.Json.JsonSerializer.Serialize(new object?[]
        {
            v.Flights, v.Unreadable, v.Through, v.Home, v.You with { BlockMinutes = new(null, 0, 0), LatelyMinutes = 0, ByAircraft = new([], []) },
            v.Types.Select(t => t with { BlockMinutes = new(null, 0, 0), Airframes = [.. t.Airframes.Select(a => a with { BlockMinutes = new(null, 0, 0) })] }),
            v.Airports, v.Evenings, v.Logbook, v.Coaching, v.Answers, v.Marks, v.Last,
            v.Chapters.Years.Select(y => (object)new { y.Year.FirstLandings, y.Year.Longest, y.Year.Across, y.Year.Route, y.Year.Routed, y.Year.Stable, y.Touchdowns, y.NoType }),
        }, Snapshot.Json);
        var before = View(Session(store));

        foreach (var (id, day) in new[] { ("between", 3), ("newest", 0) })
        {
            Save(store, id, day, status: FlightStatus.Incomplete);
            Plan(store, id, "XEXC", "XEXB");
            Judged(id, kind, airport);
        }
        var session = Session(store);
        var view = View(session);
        Assert.Equal(Counted(before), Counted(view));

        Assert.Equal([(0, "newest"), (2, "between")], view.Stopped!.Select(s => (s.At, s.Row.Id)));
        var (row, other) = (view.Stopped![0].Row, view.Logbook[0]);
        Assert.Equal((new EndedView(kind, airport), "none", "none"), (row.Ended, row.Landing.State, row.Flight.State));
        Assert.Equal((other.BlockMinutes, other.Rate, other.G, airport), (row.BlockMinutes, row.Rate, row.G, row.LandedAt));
        Assert.Equal((5, 5, 5), (view.You.BlockMinutes.Of, view.Types.Single().BlockMinutes.Of, view.Types.Single().Airframes.Single().BlockMinutes.Of));
        Assert.Equal(before.You.BlockMinutes.Value!.Value / 3 * 5, view.You.BlockMinutes.Value!.Value, 6);
        Assert.Equal((5, 5), (view.Chapters.Years.Sum(y => y.Year.Flights), view.Chapters.Years.Sum(y => y.Year.AirMinutes.Of)));

        var (debrief, its) = (session.Debrief("newest", At(3000)).Debrief!, session.Debrief("f2", At(3000)).Debrief!);
        Assert.Equal((row.Ended, null, null, 0), (debrief.Ended, debrief.Landing, debrief.Flight, debrief.Notes.Count));
        Assert.Equal(its.Figures.Touchdown!.RateFpm, debrief.Figures.Touchdown!.RateFpm);
        Assert.Equal(CommandResult.Ok, session.OpenFlightPage("newest", TimeZoneInfo.Utc).Result);
    }

    [Fact]
    public void Older_flights_read_as_before_beside_one_that_was_judged()
    {
        using var store = FlightStore.Open(_folder.Db);
        Save(store, "arrived", 5);
        Save(store, "elsewhere", 4);
        Save(store, "incomplete", 3, status: FlightStatus.Incomplete);
        Plan(store, "arrived", "XEXC", "XEXB");
        Plan(store, "elsewhere", "XEXC", "XEXD", -30, -21);
        string Told(FlightSession session) => System.Text.Json.JsonSerializer.Serialize(new object?[]
        {
            View(session).Logbook.Where(r => r.Id != "new"), session.Debrief("arrived", At(3000)).Debrief, session.Debrief("elsewhere", At(3000)).Debrief,
        }, Snapshot.Json);
        var before = Told(Session(store));
        Assert.DoesNotContain("\"ended\"", before);
        Assert.Equal([(null, "endedElsewhere", "XEXD"), ("XEXB", null, null)], View(Session(store)).Logbook.Select(r => (r.To, r.ToReason, r.PlannedTo)));
        Assert.Equal(CommandResult.NotCompleted, Session(store).Debrief("incomplete", At(3000)).Result);

        Save(store, "new", 0);
        Plan(store, "new", "XEXC", "XEXB");
        Judged("new", EndKind.Returned, "XEXC");
        Assert.Equal(before, Told(Session(store)));
        Assert.Equal(["new", "elsewhere", "arrived"], View(Session(store)).Logbook.Select(r => r.Id));
    }

    [Fact]
    public void A_diverted_flight_with_a_typed_destination_counts_where_it_landed()
    {
        using var store = FlightStore.Open(_folder.Db);
        Save(store, "a", 0);
        Sql("UPDATE flights SET scenario='justFly', from_icao='XEXC', to_icao='XEXD', start_pressed_at=started_at WHERE id='a'");
        // No plan ever told where the typed one is: only the airport list does.
        var session = new FlightSession(new FlightRecorder(store), new StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet)
        {
            Directory = AirportDirectoryTests.Read("# example\n# countries\nXA\tExampleland\n# airports\nXEXD\t\tExample Field\tExampleton\tXA\t-30\t-21\tM\nXEXE\t\tExample Field\tExampleton\tXA\t-35\t-20.965\tM\n"),
        };
        var view = View(session);
        var row = view.Logbook.Single();
        Assert.Equal((null, "endedElsewhere", "XEXE"), (row.To, row.ToReason, row.LandedAt));
        Assert.DoesNotContain(view.Airports.Airports, a => a.Code == "XEXD");
    }

    [Fact]
    public void The_typed_airports_count_without_a_plan_and_one_picked_up_in_the_air_has_no_place()
    {
        using var store = FlightStore.Open(_folder.Db);
        Save(store, "a", 1);
        Save(store, "b", 0);
        Sql("UPDATE flights SET scenario='justFly', from_icao='XEXE', to_icao='XEXF', start_pressed_at=started_at WHERE id='a'");
        Sql("DELETE FROM stage_changes WHERE flight_id='b' AND stage='taxiOut'");
        var view = View(Session(store));
        Assert.Equal([(null, null, "noAirport"), ("XEXE", "XEXF", null)], view.Logbook.Select(r => (r.From, r.To, r.ToReason)));
        Assert.Contains(view.Airports.Places, p => p.Code == "XEXE");
    }

    [Theory]
    [InlineData("store-unavailable")]
    [InlineData("store-unreadable")]
    public void A_file_that_cant_give_the_list_fails_the_whole_view(string code)
    {
        using var store = FlightStore.Open(_folder.Db);
        var session = Session(new Refusing(store, code));
        Assert.Equal(CommandResult.StoreUnavailable, session.Insights(At(0), TimeZoneInfo.Utc).Result);
        Assert.Equal(CommandResult.StoreUnavailable, session.FillBook(5).Result);
    }

    private sealed class Refusing(IFlightStore inner, string code) : Wrapped(inner)
    {
        public override IReadOnlyList<EarlierFlight> LoadCompleted(string source) => throw new StoreException(code, "no");
    }
}
