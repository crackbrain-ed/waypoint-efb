using Microsoft.Data.Sqlite;
using System.Text.Json.Nodes;
using System.Text.Json;
using WayPoint.Core.Insights;
using WayPoint.Core.Recording;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class FlightStoreTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private static StoredFlight Flight() => new() { Id = "a", Source = "real", StartedAt = At(0), Status = FlightStatus.Open };

    private static FlightBatch Batch(StoredFlight flight, params long[] seqs) => new(
        flight, seqs.Select(s => new TrackRow(s, At(s), false, 0, Ground())).ToList(),
        [new StageRow(seqs[0], FlightStage.Prepare, null, StageBasis.Inferred, At(0), 0)], []);

    [Fact]
    public void An_unfinished_flight_survives_reopening()
    {
        using (var store = FlightStore.Open(_folder.Db))
        {
            var flight = Flight();
            flight.AircraftTitle = "Example Twinjet";
            flight.State.Segment = 2;
            store.Save(Batch(flight, 0, 1));
        }
        using var again = FlightStore.Open(_folder.Db);
        var loaded = again.LoadUnfinished()!;
        Assert.Equal(("a", "Example Twinjet", 2, 2L), (loaded.Id, loaded.AircraftTitle, loaded.State.Segment, loaded.NextSampleSeq));
        Assert.Equal(FlightStage.Prepare, Assert.Single(loaded.Stages).Stage);
    }

    /// <summary>A finished flight that left the blocks at second 3, standing at <paramref name="lat"/> until then.</summary>
    private static void Departed(FlightStore store, string id, string from, double lat, int ended, string source = "real",
        FlightStatus status = FlightStatus.Completed, string? raw = null, int? made = null)
    {
        var flight = new StoredFlight
        {
            Id = id, Source = source, Status = status, StartedAt = At(0), EndedAt = At(ended),
            Start = new StartInfo("justFly", from, "XEXB", At(0)),
        };
        var samples = Enumerable.Range(0, 6).Select(i => new TrackRow(i, At(i), false, 0, Ground(lat: i <= 3 ? lat : lat + 1))).ToList();
        store.Save(new(flight, samples, [new StageRow(0, FlightStage.TaxiOut, At(3), StageBasis.Observed, At(8), 0)], []));
        if (raw is not null) store.SavePlan(id, new("1", null, At(made ?? 0), At(made ?? 0), raw));
    }

    /// <summary>A plan's document with only these airports; no position when the latitude is null.</summary>
    private static string Document(params (string Node, string Icao, double? Lat)[] airports)
    {
        var root = new JsonObject();
        foreach (var (node, icao, lat) in airports)
            root[node] = new JsonObject { ["icao_code"] = icao, ["pos_lat"] = lat, ["pos_long"] = lat is null ? null : -25d };
        return root.ToJsonString();
    }

    [Fact]
    public void Airports_come_from_plans_only()
    {
        using var store = FlightStore.Open(_folder.Db);
        Departed(store, "a", "XEXC", 10, 1, raw: Plans.Text("matching.json"));
        Departed(store, "broken", "XEXD", 11, 2, raw: "{ nonsense");
        Departed(store, "empty", "XEXE", 12, 3, raw: "{}");
        Departed(store, "none", "XEXF", 13, 4);
        Departed(store, "replay", "XEXG", 14, 5, source: "replay", raw: Document(("origin", "XEXG", 14)));
        Departed(store, "open", "XEXH", 15, 6, status: FlightStatus.Open, raw: Document(("origin", "XEXH", 15)));
        Departed(store, "incomplete", "XEXJ", 17, 8, status: FlightStatus.Incomplete, raw: Document(("origin", "XEXJ", 17), ("destination", "XE1", 18)));

        var p = Plans.Read("matching.json").Plan;
        Assert.Equal([("XEXA", p.Origin.Lat!.Value), ("XEXB", p.Destination.Lat!.Value), ("XEXJ", 17d)],
            store.LoadAirports("real").Select(a => (a.Icao, a.Lat)).OrderBy(a => a.Icao));

        Assert.Equal(["XEXJ"], store.LoadAirports("real", ["broken", "empty", "open", "replay", "incomplete"]).Select(a => a.Icao));
        Assert.Empty(store.LoadAirports("real", []));
    }

    [Theory]
    [InlineData("array", -20d, true)]
    [InlineData("object", -20d, true)]
    [InlineData("array", null, false)]
    [InlineData("emptyArray", -20d, false)]
    public void The_alternate_of_a_plan_is_an_airport_too(string shape, double? lat, bool found)
    {
        using var store = FlightStore.Open(_folder.Db);
        var root = JsonNode.Parse(Plans.Text("matching.json"))!.AsObject();
        var alternate = new JsonObject { ["icao_code"] = "XEXZ", ["pos_lat"] = lat, ["pos_long"] = lat is null ? null : -25d };
        root["alternate"] = shape switch
        {
            "object" => alternate,
            "emptyArray" => new JsonArray(),
            // Only the first one is the plan's alternate.
            _ => new JsonArray(alternate, new JsonObject { ["icao_code"] = "XEXY", ["pos_lat"] = -21d, ["pos_long"] = -25d }),
        };
        Departed(store, "a", "XEXC", 10, 1, raw: root.ToJsonString());

        Assert.Equal(found ? ["XEXZ"] : [], store.LoadAirports("real").Select(a => a.Icao).Except(["XEXA", "XEXB"]));
    }

    [Fact]
    public void The_plan_made_last_counts_and_the_limit_counts_plans_by_when_they_were_made()
    {
        using var store = FlightStore.Open(_folder.Db);
        // The later made plan belongs to the flight that ended earlier.
        Departed(store, "newer-plan", "XEXC", 10, 1, raw: Document(("origin", "XEXA", 20)), made: 100);
        Departed(store, "older-plan", "XEXC", 10, 2, raw: Document(("origin", "XEXA", 21)), made: 50);
        Assert.Equal([20d, 21d], store.LoadAirports("real").Select(a => a.Lat));

        // Fifty plans made after the oldest one, on flights that ended before it did.
        for (var i = 0; i < 49; i++) Departed(store, "f" + i, "XEXC", 10, 3 + i, raw: Document(("origin", "XEXD", 30)), made: 200 + i);
        Departed(store, "oldest-plan", "XEXC", 10, 500, raw: Document(("origin", "XEXE", 40)), made: 10);
        var seen = store.LoadAirports("real");
        Assert.Equal(50, seen.Count);
        Assert.DoesNotContain(seen, a => a.Icao == "XEXE");
        Assert.Contains(seen, a => a.Lat == 20d);
        Assert.DoesNotContain(seen, a => a.Lat == 21d);
    }

    [Theory]
    [InlineData(FlightStatus.Open)]
    [InlineData(FlightStatus.Completed)]
    public void A_flight_file_with_the_old_learning_marks_opens_as_before(FlightStatus status)
    {
        StoredFlight saved;
        using (var store = FlightStore.Open(_folder.Db))
        {
            Departed(store, "a", "XEXC", 10, 1, status: status, raw: Plans.Text("matching.json"));
            saved = store.Load("a")!;
        }
        using (var db = new SqliteConnection($"Data Source={_folder.Db};Pooling=False"))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "UPDATE flights SET detector_state = json_set(coalesce(detector_state, '{}'), '$.FromUnproven', json('true'), '$.FromSuggested', json('true'))";
            Assert.Equal(1, command.ExecuteNonQuery());
        }
        using var again = FlightStore.Open(_folder.Db);
        var loaded = status == FlightStatus.Open ? again.LoadUnfinished()! : Assert.Single(again.LoadNewest("real", 10));
        Assert.Equal(JsonSerializer.Serialize(saved), JsonSerializer.Serialize(loaded));
        if (status == FlightStatus.Completed) Assert.Equal(["XEXA", "XEXB"], again.LoadAirports("real").Select(a => a.Icao).Order());
    }

    [Fact]
    public void LoadNewest_gives_one_sources_finished_flights_newest_first()
    {
        using var store = FlightStore.Open(_folder.Db);
        Departed(store, "old", "XEXA", 1, 1);
        Departed(store, "incomplete", "XEXA", 1, 2, status: FlightStatus.Incomplete);
        Departed(store, "new", "XEXA", 1, 3);
        Departed(store, "replay", "XEXA", 1, 4, source: "replay");
        Departed(store, "open", "XEXA", 1, 5, status: FlightStatus.Open);

        Assert.Equal(["new", "incomplete", "old"], store.LoadNewest("real", 10).Select(f => f.Id));
        Assert.Equal(["new", "incomplete"], store.LoadNewest("real", 2).Select(f => f.Id));
        Assert.Equal(["new", "old"], store.LoadNewest("real", 10, completedOnly: true).Select(f => f.Id));
        Assert.Equal(FlightStage.TaxiOut, Assert.Single(store.LoadNewest("replay", 1)[0].Stages).Stage);
    }

    [Fact]
    public void LoadTrack_returns_what_was_saved()
    {
        using var store = FlightStore.Open(_folder.Db);
        var full = Ground(12, true) with { TouchdownVelocityFps = -2.5, TouchdownPitchDeg = -3.2, TouchdownBankDeg = 1.1, TouchdownLatitude = -35.5, TouchdownLongitude = -25.25, SimTimeUtc = At(9 * 3600), AltimeterHpa = 1013.25, WindFromDeg = 250, WindSpeedKt = 8, FuelKg = 4000.5, HeadingMagneticDeg = 270,
            PeakG = 1.21, FlapsIndex = 3, GearDown = true, SimRate = 1, Slew = false, LocaliserNeedle = -12.5, GlideSlopeNeedle = 30, HasGlideSlope = true };
        var empty = new WayPoint.Core.Sim.SimSample { EnginesRunning = [false, null, true, null] };
        // The aircraft title is the flight's column, not the sample's.
        var rows = new List<TrackRow> { new(1, At(1), false, 0, full), new(0, At(0), true, 2, empty) };
        store.Save(new(Flight(), rows, [], []));

        var loaded = store.LoadTrack("a");

        Assert.Equal([0L, 1L], loaded.Select(r => r.Seq));
        Assert.Equal((At(0), true, 2), (loaded[0].At, loaded[0].Paused, loaded[0].Segment));
        Assert.Equal(empty.EnginesRunning, loaded[0].Sample.EnginesRunning);
        Assert.Equal(full.EnginesRunning, loaded[1].Sample.EnginesRunning);
        Assert.Equal(full with { AircraftTitle = null, EnginesRunning = [], ThrustPct = [] }, loaded[1].Sample with { EnginesRunning = [], ThrustPct = [] });
        Assert.Equal(empty with { EnginesRunning = [], ThrustPct = [] }, loaded[0].Sample with { EnginesRunning = [], ThrustPct = [] });
        Assert.Empty(store.LoadTrack("other"));
        // In parts it is the same, none twice and none left out.
        Assert.Equal([[0L], [1L], []], new[] { long.MinValue, 0, 1 }.Select(after => store.LoadTrack("a", after, 1).Select(r => r.Seq).ToArray()));
    }

    [Fact]
    public void A_damaged_value_in_the_track_is_a_store_error()
    {
        using var store = FlightStore.Open(_folder.Db);
        store.Save(Batch(Flight(), 0));
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_folder.Db};Pooling=False"))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "UPDATE track_samples SET latitude = 'nonsense'";
            command.ExecuteNonQuery();
        }
        Assert.Equal("store-unreadable", Assert.Throws<StoreException>(() => store.LoadTrack("a")).Code);
    }

    [Fact]
    public void A_failed_save_changes_nothing()
    {
        using var store = FlightStore.Open(_folder.Db);
        var flight = Flight();
        store.Save(Batch(flight, 0));
        flight.AircraftTitle = "changed";
        var error = Assert.Throws<StoreException>(() => store.Save(Batch(flight, 1, 1)));
        Assert.Equal("store-unavailable", error.Code);
        var loaded = store.LoadUnfinished()!;
        Assert.Null(loaded.AircraftTitle);
        Assert.Equal(1, loaded.NextSampleSeq);
    }

    private const string Version1 = """
        CREATE TABLE flights (
            id TEXT PRIMARY KEY, status TEXT NOT NULL, source TEXT NOT NULL, aircraft_title TEXT,
            started_at INTEGER NOT NULL, ended_at INTEGER, last_saved_at INTEGER, active INTEGER NOT NULL,
            interrupted_at INTEGER, interruption_cause TEXT, resume_requested_at INTEGER, detector_state TEXT NOT NULL);
        CREATE TABLE track_samples (
            flight_id TEXT NOT NULL REFERENCES flights(id), seq INTEGER NOT NULL, at INTEGER NOT NULL,
            paused INTEGER NOT NULL, segment INTEGER NOT NULL,
            latitude REAL, longitude REAL, altitude_ft REAL, pressure_altitude_ft REAL, height_above_ground_ft REAL,
            indicated_speed_kt REAL, ground_speed_kt REAL, vertical_speed_fpm REAL, heading_magnetic_deg REAL,
            wind_from_deg REAL, wind_speed_kt REAL, fuel_kg REAL,
            on_ground INTEGER, engines_running_mask INTEGER NOT NULL, engines_known_mask INTEGER NOT NULL,
            PRIMARY KEY (flight_id, seq));
        CREATE TABLE stage_changes (
            flight_id TEXT NOT NULL REFERENCES flights(id), seq INTEGER NOT NULL, stage TEXT, at INTEGER,
            basis TEXT NOT NULL, noticed_at INTEGER NOT NULL, segment INTEGER NOT NULL,
            PRIMARY KEY (flight_id, seq));
        CREATE TABLE events (
            flight_id TEXT NOT NULL REFERENCES flights(id), seq INTEGER NOT NULL, at INTEGER NOT NULL,
            kind TEXT NOT NULL, detail TEXT, segment INTEGER NOT NULL,
            PRIMARY KEY (flight_id, seq));
        PRAGMA user_version = 1;
        INSERT INTO flights VALUES ('old','open','real','Example Twinjet',1000,NULL,2000,1,NULL,NULL,NULL,'{}');
        INSERT INTO track_samples VALUES ('old',0,1000,0,0,-35,-25,500,500,0,0,0,0,90,250,8,4000,1,0,3);
        """;

    private static void Sql(string path, string sql)
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static List<string> Read(string path, string sql)
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        List<string> values = [];
        while (reader.Read()) values.Add(Convert.ToString(reader[0], System.Globalization.CultureInfo.InvariantCulture)!);
        return values;
    }

    private static List<string> Columns(string path) =>
        [.. Read(path, "SELECT name FROM pragma_table_info('flights')"), .. Read(path, "SELECT name FROM pragma_table_info('track_samples')"),
            .. Read(path, "SELECT name FROM pragma_table_info('metrics')")];

    [Fact]
    public void A_version_1_file_is_migrated()
    {
        Sql(_folder.Db, Version1);
        using var store = FlightStore.Open(_folder.Db);

        var flight = store.LoadUnfinished()!;
        Assert.Equal(("old", "Example Twinjet", (StartInfo?)null), (flight.Id, flight.AircraftTitle, flight.Start));
        var sample = Assert.Single(store.LoadTrack("old")).Sample;
        Assert.Equal((4000d, (double?)null, (double?)null), (sample.FuelKg, sample.TouchdownVelocityFps, sample.TouchdownPitchDeg));
        Assert.Equal([OldBooks.Newest], Read(_folder.Db, "PRAGMA user_version"));
        Assert.Equal(["0"], Read(_folder.Db, "SELECT count(*) FROM plans"));
    }

    [Fact]
    public void A_failed_migration_leaves_version_1()
    {
        Sql(_folder.Db, Version1);
        // The last column the migration adds is already there, so it fails after the others.
        Sql(_folder.Db, "ALTER TABLE track_samples ADD COLUMN touchdown_bank_deg REAL");
        var columns = Columns(_folder.Db);

        Assert.Equal("store-unavailable", Assert.Throws<StoreException>(() => FlightStore.Open(_folder.Db)).Code);

        Assert.Equal(["1"], Read(_folder.Db, "PRAGMA user_version"));
        Assert.Equal(columns, Columns(_folder.Db));
    }

    [Fact]
    public void Fresh_and_migrated_columns_match()
    {
        using var other = new TempFolder();
        Sql(other.Db, Version1);
        FlightStore.Open(other.Db).Dispose();
        FlightStore.Open(_folder.Db).Dispose();
        Assert.Equal(Columns(_folder.Db), Columns(other.Db));
    }

    private static readonly StartInfo Typed = new("justFly", "XEXA", "XEXB", At(1.5));

    [Fact]
    public void Start_attached_after_a_save_is_stored()
    {
        using (var store = FlightStore.Open(_folder.Db))
        {
            var flight = Flight();
            store.Save(Batch(flight, 0));
            flight.Start = Typed;
            store.Save(new(flight, [], [], []));
        }
        using var again = FlightStore.Open(_folder.Db);
        Assert.Equal(Typed, again.LoadUnfinished()!.Start);
        Assert.Equal(Typed, again.Load("a")!.Start);
    }

    [Fact]
    public void Load_returns_one_flight_with_its_stages()
    {
        using var store = FlightStore.Open(_folder.Db);
        var flight = Flight() with { Status = FlightStatus.Completed, Start = Typed with { To = null } };
        store.Save(Batch(flight, 0));
        var loaded = store.Load("a")!;
        Assert.Equal((FlightStatus.Completed, flight.Start), (loaded.Status, loaded.Start));
        Assert.Equal(FlightStage.Prepare, Assert.Single(loaded.Stages).Stage);
        Assert.Null(store.Load("other"));
    }

    [Fact]
    public void LoadRecent_gives_finished_flights_newest_first()
    {
        using var store = FlightStore.Open(_folder.Db);
        void Save(string id, FlightStatus status, double started, double? ended, params StageRow[] stages) => store.Save(new(
            new StoredFlight { Id = id, Source = "real", Status = status, StartedAt = At(started), EndedAt = ended is { } e ? At(e) : null, AircraftTitle = "t-" + id },
            [], stages, []));
        StageRow Row(long seq, FlightStage? stage, double at) => new(seq, stage, At(at), StageBasis.Observed, At(at), 0);

        Save("oldest", FlightStatus.Completed, 0, 100);
        Save("done", FlightStatus.Completed, 10, 500, Row(0, FlightStage.TaxiIn, 450), Row(1, FlightStage.OnStand, 480));
        Save("tie-later-start", FlightStatus.Incomplete, 20, 500, Row(0, FlightStage.Climb, 30), Row(1, null, 40));
        Save("tie-first", FlightStatus.Completed, 30, 300);
        Save("tie-second", FlightStatus.Completed, 30, 300);
        Save("open", FlightStatus.Open, 900, null);
        Save("interrupted", FlightStatus.Interrupted, 900, null);

        var recent = store.LoadRecent(4);

        Assert.Equal(["tie-later-start", "done", "tie-second", "tie-first"], recent.Select(r => r.Id));
        Assert.Equal((FlightStatus.Incomplete, "t-tie-later-start", At(20), (DateTimeOffset?)null, At(500), FlightStage.Climb),
            (recent[0].Status, recent[0].AircraftTitle, recent[0].StartedAt, recent[0].OnBlocksAt, recent[0].EndedAt!.Value, recent[0].LastStage!.Value));
        Assert.Equal((At(480), FlightStage.OnStand, (StartInfo?)null), (recent[1].OnBlocksAt!.Value, recent[1].LastStage!.Value, recent[1].Start));
    }

    private static readonly PlanRecord Plan = new("900000002", "wp-a", At(5), At(6), "{}");

    [Fact]
    public void A_cancel_deletes_the_flight_and_remembers_its_plans_in_one_transaction()
    {
        using var store = FlightStore.Open(_folder.Db);
        var flight = new StoredFlight { Id = "a", Status = FlightStatus.Open, Source = "real", StartedAt = At(1) };
        store.Save(new FlightBatch(flight, [], [], []));
        store.SavePlan("a", Plan);
        store.Cancel("a", new CancelledFlight(At(10), "wp-a", true, ["900000001"]));
        Assert.Null(store.Load("a"));
        var cancelled = Assert.Single(store.LoadCancelled());
        Assert.Equal((At(10), "wp-a", true), (cancelled.At, cancelled.StaticId, cancelled.Airline));
        Assert.Equal(["900000001", "900000002"], cancelled.RequestIds);
        store.Save(new FlightBatch(flight with { Id = "b" }, [], [], []));
        // A discard that is no cancel remembers nothing.
        store.Discard("b");
        Assert.Single(store.LoadCancelled());
    }

    [Fact]
    public void A_cancel_the_file_refuses_deletes_nothing()
    {
        using var store = FlightStore.Open(_folder.Db);
        store.Save(new FlightBatch(new StoredFlight { Id = "a", Status = FlightStatus.Open, Source = "real", StartedAt = At(1) }, [], [], []));
        Sql(_folder.Db, "DROP TABLE cancelled_flights");
        Assert.Throws<StoreException>(() => store.Cancel("a", new CancelledFlight(At(10), "wp-a", false, [])));
        Assert.NotNull(store.Load("a"));
    }

    [Fact]
    public void A_version_4_file_gains_the_cancelled_flights()
    {
        Sql(_folder.Db, Version1);
        using (FlightStore.Open(_folder.Db)) { }
        Sql(_folder.Db, OldBooks.Back(4));
        using var store = FlightStore.Open(_folder.Db);
        Assert.Equal([OldBooks.Newest], Read(_folder.Db, "PRAGMA user_version"));
        Assert.Empty(store.LoadCancelled());
    }

    [Fact]
    public void A_version_2_file_migrates_keeping_rows()
    {
        Sql(_folder.Db, Version1);
        Sql(_folder.Db, """
            ALTER TABLE flights ADD COLUMN scenario TEXT;
            ALTER TABLE flights ADD COLUMN from_icao TEXT;
            ALTER TABLE flights ADD COLUMN to_icao TEXT;
            ALTER TABLE flights ADD COLUMN start_pressed_at INTEGER;
            ALTER TABLE track_samples ADD COLUMN touchdown_velocity_fps REAL;
            ALTER TABLE track_samples ADD COLUMN touchdown_pitch_deg REAL;
            ALTER TABLE track_samples ADD COLUMN touchdown_bank_deg REAL;
            PRAGMA user_version = 2;
            """);
        using var store = FlightStore.Open(_folder.Db);
        Assert.Equal("old", store.LoadUnfinished()!.Id);
        Assert.Single(store.LoadTrack("old"));
        store.SavePlan("old", Plan);
        Assert.Equal(Plan, store.LoadPlan("old"));
        Assert.Equal([OldBooks.Newest], Read(_folder.Db, "PRAGMA user_version"));
    }

    [Fact]
    public void A_version_3_file_gains_the_network_tables_keeping_the_plan()
    {
        Sql(_folder.Db, Version1);
        using (var store = FlightStore.Open(_folder.Db)) store.SavePlan("old", Plan);
        Sql(_folder.Db, OldBooks.Back(3));

        using var again = FlightStore.Open(_folder.Db);
        Assert.Equal([OldBooks.Newest], Read(_folder.Db, "PRAGMA user_version"));
        Assert.Equal(Plan, again.LoadPlan("old"));
        Assert.Empty(again.LoadNetwork("old").External);
    }

    [Fact]
    public void A_failed_migration_leaves_version_3()
    {
        Sql(_folder.Db, Version1);
        using (FlightStore.Open(_folder.Db)) { }
        // One of the new tables is in the way, so the step fails part way.
        Sql(_folder.Db, OldBooks.Back(3) + "CREATE TABLE asks (in_the_way INTEGER);");

        Assert.Throws<StoreException>(() => FlightStore.Open(_folder.Db));
        Assert.Equal(["3"], Read(_folder.Db, "PRAGMA user_version"));
        Assert.Empty(Read(_folder.Db, "SELECT name FROM sqlite_master WHERE name IN ('external_records', 'checks')"));
    }

    /// <summary>A version 5 file, as it was written.</summary>
    private const string Version5 = """
        CREATE TABLE flights (
            id TEXT PRIMARY KEY, status TEXT NOT NULL, source TEXT NOT NULL, aircraft_title TEXT,
            started_at INTEGER NOT NULL, ended_at INTEGER, last_saved_at INTEGER, active INTEGER NOT NULL,
            interrupted_at INTEGER, interruption_cause TEXT, resume_requested_at INTEGER, detector_state TEXT NOT NULL,
            scenario TEXT, from_icao TEXT, to_icao TEXT, start_pressed_at INTEGER);
        CREATE TABLE track_samples (
            flight_id TEXT NOT NULL REFERENCES flights(id), seq INTEGER NOT NULL, at INTEGER NOT NULL,
            paused INTEGER NOT NULL, segment INTEGER NOT NULL,
            latitude REAL, longitude REAL, altitude_ft REAL, pressure_altitude_ft REAL, height_above_ground_ft REAL,
            indicated_speed_kt REAL, ground_speed_kt REAL, vertical_speed_fpm REAL, heading_magnetic_deg REAL,
            wind_from_deg REAL, wind_speed_kt REAL, fuel_kg REAL,
            on_ground INTEGER, engines_running_mask INTEGER NOT NULL, engines_known_mask INTEGER NOT NULL,
            touchdown_velocity_fps REAL, touchdown_pitch_deg REAL, touchdown_bank_deg REAL,
            PRIMARY KEY (flight_id, seq));
        CREATE TABLE stage_changes (
            flight_id TEXT NOT NULL REFERENCES flights(id), seq INTEGER NOT NULL, stage TEXT, at INTEGER,
            basis TEXT NOT NULL, noticed_at INTEGER NOT NULL, segment INTEGER NOT NULL,
            PRIMARY KEY (flight_id, seq));
        CREATE TABLE events (
            flight_id TEXT NOT NULL REFERENCES flights(id), seq INTEGER NOT NULL, at INTEGER NOT NULL,
            kind TEXT NOT NULL, detail TEXT, segment INTEGER NOT NULL,
            PRIMARY KEY (flight_id, seq));
        CREATE TABLE plans (
            flight_id TEXT PRIMARY KEY REFERENCES flights(id), request_id TEXT NOT NULL, static_id TEXT,
            made_at INTEGER NOT NULL, picked_at INTEGER NOT NULL, raw_json TEXT NOT NULL);
        CREATE TABLE external_records (
            flight_id TEXT NOT NULL REFERENCES flights(id), seq INTEGER NOT NULL, kind TEXT NOT NULL, at INTEGER NOT NULL,
            source TEXT NOT NULL, fetched_at INTEGER NOT NULL, imported INTEGER NOT NULL, detail TEXT NOT NULL,
            PRIMARY KEY (flight_id, seq));
        CREATE TABLE checks (
            flight_id TEXT NOT NULL REFERENCES flights(id), id TEXT NOT NULL, state TEXT NOT NULL, note TEXT NOT NULL,
            compared TEXT, answer TEXT, at INTEGER NOT NULL,
            PRIMARY KEY (flight_id, id));
        CREATE TABLE asks (
            flight_id TEXT NOT NULL REFERENCES flights(id), id TEXT NOT NULL, kind TEXT NOT NULL, raised_at INTEGER NOT NULL,
            closed_at INTEGER, closed_how TEXT, fact TEXT,
            PRIMARY KEY (flight_id, id));
        CREATE TABLE cancelled_flights (
            cancelled_at INTEGER NOT NULL, static_id TEXT NOT NULL, airline INTEGER NOT NULL, request_ids TEXT NOT NULL);
        PRAGMA user_version = 5;
        INSERT INTO flights VALUES ('old','completed','real','Example Twinjet',1000,3000,3000,1,NULL,NULL,NULL,'{}','justFly','XEXA','XEXB',1000);
        INSERT INTO track_samples VALUES ('old',0,1000,0,0,-35,-25,500,500,0,0,0,0,90,250,8,4000,1,0,3,-2,-3,1);
        INSERT INTO plans VALUES ('old','1','wp-a',5,6,'{}');
        INSERT INTO external_records VALUES ('old',0,'vatsimFiling',1,'vatsim',2,0,'{}');
        """;

    private static Metric Told(string key, double value) => new(key, value, "kt", Confidence.Measured, null, "metrics 1", "track");

    [Fact]
    public void A_version_5_file_gains_the_new_columns_and_metrics()
    {
        Sql(_folder.Db, Version5);
        using var store = FlightStore.Open(_folder.Db);

        Assert.Equal([OldBooks.Newest], Read(_folder.Db, "PRAGMA user_version"));
        var sample = Assert.Single(store.LoadTrack("old")).Sample;
        Assert.Equal((4000d, -2d), (sample.FuelKg, sample.TouchdownVelocityFps));
        Assert.Equal((null, null, null, null, null, null, null, null), (sample.PeakG, sample.FlapsIndex, sample.GearDown,
            sample.SimRate, sample.Slew, sample.LocaliserNeedle, sample.GlideSlopeNeedle, sample.HasGlideSlope));
        Assert.Equal("1", store.LoadPlan("old")!.RequestId);
        Assert.Single(store.LoadNetwork("old").External);
        Assert.Empty(store.LoadMetrics("old"));
        store.SaveMetrics("old", [Told("landing.rate", 150)]);
        Assert.Single(store.LoadMetrics("old"));
    }

    [Fact]
    public void A_failed_migration_leaves_version_5()
    {
        Sql(_folder.Db, Version5);
        Sql(_folder.Db, "CREATE TABLE metrics (in_the_way INTEGER)");
        var columns = Columns(_folder.Db);

        Assert.Throws<StoreException>(() => FlightStore.Open(_folder.Db));

        Assert.Equal(["5"], Read(_folder.Db, "PRAGMA user_version"));
        Assert.Equal(columns, Columns(_folder.Db));
    }

    [Fact]
    public void Metrics_are_read_back_replaced_as_a_whole_and_go_with_a_discarded_flight()
    {
        using var store = FlightStore.Open(_folder.Db);
        store.Save(Batch(Flight(), 0));
        Metric[] first = [Told("landing.rate", 150), new("landing.g", null, "g", Confidence.CantTell, "notRecorded", "metrics 1", "track")];
        store.SaveMetrics("a", first);
        Assert.Equal(first, store.LoadMetrics("a"));
        Assert.Equal(["1", "0"], Read(_folder.Db, "SELECT comparable FROM metrics ORDER BY rowid"));

        store.SaveMetrics("a", [Told("landing.pitch", 3)]);
        Assert.Equal("landing.pitch", Assert.Single(store.LoadMetrics("a")).Key);

        store.Discard("a");
        Assert.Empty(store.LoadMetrics("a"));
    }

    [Theory]
    [InlineData(null, Confidence.CantTell, null)]
    [InlineData(1d, Confidence.CantTell, "gap")]
    [InlineData(1d, Confidence.Measured, "gap")]
    [InlineData(null, Confidence.Measured, null)]
    public void A_metric_is_told_or_says_why(double? value, Confidence confidence, string? reason) =>
        Assert.Throws<ArgumentException>(() => new Metric("k", value, null, confidence, reason, "m", "s"));

    [Fact]
    public void Earlier_flights_are_completed_ones_of_the_same_source_newest_first_with_their_type()
    {
        using var store = FlightStore.Open(_folder.Db);
        void Save(string id, int started, string source = "real", FlightStatus status = FlightStatus.Completed,
            string? picked = null, string? value = null, string? raw = null)
        {
            var flight = new StoredFlight { Id = id, Source = source, Status = status, StartedAt = At(started), AircraftTitle = "t-" + id };
            flight.State.Pick = picked is null ? null : new("X-EXMP", picked, null, At(0));
            flight.State.Values = value is null ? null
                : WayPoint.Core.Session.FlightValues.Resolve(null, null, null) with { AircraftType = WayPoint.Core.Session.FlightValue.Of(value, WayPoint.Core.Session.ValueSource.Sim) };
            store.Save(new FlightBatch(flight, [], [], []));
            if (raw is not null) store.SavePlan(id, new("1", null, At(0), At(0), raw));
        }
        Save("value", 1, value: "XTWN", picked: "XPIC");
        Save("picked", 2, picked: "XPIC", raw: """{"aircraft":{"icaocode":"XPLN"}}""");
        Save("planned", 3, raw: """{"aircraft":{"icaocode":"XPLN"}}""");
        Save("broken", 4, raw: "{ nonsense");
        Save("replay", 5, source: "replay");
        Save("incomplete", 6, status: FlightStatus.Incomplete);
        Save("same-start-first", 7);
        Save("this", 7);
        Save("same-start-after", 7);
        Save("later", 8);

        Assert.Equal([("same-start-first", null), ("broken", null), ("planned", "XPLN"), ("picked", "XPIC"), ("value", "XTWN")],
            store.LoadEarlier("this").Select(f => (f.Id, f.Type)));
        Assert.Equal("t-value", store.LoadEarlier("this")[^1].Title);
    }

    [Fact]
    public void A_version_6_file_gains_the_coaching_table()
    {
        using (var store = FlightStore.Open(_folder.Db)) store.Save(Batch(Flight(), 0));
        Sql(_folder.Db, OldBooks.Back(6));

        using var again = FlightStore.Open(_folder.Db);
        Assert.Equal([OldBooks.Newest], Read(_folder.Db, "PRAGMA user_version"));
        Assert.Empty(again.LoadCoaching());
        Assert.NotNull(again.Load("a"));
    }

    [Fact]
    public void Goals_are_replaced_whole_and_mutes_stay()
    {
        CoachingRow stable = new("goal", "stable", At(1), null, null, null), band = new("goal", "rate", At(2), null, 100, 250);
        CoachingRow mute = new("mute", "slowEarlier", At(3), At(900), null, null);
        using (var store = FlightStore.Open(_folder.Db))
        {
            store.SaveCoaching("mute", [mute]);
            store.SaveCoaching("goal", [stable, band]);
            Assert.Equal([mute, stable, band], store.LoadCoaching());
            // Two of one topic break the key: nothing of the save stays.
            Assert.Throws<StoreException>(() => store.SaveCoaching("goal", [band, band]));
            Assert.Equal([mute, stable, band], store.LoadCoaching());
            store.SaveCoaching("goal", [band]);
        }
        using var again = FlightStore.Open(_folder.Db);
        Assert.Equal([mute, band], again.LoadCoaching());
        again.SaveCoaching("goal", []);
        Assert.Equal([mute], again.LoadCoaching());
    }

    [Fact]
    public void Completed_flights_of_a_source_are_listed_oldest_first_with_the_type_the_debrief_counts()
    {
        using var store = FlightStore.Open(_folder.Db);
        void Save(string id, int started, string source = "real", FlightStatus status = FlightStatus.Completed, string? picked = null)
        {
            var flight = new StoredFlight { Id = id, Source = source, Status = status, StartedAt = At(started), AircraftTitle = "t-" + id };
            flight.State.Pick = picked is null ? null : new("X-EXMP", picked, null, At(0));
            store.Save(new FlightBatch(flight, [], [], []));
        }
        Save("late", 8);
        Save("first", 1, picked: "XTWN");
        Save("replay", 2, source: "replay");
        Save("incomplete", 3, status: FlightStatus.Incomplete);
        Save("open", 4, status: FlightStatus.Open);
        Save("same", 8);

        Assert.Equal([("first", "t-first", "XTWN"), ("late", "t-late", null), ("same", "t-same", null)],
            store.LoadCompleted("real").Select(f => (f.Id, f.Title, f.Type)));
        Assert.Equal(store.LoadCompleted("real").Take(1), store.LoadEarlier("late").Reverse().Take(1));
    }

    [Fact]
    public void Track_ends_are_the_first_and_last_positions_of_the_flights_own_segment()
    {
        using var store = FlightStore.Open(_folder.Db);
        TrackRow Row(long seq, double? lat, int segment = 0) =>
            new(seq, At(seq), false, segment, Ground() with { Latitude = lat, Longitude = lat is null ? null : lat + 1 });
        store.Save(new(Flight(), [Row(0, null), Row(1, 10), Row(2, 11), Row(3, 12), Row(4, null), Row(5, 40, segment: 1)], [], []));

        Assert.Equal(new TrackEnds(new(10, 11, At(1)), new(12, 13, At(3))), store.LoadEnds("a"));
        Assert.Equal(new TrackEnds(null, null), store.LoadEnds("none"));
    }

    [Fact]
    public void Network_rows_are_saved_with_their_batch_replaced_by_key_and_go_with_a_discarded_flight()
    {
        using var store = FlightStore.Open(_folder.Db);
        var flight = Flight();
        var filing = new ExternalRecord("vatsimFiling", At(1), "vatsim", At(2), false, "{}");
        var check = new CheckRow("filedPlan", "wait", "Not filed", null, null, At(1));
        var ask = new AskRow("submit", "submitFiling", At(1), null, null, null);
        store.Save(Batch(flight, 0) with { Network = new([filing], [check], [ask]) });

        var later = new NetworkRows(
            [filing with { At = At(3), Detail = "{\"a\":1}" }],
            [check with { State = "ok", Compared = "{}", Answer = "filed" }],
            [ask with { ClosedAt = At(4), ClosedHow = "done", Fact = "filed" }]);
        store.Save(new(flight, [], [], []) { Network = later });

        var saved = store.LoadNetwork("a");
        Assert.Equal(later.External, saved.External);
        Assert.Equal(later.Checks, saved.Checks);
        Assert.Equal(later.Asks, saved.Asks);

        store.Discard("a");
        var gone = store.LoadNetwork("a");
        Assert.Equal((0, 0, 0), (gone.External.Count, gone.Checks.Count, gone.Asks.Count));
    }

    [Fact]
    public void The_plan_is_saved_with_its_batch_all_or_nothing()
    {
        using var store = FlightStore.Open(_folder.Db);
        var flight = Flight();
        store.Save(Batch(flight, 0));
        // The second row repeats a key, so the whole batch is undone, the plan with it.
        Assert.Throws<StoreException>(() => store.Save(new(flight, [], [], [new(0, At(1), EventKind.PlanPicked, "{}", 0), new(0, At(1), EventKind.AskSeen, "{}", 0)]) { Plan = Plan }));
        Assert.Null(store.LoadPlan("a"));
        store.Save(new(flight, [], [], [new(0, At(1), EventKind.PlanPicked, "{}", 0)]) { Plan = Plan });
        Assert.Equal(Plan, store.LoadPlan("a"));
        Assert.Equal(EventKind.PlanPicked, Assert.Single(store.LoadEvents("a")).Kind);
    }

    [Fact]
    public void Discard_takes_the_plan_and_End_leaves_it_with_its_flight()
    {
        using var store = FlightStore.Open(_folder.Db);
        var flight = Flight() with { Status = FlightStatus.Interrupted, InterruptedAt = At(9) };
        store.Save(new(flight, [new(0, At(0), false, 0, Ground())], [], []) { Plan = Plan });
        store.Save(new(flight, [new(1, At(10), false, 1, Ground())], [], []));
        var split = new StoredFlight { Id = "b", Source = "real", StartedAt = At(10), Status = FlightStatus.Open };

        store.EndAsIncomplete("a", [new(split, 1)]);
        Assert.Equal(Plan, store.LoadPlan("a"));
        Assert.Null(store.LoadPlan("b"));

        store.Discard("a");
        Assert.Null(store.LoadPlan("a"));
        Assert.Null(store.Load("a"));
    }

    /// <summary>A version 9 file with a flight in it.</summary>
    private void Version9()
    {
        using (var store = FlightStore.Open(_folder.Db))
        {
            store.Save(Batch(Flight(), 0, 1));
            store.SaveMetrics("a", [Told("landing.rate", 150)]);
        }
        Sql(_folder.Db, OldBooks.Back(9));
    }

    private static ApproachRecord Approach(double speed = 138) => new("approach 1", null, speed, null, "neverMoved",
        [new(1, 320, 140, 700, 4, null), new(0, 0, speed, 150, 4, null)]);

    private static string Json(object? value) => System.Text.Json.JsonSerializer.Serialize(value);

    [Fact]
    public void A_version_9_file_is_copied_then_gains_the_approaches_and_briefings_and_loses_nothing()
    {
        Version9();
        var log = new List<string>();
        using (var store = FlightStore.Open(_folder.Db, log.Add))
        {
            Assert.Equal([OldBooks.Newest], Read(_folder.Db, "PRAGMA user_version"));
            Assert.Equal(2, store.LoadTrack("a").Count);
            Assert.Single(store.LoadMetrics("a"));
            Assert.Null(store.LoadApproach("a"));
            store.SaveApproach("a", Approach());
            store.SaveApproach("a", Approach(140));
            Assert.Equal(Json(Approach(140)), Json(store.LoadApproach("a")));
            var said = new BriefingRecord { Storms = new(At(0), At(60)), Rough = new("ARLIS", At(10), At(20)), Report = new("atis", At(30), "light", false, 22) };
            store.SaveBriefing("a", said);
            Assert.Equal(said, store.LoadBriefing("a"));
            store.Discard("a");
            Assert.Null(store.LoadApproach("a"));
            Assert.Null(store.LoadBriefing("a"));
        }
        Assert.Contains("version-9", Assert.Single(log));
        // The copy is the file as it was: it opens as version 9 with the flight in it.
        var copy = FlightStore.CopyOf(_folder.Db, 9);
        Assert.Equal(["9"], Read(copy, "PRAGMA user_version"));
        Assert.Equal(["2"], Read(copy, "SELECT count(*) FROM track_samples"));
        Assert.False(File.Exists(copy + ".part"));

        // Opened again, an up to date file is not copied again.
        File.Delete(copy);
        FlightStore.Open(_folder.Db, log.Add).Dispose();
        Assert.False(File.Exists(copy));
    }

    [Fact]
    public void Without_a_copy_a_file_older_than_version_9_is_not_changed()
    {
        using (FlightStore.Open(_folder.Db)) { }
        Sql(_folder.Db, "PRAGMA user_version = 8;");
        Directory.CreateDirectory(FlightStore.CopyOf(_folder.Db, 8) + ".part");
        Assert.Equal("store-unavailable", Assert.Throws<StoreException>(() => FlightStore.Open(_folder.Db)).Code);
        Assert.Equal(["8"], Read(_folder.Db, "PRAGMA user_version"));
    }

    [Fact]
    public void Without_a_copy_the_file_stays_at_version_9_and_works()
    {
        Version9();
        // A folder in the copy's place: it can't be written.
        Directory.CreateDirectory(FlightStore.CopyOf(_folder.Db, 9) + ".part");
        var log = new List<string>();
        using (var store = FlightStore.Open(_folder.Db, log.Add))
        {
            Assert.Equal(["9"], Read(_folder.Db, "PRAGMA user_version"));
            Assert.Contains("could not be copied", Assert.Single(log));
            store.SaveApproach("a", Approach());
            Assert.Null(store.LoadApproach("a"));
            store.SaveBriefing("a", new());
            Assert.Null(store.LoadBriefing("a"));
            Assert.Equal(2, store.LoadTrack("a").Count);
            store.Discard("a");
            Assert.Null(store.Load("a"));
        }
        // The next start tries again.
        Directory.Delete(FlightStore.CopyOf(_folder.Db, 9) + ".part");
        FlightStore.Open(_folder.Db).Dispose();
        Assert.Equal([OldBooks.Newest], Read(_folder.Db, "PRAGMA user_version"));
    }

    public static TheoryData<int> Older => [.. Enumerable.Range(1, FlightStore.NewestVersion - 1)];

    /// <summary>The row counts of every table of an older book are held by <see cref="GapsTests"/>.</summary>
    [Theory]
    [MemberData(nameof(Older))]
    public void Risk_2_a_book_of_each_older_version_opens_twice_and_keeps_what_is_new_from_then_on(int version)
    {
        var landed = Batch(Flight() with { Id = "b" }, 0) with { Samples = [new(0, At(0), false, 0, Ground() with { TouchdownLatitude = -35.5, TouchdownLongitude = -25.25, SimTimeUtc = At(9 * 3600), AltimeterHpa = 1002 })] };
        using (var store = FlightStore.Open(_folder.Db)) store.Save(landed with { Flight = Flight() });
        Sql(_folder.Db, OldBooks.Back(version));
        using (var store = FlightStore.Open(_folder.Db)) store.Save(landed);
        using var again = FlightStore.Open(_folder.Db);
        (double?, double?, DateTimeOffset?, double?) New(string id) => Assert.Single(again.LoadTrack(id)).Sample is var s ? (s.TouchdownLatitude, s.TouchdownLongitude, s.SimTimeUtc, s.AltimeterHpa) : default;
        Assert.Equal([version < 14 ? default : (-35.5, -25.25, null, null), (-35.5, -25.25, At(9 * 3600), 1002)], new[] { New("a"), New("b") });
    }

    [Theory]
    [InlineData(13)]
    [InlineData(14)]
    public void Risk_2_a_file_left_at_an_older_version_keeps_its_flights_without_what_is_new(int version)
    {
        using (FlightStore.Open(_folder.Db)) { }
        Sql(_folder.Db, OldBooks.Back(version));
        Directory.CreateDirectory(FlightStore.CopyOf(_folder.Db, version) + ".part");
        using var store = FlightStore.Open(_folder.Db);
        Assert.Equal([$"{version}"], Read(_folder.Db, "PRAGMA user_version"));
        store.Save(Batch(Flight(), 0) with { Samples = [new(0, At(0), false, 0, Ground() with { TouchdownBankDeg = 1, TouchdownLatitude = -35.5, TouchdownLongitude = -25.25, SimTimeUtc = At(0), AltimeterHpa = 1002 })] });
        var sample = Assert.Single(store.LoadTrack("a")).Sample;
        Assert.Equal((1d, version < 14 ? (double?)null : -35.5, null, null), (sample.TouchdownBankDeg, sample.TouchdownLatitude, sample.SimTimeUtc, sample.AltimeterHpa));
    }

    [Fact]
    public void A_step_to_version_10_that_fails_leaves_version_9_which_goes_on_working()
    {
        Version9();
        // The second table is in the way, so the step fails after the first.
        Sql(_folder.Db, "CREATE TABLE briefings (in_the_way INTEGER)");
        var log = new List<string>();
        using var store = FlightStore.Open(_folder.Db, log.Add);
        Assert.Equal(["9"], Read(_folder.Db, "PRAGMA user_version"));
        Assert.Empty(Read(_folder.Db, "SELECT name FROM sqlite_master WHERE name = 'approaches'"));
        Assert.Contains(log, l => l.Contains("could not be brought up to date"));
        Assert.Equal(2, store.LoadTrack("a").Count);
        store.Save(Batch(Flight() with { Id = "b" }, 0, 1));
        Assert.NotNull(store.Load("b"));
    }

    [Fact]
    public void A_damaged_approach_reads_as_none()
    {
        using var store = FlightStore.Open(_folder.Db);
        store.Save(Batch(Flight(), 0));
        store.SaveApproach("a", Approach());
        Sql(_folder.Db, "UPDATE approaches SET body = '{\"Points\":[{\"DistanceNm\":\"<b>\"}]}'");
        Assert.Null(store.LoadApproach("a"));
    }

    [Fact]
    public void Newer_or_broken_file_is_left_alone()
    {
        File.WriteAllText(_folder.Db, new string('x', 4096));
        Assert.Equal("store-unreadable", Assert.Throws<StoreException>(() => FlightStore.Open(_folder.Db)).Code);
        Assert.Equal(new string('x', 4096), File.ReadAllText(_folder.Db));

        File.Delete(_folder.Db);
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_folder.Db};Pooling=False"))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = $"PRAGMA user_version = {FlightStore.NewestVersion + 1}";
            command.ExecuteNonQuery();
        }
        var before = File.ReadAllBytes(_folder.Db);
        Assert.Equal("store-newer", Assert.Throws<StoreException>(() => FlightStore.Open(_folder.Db)).Code);
        Assert.Equal(before, File.ReadAllBytes(_folder.Db));
    }

    private static TwinRecord Twin(string outcome = "found", string source = "fr24", DateTimeOffset? looked = null, bool full = false, int tries = 0) =>
        new(looked ?? At(0), source, outcome, null, "XF972", "XTWN", new DateOnly(2026, 1, 10), null, false, false, full, tries, null);

    [Fact]
    public void A_twin_record_stored_before_the_planned_day_existed_reads_with_none_and_round_trips()
    {
        const string old = """{"LookedAt":"2026-01-10T10:00:00+00:00","Source":"fr24","Outcome":"found","Why":null,"Number":"XF972","Type":"XTWN","Day":"2026-01-10","Route":"XEXA-XEXB","RetryUsed":false,"LiveLooked":false,"FullFetched":false,"FullTries":0,"Comparison":null}""";
        var read = System.Text.Json.JsonSerializer.Deserialize<TwinRecord>(old)!;
        Assert.Null(read.PlannedDay);
        using var store = FlightStore.Open(_folder.Db);
        store.SaveTwin("a", read);
        Assert.Equal(read, store.LoadTwin("a"));
        store.SaveTwin("a", read with { PlannedDay = new DateOnly(2026, 1, 10) });
        Assert.Equal(new DateOnly(2026, 1, 10), store.LoadTwin("a")!.PlannedDay);
    }

    [Fact]
    public void A_version_8_file_opens_up_to_date_with_the_real_world_tables()
    {
        using (FlightStore.Open(_folder.Db)) { }
        Sql(_folder.Db, OldBooks.Back(8));
        using var store = FlightStore.Open(_folder.Db);
        store.SaveReal("a", "fr24", "match", "{}", null, At(0));
        store.SaveTwin("a", Twin());
        store.SaveCall("fr24", "light", 2, At(0));
        store.Hold("fr24", At(5));
        Assert.Equal([OldBooks.Newest], Read(_folder.Db, "PRAGMA user_version"));
        Assert.NotNull(store.LoadReal("a", "match"));
    }

    [Fact]
    public void Real_rows_and_the_twin_survive_a_replace_save_and_go_with_a_cancelled_or_discarded_flight()
    {
        using var store = FlightStore.Open(_folder.Db);
        store.Save(Batch(Flight(), 0, 1));
        store.SaveReal("a", "fr24", "match", "{\"x\":1}", "attr", At(0));
        store.SaveTwin("a", Twin());
        store.Save(Batch(Flight(), 0, 1) with { Replace = true });
        Assert.Equal("{\"x\":1}", store.LoadReal("a", "match")!.Body);
        Assert.Equal("XF972", store.LoadTwin("a")!.Number);

        store.Discard("a");
        Assert.Null(store.LoadReal("a", "match"));
        Assert.Null(store.LoadTwin("a"));

        store.Save(Batch(Flight() with { Id = "b" }, 0, 1));
        store.SaveReal("b", "fr24", "match", "{}", null, At(0));
        store.SaveTwin("b", Twin());
        store.Cancel("b", new(At(9), "wp-b", false, []));
        Assert.Null(store.LoadReal("b", "match"));
        Assert.Null(store.LoadTwin("b"));
    }

    [Fact]
    public void Purge_removes_rows_from_day_30_and_keeps_younger_ones()
    {
        using var store = FlightStore.Open(_folder.Db);
        store.SaveReal("a", "fr24", "match", "{}", null, At(0));
        store.SaveReal("b", "fr24", "match", "{}", null, At(1));
        store.SaveTwin("a", Twin());
        var day30 = At(0).AddDays(30);
        Assert.Equal(0, store.PurgeReal(day30.AddMilliseconds(-1)));
        // The row, and what the twin held.
        Assert.Equal(2, store.PurgeReal(day30));
        Assert.Null(store.LoadReal("a", "match"));
        Assert.NotNull(store.LoadReal("b", "match"));
        Assert.Equal(("found", null), (store.LoadTwin("a")!.Outcome, store.LoadTwin("a")!.Number));
    }

    [Fact]
    public void Credits_between_sums_only_the_provider_and_the_window()
    {
        using var store = FlightStore.Open(_folder.Db);
        store.SaveCall("fr24", "light", 2, At(10));
        store.SaveCall("fr24", "track", 40, At(20));
        store.SaveCall("fr24", "light", 3, At(30));
        store.SaveCall("adsblol", "route", 0, At(20));
        Assert.Equal(42, store.CreditsBetween("fr24", At(10), At(30)));
        Assert.Equal(2, store.CallsBetween("fr24", At(10), At(30)));
        Assert.Equal(1, store.CallsBetween("adsblol", At(0), At(100)));
        Assert.Equal(0, store.CreditsBetween("adsblol", At(0), At(100)));
    }

    [Fact]
    public void A_hold_survives_reopening()
    {
        using (var store = FlightStore.Open(_folder.Db))
        {
            Assert.Null(store.HeldUntil("fr24"));
            store.Hold("fr24", At(60));
        }
        using var again = FlightStore.Open(_folder.Db);
        Assert.Equal(At(60), again.HeldUntil("fr24"));
        again.Unhold("fr24");
        Assert.Null(again.HeldUntil("fr24"));
    }

    [Fact]
    public void Twins_awaiting_full_lists_only_completed_found_fr24_flights_under_two_tries()
    {
        using var store = FlightStore.Open(_folder.Db);
        void Done(string id, TwinRecord twin, FlightStatus status = FlightStatus.Completed)
        {
            store.Save(Batch(Flight() with { Id = id, Status = status }, 0, 1));
            store.SaveTwin(id, twin);
        }
        Done("ok", Twin());
        Done("once", Twin(tries: 1));
        Done("twice", Twin(tries: 2));
        Done("fetched", Twin(full: true));
        Done("route", Twin("route", "adsblol"));
        Done("none", Twin("none"));
        Done("open", Twin(), FlightStatus.Open);
        Done("old", Twin(looked: At(0).AddDays(-40)));
        Assert.Equal(["ok", "once"], store.TwinsAwaitingFull(At(0).AddDays(-30)));
    }

    [Fact]
    public void Twins_awaiting_full_skips_a_body_that_is_json_but_not_a_twin()
    {
        using var store = FlightStore.Open(_folder.Db);
        foreach (var id in new[] { "a", "bad", "c" })
        {
            store.Save(Batch(Flight() with { Id = id, Status = FlightStatus.Completed }, 0, 1));
            store.SaveTwin(id, Twin());
        }
        using (var db = new SqliteConnection($"Data Source={_folder.Db};Pooling=False"))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "UPDATE real_twins SET body = json_set(body, '$.LookedAt', 'not a time') WHERE flight_id = 'bad'";
            Assert.Equal(1, command.ExecuteNonQuery());
        }
        Assert.Equal(["a", "c"], store.TwinsAwaitingFull(At(0).AddDays(-30)));
    }

    private static readonly WayPoint.Core.NetworkClient.AwayRecord Last = new(At(100), "XAMPLE1", "XTWN", null, "4021", new("XEXA", "XEXB", "XEXC", "25000", "XTWN", "XAAAB XAAAC"), false)
        { GoneAt = At(101), BackAt = At(200), EndedAt = At(230) };

    [Fact]
    public void A_flight_file_from_before_the_stretches_opens_without_one_and_keeps_its_last_time_away()
    {
        using (var store = FlightStore.Open(_folder.Db))
        {
            var flight = Flight();
            flight.State.Away = Last;
            flight.State.Aways = [new(At(10), At(20), 0.1, 0.2)];
            store.Save(Batch(flight, 0));
        }
        using (var connection = new SqliteConnection($"Data Source={_folder.Db};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "UPDATE flights SET detector_state = json_remove(detector_state, '$.Aways')";
            Assert.Equal(1, command.ExecuteNonQuery());
        }
        using var again = FlightStore.Open(_folder.Db);
        var state = again.LoadUnfinished()!.State;
        Assert.Empty(state.Aways);
        Assert.Equal(Last, state.Away);
    }

    /// <summary>What a wayPoint without the list reads of the file: everything but the list, as it was.</summary>
    [Fact]
    public void The_stretches_stand_beside_the_last_time_away_and_change_nothing_of_it()
    {
        SavedState with = new() { Away = Last, Aways = [new(At(10), At(20), 0.1, 0.2), new(At(101), null, 0.4, null, true)] };
        var (one, other) = (JsonSerializer.SerializeToNode(with)!.AsObject(), JsonSerializer.SerializeToNode(new SavedState { Away = Last })!.AsObject());
        Assert.True(one.Remove("Aways") && other.Remove("Aways"));
        Assert.True(JsonNode.DeepEquals(one, other));

        using var store = FlightStore.Open(_folder.Db);
        var flight = Flight();
        flight.State = with;
        store.Save(Batch(flight, 0));
        Assert.Equal(with.Aways, store.LoadUnfinished()!.State.Aways);
        Assert.Equal(Last, store.LoadUnfinished()!.State.Away);
    }
}
