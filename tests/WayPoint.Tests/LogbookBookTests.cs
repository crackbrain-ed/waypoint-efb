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
