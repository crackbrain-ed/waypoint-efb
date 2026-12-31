using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WayPoint.Core.Insights;
using WayPoint.Core.Network;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Recording;

public sealed class StoreException(string code, string message, Exception? inner = null) : Exception(message, inner)
{
    public string Code { get; } = code;
}

public interface IFlightStore : IDisposable
{
    StoredFlight? LoadUnfinished();
    /// <summary>Every saved sample of a flight, in seq order.</summary>
    IReadOnlyList<TrackRow> LoadTrack(string id);
    /// <summary>A part of it: the first rows after this seq, up to so many.</summary>
    IReadOnlyList<TrackRow> LoadTrack(string id, long after, int count) => LoadTrack(id).Where(r => r.Seq > after).Take(count).ToList();
    /// <summary>One flight with its stages, or null.</summary>
    StoredFlight? Load(string id);
    /// <summary>Completed and incomplete flights, the latest ended first.</summary>
    IReadOnlyList<RecentFlight> LoadRecent(int count);
    /// <summary>Finished flights of one source with their stages, in the order of <see cref="LoadRecent"/>.</summary>
    IReadOnlyList<StoredFlight> LoadNewest(string source, int count, bool completedOnly = false);
    /// <summary>
    /// Origin, destination and alternate of the newest plans of finished flights of one source, the plan made last first.
    /// With ids, of those flights only.
    /// </summary>
    IReadOnlyList<AirportSeen> LoadAirports(string source, IReadOnlyList<string>? flightIds = null);
    void Save(FlightBatch batch);
    void RequestResume(string id, DateTimeOffset at);
    void Resume(ResumeBatch batch);
    void EndAsIncomplete(string id, IReadOnlyList<SplitFlight> kept);
    void Discard(string id);
    /// <summary>Discards a cancelled flight and remembers its plans, in one transaction.</summary>
    void Cancel(string id, CancelledFlight cancelled);
    /// <summary>The newest 50.</summary>
    IReadOnlyList<CancelledFlight> LoadCancelled();
    void SavePlan(string flightId, PlanRecord plan);
    PlanRecord? LoadPlan(string flightId);
    NetworkRows LoadNetwork(string flightId);
    /// <summary>Every saved event of a flight, in seq order.</summary>
    IReadOnlyList<EventRow> LoadEvents(string id);
    IReadOnlyList<Metric> LoadMetrics(string flightId);
    /// <summary>Replaces all of the flight's metrics, in one transaction.</summary>
    void SaveMetrics(string flightId, IReadOnlyList<Metric> metrics);
    /// <summary>
    /// Completed flights of the same source that started before this one (rowid orders equal starts), newest first.
    /// </summary>
    IReadOnlyList<EarlierFlight> LoadEarlier(string flightId);
    /// <summary>
    /// Every flight of a source that is in the logbook (<see cref="EndJudge.InLogbook"/>), oldest first (rowid orders equal starts), with its
    /// type by the rule of <see cref="LoadEarlier"/>. Cancelled ones are not in the file.
    /// </summary>
    IReadOnlyList<EarlierFlight> LoadCompleted(string source);
    /// <summary>When each flight of a source began that moved and was never recorded to its end, oldest first: at its Start, else at its first sample.</summary>
    IReadOnlyList<DateTimeOffset> LoadCutOff(string source) => LoadNewest(source, int.MaxValue)
        .Where(f => f.Status == FlightStatus.Incomplete && (f.Stages.Any(s => s.Segment == 0 && s.Stage is not (null or Stages.FlightStage.Prepare)) || f.State.Flown.Any(m => m.Segment == 0)))
        .Select(f => f.Start?.At ?? f.StartedAt).Order().ToList();
    /// <summary>The kept landings of a source's completed flights that have both a runway and a place across it.</summary>
    IReadOnlyList<LandingOff> LoadLandings(string source) => LoadCompleted(source).Select(f => (f.Id, Metrics: LoadMetrics(f.Id)))
        .Select(f => (f.Id, End: f.Metrics.FirstOrDefault(m => m.Key == Insights.MetricKeys.LandingRunway), Off: f.Metrics.FirstOrDefault(m => m.Key == Insights.MetricKeys.LandingCentreline)))
        .Where(f => f.End?.Value is not null && f.Off?.Value is not null).Select(f => new LandingOff(f.Id, f.End!.Value!.Value, f.Off!.Value!.Value, (f.End.Method, f.Off.Method))).ToList();
    /// <summary>The first and last recorded position of the flight's own segment.</summary>
    TrackEnds LoadEnds(string id);
    /// <summary>Goals and mutes, in the order they were written.</summary>
    IReadOnlyList<CoachingRow> LoadCoaching();
    /// <summary>Replaces every row of the kind, in one transaction.</summary>
    void SaveCoaching(string kind, IReadOnlyList<CoachingRow> rows);
    /// <summary>
    /// When this book began to keep what a version brought (<see cref="FlightStore.Since1016"/>). Written once, by the step or
    /// with a new book, and never changed. Null in a file that could not take the step.
    /// </summary>
    DateTimeOffset? LoadSince(string topic);
    /// <summary>The sessions brought in from elsewhere, oldest first. They are no flights.</summary>
    IReadOnlyList<ImportedSession> LoadImported(string origin);
    /// <summary>
    /// All or nothing; returns how many were new. One already there keeps its row, and only gains a route where it had none.
    /// </summary>
    /// <param name="source">The network they were read from, by its name.</param>
    int SaveImported(string origin, string source, IReadOnlyList<HistorySession> sessions, DateTimeOffset at);
    /// <summary>Returns how many went.</summary>
    int RemoveImported(string origin);
    /// <summary>Replaces the flight's row of the kind; it is purged once the source's days (<see cref="RealAnswerRules"/>) after <paramref name="receivedAt"/> are over.</summary>
    void SaveReal(string flightId, string provider, string kind, string body, string? attribution, DateTimeOffset receivedAt);
    RealRow? LoadReal(string flightId, string kind);
    /// <summary>
    /// Deletes the raw rows whose time has come, and clears what the twins hold of their source's answers of that age, all
    /// or nothing; returns how many rows and twins. Nothing of them is left in the tables' pages.
    /// </summary>
    int PurgeReal(DateTimeOffset now);
    /// <summary>
    /// Builds the file anew, once in its life: an older wayPoint left dropped answers in the file's free space. It takes a
    /// moment, so never during a flight. True when the file is clean of them, now or since before; false when the disk has
    /// no room for it.
    /// </summary>
    bool RebuildOnce();
    void SaveTwin(string flightId, TwinRecord twin);
    TwinRecord? LoadTwin(string flightId);
    /// <summary>The kept points of a flight's approach, or null: none kept yet, or a file that can't keep them.</summary>
    ApproachRecord? LoadApproach(string flightId);
    /// <summary>Replaces the flight's kept approach. Does nothing on a file that could not take the step to version 10.</summary>
    void SaveApproach(string flightId, ApproachRecord approach);
    /// <summary>What the briefing said of a flight, or null: nothing kept, or a file that can't keep it.</summary>
    BriefingRecord? LoadBriefing(string flightId);
    /// <summary>Replaces what is kept of the briefing. Does nothing on a file that could not take the step to version 10.</summary>
    void SaveBriefing(string flightId, BriefingRecord briefing);
    /// <summary>Completed flights with a found twin looked up since the time, whose full summary is still due.</summary>
    IReadOnlyList<string> TwinsAwaitingFull(DateTimeOffset since);
    void SaveCall(string provider, string call, int credits, DateTimeOffset at);
    int CreditsBetween(string provider, DateTimeOffset from, DateTimeOffset to);
    int CallsBetween(string provider, DateTimeOffset from, DateTimeOffset to);
    DateTimeOffset? HeldUntil(string provider);
    void Hold(string provider, DateTimeOffset until);
    void Unhold(string provider);
}

/// <summary>Every flight in one SQLite file. Times are UTC milliseconds.</summary>
public sealed class FlightStore : IFlightStore
{
    private const int Version = 15;
    /// <summary>The newest format this wayPoint reads.</summary>
    public const int NewestVersion = Version;
    /// <summary>The oldest version this wayPoint works with, when the copy before the step to <see cref="Version"/> can't be made.</summary>
    private const int Works = 9;
    /// <summary>The versions that brought what a file still below them goes without.</summary>
    private const int WithCoaching = 7, WithViews = 10, WithGaps = 11, WithServices = 12, WithAtc = 13, WithPlace = 14, WithSimTime = 15;
    /// <summary>The topic of the row that says from when each time away and each loss of contact was kept.</summary>
    public const string Since1016 = "1.0.16";
    /// <summary>The topic of the row that says when a backup took this file's place: what was pressed before that may be missing in it.</summary>
    public const string FromBackup = "from backup";
    /// <summary>The kind of the rows in coaching that say from when something was kept: no goal and no mute.</summary>
    private const string Since = "since";

    private static readonly string Schema = """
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
            peak_g REAL, flaps_index INTEGER, gear_down INTEGER, sim_rate REAL, slew INTEGER, nav_cdi REAL, nav_gsi REAL,
            nav_has_gs INTEGER, touchdown_latitude REAL, touchdown_longitude REAL, sim_time INTEGER, altimeter_hpa REAL,
            PRIMARY KEY (flight_id, seq));
        CREATE TABLE stage_changes (
            flight_id TEXT NOT NULL REFERENCES flights(id), seq INTEGER NOT NULL, stage TEXT, at INTEGER,
            basis TEXT NOT NULL, noticed_at INTEGER NOT NULL, segment INTEGER NOT NULL,
            PRIMARY KEY (flight_id, seq));
        CREATE TABLE events (
            flight_id TEXT NOT NULL REFERENCES flights(id), seq INTEGER NOT NULL, at INTEGER NOT NULL,
            kind TEXT NOT NULL, detail TEXT, segment INTEGER NOT NULL,
            PRIMARY KEY (flight_id, seq));
        """ + "\n" + PlansTable + "\n" + NetworkTables + "\n" + CancelledTable + "\n" + MetricsTable + "\n" + CoachingTable + "\n" + ImportedTable + "\n" + RealWorldTables + "\n" + ViewTables + "\n" + GapsTable + "\n" + ServicesTable + "\n" + AtcTable + "\n" + MarkClean + "\n" + Reached(Version);

    /// <summary>
    /// Stands in the file's header once nothing dropped can be in its free space: from the start in a new file, after
    /// <see cref="RebuildOnce"/> in an older one. SQLite carries it along into copies.
    /// </summary>
    internal const int Clean = 0x57504546;
    internal static readonly string MarkClean = $"PRAGMA application_id = {Clean};";

    private const string NetworkTables = """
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
        """;

    private const string MetricsTable = """
        CREATE TABLE metrics (
            flight_id TEXT NOT NULL REFERENCES flights(id), key TEXT NOT NULL, value REAL, unit TEXT,
            method TEXT NOT NULL, sources TEXT NOT NULL, confidence TEXT NOT NULL,
            comparable INTEGER NOT NULL, reason TEXT,
            PRIMARY KEY (flight_id, key));
        """;

    private const string CoachingTable = """
        CREATE TABLE coaching (
            kind TEXT NOT NULL, topic TEXT NOT NULL, at INTEGER NOT NULL, until INTEGER, band_from REAL, band_to REAL,
            PRIMARY KEY (kind, topic));
        """;

    private const string ImportedTable = """
        CREATE TABLE imported_sessions (
            origin TEXT NOT NULL, key TEXT NOT NULL, source TEXT NOT NULL, imported_at INTEGER NOT NULL,
            callsign TEXT, started_at INTEGER NOT NULL, ended_at INTEGER NOT NULL, from_icao TEXT, to_icao TEXT,
            PRIMARY KEY (origin, key));
        """;

    private const string RealWorldTables = """
        CREATE TABLE real_world (
            id INTEGER PRIMARY KEY, flight_id TEXT NOT NULL, provider TEXT NOT NULL, kind TEXT NOT NULL, attribution TEXT,
            received_at INTEGER NOT NULL, purge_after INTEGER NOT NULL, body TEXT NOT NULL,
            UNIQUE (flight_id, kind));
        CREATE INDEX real_world_purge ON real_world(purge_after);
        CREATE TABLE real_twins (flight_id TEXT PRIMARY KEY, body TEXT NOT NULL);
        CREATE TABLE real_world_calls (provider TEXT NOT NULL, at INTEGER NOT NULL, call TEXT NOT NULL, credits INTEGER NOT NULL);
        CREATE TABLE real_world_holds (provider TEXT PRIMARY KEY, until INTEGER NOT NULL);
        """;

    /// <summary>The approach's points, and what the briefing said: one row a flight, values only.</summary>
    private const string ViewTables = """
        CREATE TABLE approaches (flight_id TEXT PRIMARY KEY REFERENCES flights(id), body TEXT NOT NULL);
        CREATE TABLE briefings (flight_id TEXT PRIMARY KEY REFERENCES flights(id), body TEXT NOT NULL);
        """;

    /// <summary>Each time away and each loss of contact, and from when on they are kept.</summary>
    private const string GapsTable = $"""
        CREATE TABLE gaps (
            flight_id TEXT NOT NULL REFERENCES flights(id), seq INTEGER NOT NULL, kind TEXT NOT NULL,
            from_at INTEGER NOT NULL, to_at INTEGER, stage TEXT, segment INTEGER NOT NULL,
            PRIMARY KEY (flight_id, seq));
        INSERT INTO coaching VALUES ('{Since}', '{Since1016}', CAST(round((julianday('now') - 2440587.5) * 86400000) AS INTEGER), NULL, NULL, NULL);
        """;

    /// <summary>When the services at the stand and the pushback ran, a row for each run, by the source that said so. A phase names no service.</summary>
    private const string ServicesTable = """
        CREATE TABLE service_times (
            flight_id TEXT NOT NULL REFERENCES flights(id), seq INTEGER NOT NULL, source TEXT NOT NULL, service TEXT,
            run INTEGER NOT NULL, from_at INTEGER, to_at INTEGER, phase TEXT, final INTEGER NOT NULL,
            PRIMARY KEY (flight_id, source, service, run));
        """;

    /// <summary>The ATC online where the aircraft was: positions, never who sat there.</summary>
    private const string AtcTable = """
        CREATE TABLE atc_spans (
            flight_id TEXT NOT NULL REFERENCES flights(id), seq INTEGER NOT NULL, kind TEXT NOT NULL, callsign TEXT, name TEXT,
            at_airport INTEGER NOT NULL, from_at INTEGER NOT NULL, to_at INTEGER,
            PRIMARY KEY (flight_id, seq));
        """;

    private const string CancelledTable = """
        CREATE TABLE cancelled_flights (
            cancelled_at INTEGER NOT NULL, static_id TEXT NOT NULL, airline INTEGER NOT NULL, request_ids TEXT NOT NULL);
        """;

    private const string PlansTable = """
        CREATE TABLE plans (
            flight_id TEXT PRIMARY KEY REFERENCES flights(id), request_id TEXT NOT NULL, static_id TEXT,
            made_at INTEGER NOT NULL, picked_at INTEGER NOT NULL, raw_json TEXT NOT NULL);
        """;

    /// <summary>From version 1. New columns go last, so a migrated file has the columns of a fresh one, in order.</summary>
    private const string FromVersion1 = """
        ALTER TABLE flights ADD COLUMN scenario TEXT;
        ALTER TABLE flights ADD COLUMN from_icao TEXT;
        ALTER TABLE flights ADD COLUMN to_icao TEXT;
        ALTER TABLE flights ADD COLUMN start_pressed_at INTEGER;
        ALTER TABLE track_samples ADD COLUMN touchdown_velocity_fps REAL;
        ALTER TABLE track_samples ADD COLUMN touchdown_pitch_deg REAL;
        ALTER TABLE track_samples ADD COLUMN touchdown_bank_deg REAL;
        """;

    private const string FromVersion5 = """
        ALTER TABLE track_samples ADD COLUMN peak_g REAL;
        ALTER TABLE track_samples ADD COLUMN flaps_index INTEGER;
        ALTER TABLE track_samples ADD COLUMN gear_down INTEGER;
        ALTER TABLE track_samples ADD COLUMN sim_rate REAL;
        ALTER TABLE track_samples ADD COLUMN slew INTEGER;
        ALTER TABLE track_samples ADD COLUMN nav_cdi REAL;
        ALTER TABLE track_samples ADD COLUMN nav_gsi REAL;
        ALTER TABLE track_samples ADD COLUMN nav_has_gs INTEGER;
        """;

    private const string FromVersion13 = """
        ALTER TABLE track_samples ADD COLUMN touchdown_latitude REAL;
        ALTER TABLE track_samples ADD COLUMN touchdown_longitude REAL;
        """;

    private const string FromVersion14 = """
        ALTER TABLE track_samples ADD COLUMN sim_time INTEGER;
        ALTER TABLE track_samples ADD COLUMN altimeter_hpa REAL;
        """;

    /// <summary>One step per version: the first leads to version 2, the last to <see cref="Version"/>. A new one goes below the others.</summary>
    private static readonly string[] Migrations =
    [
        FromVersion1,
        PlansTable,
        NetworkTables,
        CancelledTable,
        FromVersion5 + "\n" + MetricsTable,
        CoachingTable,
        ImportedTable,
        RealWorldTables,
        ViewTables,
        GapsTable,
        ServicesTable,
        AtcTable,
        FromVersion13,
        FromVersion14,
    ];

    /// <summary>Nothing is written into a format from before the table.</summary>
    internal static void MarkFromBackup(string path, DateTimeOffset at)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        db.Open();
        if (VersionOf(db) < WithCoaching) return;
        using var command = db.CreateCommand();
        command.CommandText = $"PRAGMA synchronous=FULL; INSERT OR REPLACE INTO coaching VALUES ('{Since}', '{FromBackup}', {Ms(at)}, NULL, NULL, NULL);";
        command.ExecuteNonQuery();
    }

    private static string Reached(int version) => $"PRAGMA user_version = {version};";

    // plans and the network's three tables are not among these: they have no segment, and stay with their flight.
    private static readonly string[] ChildTables = ["track_samples", "stage_changes", "events"];

    private readonly SqliteConnection _db;

    /// <summary>The version the open file is at: <see cref="Version"/>, or one from <see cref="Works"/> up when it could not take the last steps.</summary>
    private int _at;

    private readonly RealAnswerRules _rules;

    private FlightStore(SqliteConnection db, RealAnswerRules rules) => (_db, _rules) = (db, rules);

    internal static int VersionOf(SqliteConnection db)
    {
        using var command = db.CreateCommand();
        command.CommandText = "PRAGMA user_version";
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    /// <summary>The copy made before the first step from <paramref name="version"/>, beside the flight file.</summary>
    public static string CopyOf(string path, int version) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,
        $"{Path.GetFileNameWithoutExtension(path)}.version-{version}{Path.GetExtension(path)}");

    /// <summary>
    /// Creates or opens the file. A file that can't be used is left as it is. An older one is copied before it is brought
    /// up to date; without a copy it stays at a version that works, and is tried again at the next start.
    /// </summary>
    /// <param name="copyFirst">False for a file just made from a backup: that backup is the copy.</param>
    /// <param name="rules">How long the answers about real flights are kept; without them the strictest rule counts for every source.</param>
    public static FlightStore Open(string path, Action<string>? log = null, bool copyFirst = true, RealAnswerRules? rules = null)
    {
        // Not while a backup takes the file's place: what this finds, undoes and creates must stay true until the file is open.
        lock (StoreBackup.Swapping) return OpenHeld(path, log, copyFirst, rules ?? RealAnswerRules.None);
    }

    private static FlightStore OpenHeld(string path, Action<string>? log, bool copyFirst, RealAnswerRules rules)
    {
        SqliteConnection? db = null;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            StoreBackup.UndoCutOff(path);
            var beside = StoreBackup.DamagedBeside(path);
            // A backup is offered then. Without one, a new file is started as ever.
            if (beside is not null)
            {
                if (new StoreBackup(path, TimeProvider.System).NewestGood(out var unsure) is not null)
                    throw new StoreException("store-unreadable", "The flight file is missing, and there is a backup of it.");
                if (unsure is not null) throw new StoreException("backups-unavailable", $"The flight file is missing, and its backups can't be read ({unsure}).");
            }
            db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false, DefaultTimeout = 2 }.ToString());
            db.Open();
            var store = new FlightStore(db, rules) { StartedBeside = beside };
            var version = VersionOf(db);
            if (version > Version) throw new StoreException("store-newer", "The flight file was written by a newer wayPoint.");
            if (version == 0 && Convert.ToInt64(store.Scalar("SELECT count(*) FROM sqlite_master"), CultureInfo.InvariantCulture) != 0)
                throw new StoreException("store-unreadable", "The file is not a wayPoint flight file.");
            store.Run("PRAGMA journal_mode=DELETE; PRAGMA synchronous=FULL; PRAGMA foreign_keys=ON; PRAGMA secure_delete=ON;");
            void BringTo(int to)
            {
                if (version < to)
                    store.InTransaction(tx =>
                    {
                        if (version == 0) store.Run(Schema, tx);
                        else for (var v = version; v < to; v++) store.Run(Migrations[v - 1] + "\n" + Reached(v + 1), tx);
                    });
                store._at = Math.Max(version, to);
            }
            if (version is 0 or Version) BringTo(Version);
            else if (copyFirst && !store.Copied(CopyOf(path, version), log))
            {
                // Nothing is changed without a copy, so an older file waits for one.
                if (version < Works) throw new StoreException("store-unavailable", "The flight file could not be copied before it is brought up to date.");
                BringTo(Works);
            }
            else
                try { BringTo(Version); }
                // The transaction left the file as it was; a locked one throws, and is tried again.
                catch (SqliteException e) when (e.SqliteErrorCode is not (5 or 6))
                {
                    log?.Invoke($"The flight file could not be brought up to date, so it stays without what this wayPoint adds: {e.Message}");
                    BringTo(Works);
                }
            return store;
        }
        catch (StoreException) { db?.Dispose(); throw; }
        catch (SqliteException e)
        {
            db?.Dispose();
            // 11 = corrupt, 26 = not a database.
            throw new StoreException(e.SqliteErrorCode is 11 or 26 ? "store-unreadable" : "store-unavailable", e.Message, e);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            db?.Dispose();
            throw new StoreException("store-unavailable", e.Message, e);
        }
    }

    /// <summary>The name of the damaged file that stood beside when this one was started new; else null.</summary>
    public string? StartedBeside { get; private init; }

    /// <summary>
    /// The copy before a format upgrade. It is never removed, so like a backup it holds none of the sources' answers: an
    /// older wayPoint opens it without them. False when it can't be made, a full disk say. A locked file throws: it is tried again.
    /// </summary>
    private bool Copied(string copy, Action<string>? log)
    {
        try
        {
            StoreCopy.Make(_db, copy, overwrite: true, withoutRaw: _rules);
            log?.Invoke($"The flight file was copied to {Path.GetFileName(copy)} before it is brought up to date.");
            return true;
        }
        // 5 = busy, 6 = locked.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException || e is SqliteException { SqliteErrorCode: not (5 or 6) })
        {
            log?.Invoke($"The flight file could not be copied, so it stays as it is, without what the newer version keeps: {e.Message}");
            return false;
        }
    }

    public StoredFlight? LoadUnfinished() => Flights(() =>
        ReadFlights("WHERE status IN ('open','interrupted') ORDER BY started_at DESC LIMIT 1").SingleOrDefault());

    public StoredFlight? Load(string id) => Flights(() => ReadFlights("WHERE id = $id", ("$id", id)).SingleOrDefault());

    private const string Finished = "status IN ('completed','incomplete')";
    /// <summary>The incomplete flights that <see cref="EndJudge.InLogbook"/> has. CASE, as one broken document would lose the list.</summary>
    private static readonly string WasStopped = $"COALESCE(CASE WHEN f.status = 'incomplete' AND json_valid(f.detector_state) THEN json_extract(f.detector_state, '$.End.Kind') END, -1) IN ({(int)EndKind.StoppedInFlight},{(int)EndKind.StoppedAfterLanding})";
    /// <summary>As <see cref="EndJudge.Told"/> has it, so also one that the pilot corrected.</summary>
    private static readonly string ToldStopped = $"COALESCE(CASE WHEN json_valid(f.detector_state) THEN json_extract(f.detector_state, '$.Corrected.Kind') END IN ({(int)EndKind.StoppedInFlight},{(int)EndKind.StoppedAfterLanding}), {WasStopped})";
    private static readonly string InLogbook = $"(f.status = 'completed' OR {WasStopped})";
    private const string Newest = "ORDER BY ended_at DESC, started_at DESC, rowid DESC LIMIT $count";
    /// <summary>How many of the newest plans give airports.</summary>
    private const int AirportPlans = 50;

    public IReadOnlyList<StoredFlight> LoadNewest(string source, int count, bool completedOnly = false) => Flights<IReadOnlyList<StoredFlight>>(() =>
        ReadFlights($"WHERE source = $source AND {(completedOnly ? "status = 'completed'" : Finished)} {Newest}", ("$source", source), ("$count", count)));

    public IReadOnlyList<AirportSeen> LoadAirports(string source, IReadOnlyList<string>? flightIds = null) => Flights<IReadOnlyList<AirportSeen>>(() =>
    {
        List<AirportSeen> seen = [];
        if (flightIds is { Count: 0 }) return seen;
        var only = flightIds is null ? "" : $" AND id IN ({string.Join(",", flightIds.Select((_, i) => "$id" + i))})";
        var parameters = new List<(string, object?)> { ("$source", source), ("$count", AirportPlans) };
        parameters.AddRange((flightIds ?? []).Select((id, i) => ("$id" + i, (object?)id)));

        // The document is large: SQLite cuts the nodes out. CASE, as a plain AND promises no order and one broken
        // plan would lose them all.
        using var command = Command($"""
            SELECT CASE WHEN json_valid(p.raw_json) THEN json_extract(p.raw_json, '$.origin') END,
                   CASE WHEN json_valid(p.raw_json) THEN json_extract(p.raw_json, '$.destination') END,
                   CASE WHEN json_valid(p.raw_json) THEN json_extract(p.raw_json, '$.alternate') END,
                   p.made_at
            FROM flights JOIN plans p ON p.flight_id = flights.id
            WHERE source = $source AND {Finished}{only}
            ORDER BY p.made_at DESC, p.picked_at DESC, p.rowid DESC LIMIT $count
            """, null, [.. parameters]);
        using var row = command.ExecuteReader();
        while (row.Read())
        {
            var made = DateTimeOffset.FromUnixTimeMilliseconds((long)row[3]);
            for (var i = 0; i < 3; i++)
                if (SavedAirport.Read(row[i] as string) is { Lat: { } lat, Lon: { } lon } airport
                    && Aircraft.KnownAirports.IsCode(airport.Icao))
                    seen.Add(new(airport.Icao, lat, lon, made, airport.Name));
        }
        return seen;
    });

    public IReadOnlyList<RecentFlight> LoadRecent(int count) => Flights(() =>
        ReadFlights($"WHERE {Finished} {Newest}", ("$count", count))
            .Select(f => new RecentFlight(f.Id, f.Status, f.Start, f.AircraftTitle, f.StartedAt,
                FlightFigures.Times(f.Stages).OnBlocks, f.EndedAt, f.Stages.LastOrDefault(s => s.Stage is not null)?.Stage, EndJudge.Told(f)))
            .ToList());

    // A value the schema allows but wayPoint never writes: the row is damaged.
    private static T Flights<T>(Func<T> read) => Guard(() =>
    {
        try { return read(); }
        catch (Exception e) when (e is ArgumentException or InvalidCastException or InvalidOperationException or OverflowException or JsonException)
        {
            throw new StoreException("store-unreadable", e.Message, e);
        }
    });

    public IReadOnlyList<TrackRow> LoadTrack(string id) => LoadTrack(id, long.MinValue, -1);

    public IReadOnlyList<TrackRow> LoadTrack(string id, long after, int count) => Guard(() =>
    {
        try { return ReadTrack(id, after, count); }
        catch (Exception e) when (e is ArgumentException or InvalidCastException or InvalidOperationException or OverflowException)
        {
            throw new StoreException("store-unreadable", e.Message, e);
        }
    });

    /// <param name="count">-1 for all of them.</param>
    private List<TrackRow> ReadTrack(string id, long after = long.MinValue, int count = -1)
    {
        List<TrackRow> rows = [];
        using var command = Command("SELECT * FROM track_samples WHERE flight_id = $id AND seq > $after ORDER BY seq LIMIT $count", null,
            ("$id", id), ("$after", after), ("$count", count));
        using var reader = command.ExecuteReader();
        // Thousands of rows of thirty columns: a column's place is looked up once, and each row is fetched once.
        Dictionary<string, int> places = [];
        for (var i = 0; i < reader.FieldCount; i++) places[reader.GetName(i)] = i;
        var values = new object[reader.FieldCount];
        object Value(string c) => places.TryGetValue(c, out var at) ? values[at] : reader[c];
        while (reader.Read())
        {
            reader.GetValues(values);
            double? Number(string c) => Value(c) is DBNull ? null : (double)Value(c);
            bool? Flag(string c) => Value(c) is DBNull ? null : (long)Value(c) != 0;
            var (running, known) = ((long)Value("engines_running_mask"), (long)Value("engines_known_mask"));
            var sample = new SimSample
            {
                Latitude = Number("latitude"), Longitude = Number("longitude"), AltitudeFt = Number("altitude_ft"),
                PressureAltitudeFt = Number("pressure_altitude_ft"), HeightAboveGroundFt = Number("height_above_ground_ft"),
                IndicatedSpeedKt = Number("indicated_speed_kt"), GroundSpeedKt = Number("ground_speed_kt"),
                VerticalSpeedFpm = Number("vertical_speed_fpm"), HeadingMagneticDeg = Number("heading_magnetic_deg"),
                WindFromDeg = Number("wind_from_deg"), WindSpeedKt = Number("wind_speed_kt"), FuelKg = Number("fuel_kg"),
                OnGround = Value("on_ground") is DBNull ? null : (long)Value("on_ground") != 0,
                TouchdownVelocityFps = Number("touchdown_velocity_fps"), TouchdownPitchDeg = Number("touchdown_pitch_deg"),
                TouchdownBankDeg = Number("touchdown_bank_deg"),
                TouchdownLatitude = _at < WithPlace ? null : Number("touchdown_latitude"), TouchdownLongitude = _at < WithPlace ? null : Number("touchdown_longitude"),
                SimTimeUtc = _at < WithSimTime || Value("sim_time") is DBNull ? null : DateTimeOffset.FromUnixTimeMilliseconds((long)Value("sim_time")),
                AltimeterHpa = _at < WithSimTime ? null : Number("altimeter_hpa"),
                PeakG = Number("peak_g"), FlapsIndex = Value("flaps_index") is DBNull ? null : (int)(long)Value("flaps_index"),
                GearDown = Flag("gear_down"), SimRate = Number("sim_rate"), Slew = Flag("slew"),
                LocaliserNeedle = Number("nav_cdi"), GlideSlopeNeedle = Number("nav_gsi"), HasGlideSlope = Flag("nav_has_gs"),
                EnginesRunning = Enumerable.Range(0, 4)
                    .Select(i => (known & (1 << i)) == 0 ? (bool?)null : (running & (1 << i)) != 0).ToArray(),
            };
            rows.Add(new((long)Value("seq"), DateTimeOffset.FromUnixTimeMilliseconds((long)Value("at")),
                (long)Value("paused") != 0, (int)(long)Value("segment"), sample));
        }
        return rows;
    }

    private List<StoredFlight> ReadFlights(string where, params (string, object?)[] parameters)
    {
        List<StoredFlight> flights = [];
        List<string> withGaps = [], withServices = [], withAtc = [];
        // Many flights have no gaps, no services and no ATC, so asking each for them would only cost time.
        var has = _at < WithGaps ? "0" : "EXISTS (SELECT 1 FROM gaps WHERE flight_id = flights.id)";
        var served = _at < WithServices ? "0" : "EXISTS (SELECT 1 FROM service_times WHERE flight_id = flights.id)";
        var guided = _at < WithAtc ? "0" : "EXISTS (SELECT 1 FROM atc_spans WHERE flight_id = flights.id)";
        using (var command = Command($"SELECT *, {has} AS has_gaps, {served} AS has_services, {guided} AS has_atc FROM flights {where}", null, parameters))
        using (var row = command.ExecuteReader())
        {
            while (row.Read())
            {
                DateTimeOffset? Time(string c) => row[c] is long ms ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;
                var state = JsonSerializer.Deserialize<SavedState>((string)row["detector_state"])!;
                if ((long)row["has_gaps"] != 0) withGaps.Add((string)row["id"]);
                if ((long)row["has_services"] != 0) withServices.Add((string)row["id"]);
                if ((long)row["has_atc"] != 0) withAtc.Add((string)row["id"]);
                flights.Add(new StoredFlight
                {
                    Id = (string)row["id"],
                    Status = Enum.Parse<FlightStatus>((string)row["status"], true),
                    Source = (string)row["source"],
                    AircraftTitle = row["aircraft_title"] as string,
                    StartedAt = Time("started_at")!.Value,
                    EndedAt = Time("ended_at"),
                    LastSavedAt = Time("last_saved_at"),
                    Active = (long)row["active"] != 0,
                    InterruptedAt = Time("interrupted_at"),
                    InterruptionCause = row["interruption_cause"] is string c ? Enum.Parse<InterruptionCause>(c, true) : null,
                    ResumeRequestedAt = Time("resume_requested_at"),
                    State = state,
                    Start = row["start_pressed_at"] is DBNull ? null : new(
                        (string)row["scenario"], (string)row["from_icao"], row["to_icao"] as string, Time("start_pressed_at")!.Value) { Plugins = state.Plugins },
                });
            }
        }
        foreach (var flight in flights) ReadRows(flight);
        if (withGaps.Count > 0) ReadGaps(flights, withGaps);
        if (withServices.Count > 0) ReadServices(flights, withServices);
        if (withAtc.Count > 0) ReadAtc(flights, withAtc);
        return flights;
    }

    private void ReadRows(StoredFlight flight)
    {
        using (var command = Command("SELECT * FROM stage_changes WHERE flight_id = $id ORDER BY seq", null, ("$id", flight.Id)))
        using (var row = command.ExecuteReader())
        {
            while (row.Read())
            {
                flight.Stages.Add(new StageRow(
                    (long)row["seq"],
                    row["stage"] is string s ? Enum.Parse<FlightStage>(s, true) : null,
                    row["at"] is long at ? DateTimeOffset.FromUnixTimeMilliseconds(at) : null,
                    Enum.Parse<StageBasis>((string)row["basis"], true),
                    DateTimeOffset.FromUnixTimeMilliseconds((long)row["noticed_at"]),
                    (int)(long)row["segment"]));
            }
        }
        long Next(string table) => Convert.ToInt64(
            Scalar($"SELECT coalesce(max(seq) + 1, 0) FROM {table} WHERE flight_id = $id", ("$id", flight.Id)), CultureInfo.InvariantCulture);
        flight.NextSampleSeq = Next("track_samples");
        flight.NextStageSeq = Next("stage_changes");
        flight.NextEventSeq = Next("events");
    }

    /// <summary>In one question for all of <paramref name="ids"/>. A damaged row is left out: it never costs the flight.</summary>
    private void ReadGaps(IReadOnlyList<StoredFlight> flights, IReadOnlyList<string> ids)
    {
        var gaps = ids.ToDictionary(id => id, _ => new List<GapRow>());
        using var command = Command("SELECT * FROM gaps WHERE flight_id IN (SELECT value FROM json_each($ids)) ORDER BY flight_id, seq", null,
            ("$ids", JsonSerializer.Serialize(ids)));
        using var row = command.ExecuteReader();
        while (row.Read())
            if (OldNames.Read<GapKind>(row["kind"] as string) is { } kind && row["from_at"] is long from && row["segment"] is long segment)
                gaps[(string)row["flight_id"]].Add(new(kind, DateTimeOffset.FromUnixTimeMilliseconds(from),
                    row["to_at"] is long to ? DateTimeOffset.FromUnixTimeMilliseconds(to) : null, OldNames.Read<FlightStage>(row["stage"] as string), (int)segment));
        foreach (var flight in flights)
            if (gaps.TryGetValue(flight.Id, out var own)) flight.Gaps = own;
    }

    private void WriteGaps(string id, IReadOnlyList<GapRow> gaps, SqliteTransaction tx)
    {
        if (_at < WithGaps) return;
        Run("DELETE FROM gaps WHERE flight_id = $id", tx, ("$id", id));
        for (var i = 0; i < gaps.Count; i++)
            Insert(tx, "gaps", id, i, Text(gaps[i].Kind), Ms(gaps[i].From), Ms(gaps[i].To), Text(gaps[i].Stage), gaps[i].Segment);
    }

    /// <summary>In one question, as <see cref="ReadGaps"/>. A damaged row is left out here too.</summary>
    private void ReadServices(IReadOnlyList<StoredFlight> flights, IReadOnlyList<string> ids)
    {
        var services = ids.ToDictionary(id => id, _ => new List<ServiceRow>());
        using var command = Command("SELECT * FROM service_times WHERE flight_id IN (SELECT value FROM json_each($ids)) ORDER BY flight_id, seq", null,
            ("$ids", JsonSerializer.Serialize(ids)));
        using var row = command.ExecuteReader();
        DateTimeOffset? Time(string column) => row[column] is long ms ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;
        while (row.Read())
        {
            var (service, phase) = (OldNames.Read<StandService>(row["service"] as string), row["phase"] as string);
            if (OldNames.Read<ServiceSource>(row["source"] as string) is { } source && (source == ServiceSource.Handling ? service is not null : phase is not null))
                services[(string)row["flight_id"]].Add(new(source, service, Time("from_at"), Time("to_at"), phase)
                    { Run = row["run"] is long run ? (int)run : 1, Final = row["final"] is not 0L });
        }
        foreach (var flight in flights)
            if (services.TryGetValue(flight.Id, out var own)) flight.Services = own;
    }

    private void WriteServices(string id, IReadOnlyList<ServiceRow> services, SqliteTransaction tx)
    {
        if (_at < WithServices) return;
        Run("DELETE FROM service_times WHERE flight_id = $id", tx, ("$id", id));
        for (var i = 0; i < services.Count; i++)
            Insert(tx, "service_times", id, i, Text(services[i].Source), Text(services[i].Service), services[i].Run, Ms(services[i].From), Ms(services[i].To), services[i].Phase, services[i].Final);
    }

    /// <summary>In one question, as <see cref="ReadGaps"/>. A damaged row is left out here too.</summary>
    private void ReadAtc(IReadOnlyList<StoredFlight> flights, IReadOnlyList<string> ids)
    {
        var spans = ids.ToDictionary(id => id, _ => new List<AtcSpanRow>());
        using var command = Command("SELECT * FROM atc_spans WHERE flight_id IN (SELECT value FROM json_each($ids)) ORDER BY flight_id, seq", null,
            ("$ids", JsonSerializer.Serialize(ids)));
        using var row = command.ExecuteReader();
        while (row.Read())
        {
            var callsign = row["callsign"] as string;
            if (OldNames.Read<AtcKind>(row["kind"] as string) is { } kind && row["from_at"] is long from
                && (kind is AtcKind.NoneSeen or AtcKind.Unknown) == (callsign is null))
                spans[(string)row["flight_id"]].Add(new(kind, callsign, row["name"] as string, row["at_airport"] is not 0L,
                    DateTimeOffset.FromUnixTimeMilliseconds(from), row["to_at"] is long to ? DateTimeOffset.FromUnixTimeMilliseconds(to) : null));
        }
        foreach (var flight in flights)
            if (spans.TryGetValue(flight.Id, out var own)) flight.Atc = own;
    }

    private void WriteAtc(string id, IReadOnlyList<AtcSpanRow> spans, SqliteTransaction tx)
    {
        if (_at < WithAtc) return;
        Run("DELETE FROM atc_spans WHERE flight_id = $id", tx, ("$id", id));
        for (var i = 0; i < spans.Count; i++)
            Insert(tx, "atc_spans", id, i, Text(spans[i].Kind), spans[i].Callsign, spans[i].Name, spans[i].AtAirport, Ms(spans[i].From), Ms(spans[i].To));
    }

    /// <summary>Nothing of a flight that is over stays open: it ends at the last sample. What began only then is none.</summary>
    private void EndGaps(StoredFlight flight, SqliteTransaction tx)
    {
        if (flight.Status is FlightStatus.Completed or FlightStatus.Incomplete) EndGaps(flight.Id, tx);
    }

    private void EndGaps(string id, SqliteTransaction tx)
    {
        if (_at < WithGaps) return;
        Run("""
            UPDATE gaps SET to_at = coalesce((SELECT at FROM track_samples WHERE flight_id = $id AND segment = 0 ORDER BY seq DESC LIMIT 1), from_at)
            WHERE flight_id = $id AND to_at IS NULL
            """, tx, ("$id", id));
        Run("DELETE FROM gaps WHERE flight_id = $id AND to_at <= from_at", tx, ("$id", id));
    }

    public void Save(FlightBatch batch) => Guard(() => InTransaction(tx =>
    {
        var id = batch.Flight.Id;
        if (batch.Replace) DeleteRows(id, tx);
        Upsert(batch.Flight, tx);
        foreach (var r in batch.Samples)
        {
            var s = r.Sample;
            int running = 0, known = 0;
            for (var i = 0; i < s.EnginesRunning.Length; i++)
            {
                if (s.EnginesRunning[i] is not { } on) continue;
                known |= 1 << i;
                if (on) running |= 1 << i;
            }
            object?[] place = _at < WithPlace ? [] : [s.TouchdownLatitude, s.TouchdownLongitude];
            object?[] dated = _at < WithSimTime ? [] : [s.SimTimeUtc is { } sim ? Ms(sim) : null, s.AltimeterHpa];
            Insert(tx, "track_samples", [id, r.Seq, Ms(r.At), r.Paused, r.Segment, s.Latitude, s.Longitude, s.AltitudeFt,
                s.PressureAltitudeFt, s.HeightAboveGroundFt, s.IndicatedSpeedKt, s.GroundSpeedKt, s.VerticalSpeedFpm,
                s.HeadingMagneticDeg, s.WindFromDeg, s.WindSpeedKt, s.FuelKg, s.OnGround, running, known,
                s.TouchdownVelocityFps, s.TouchdownPitchDeg, s.TouchdownBankDeg, s.PeakG, s.FlapsIndex, s.GearDown, s.SimRate,
                s.Slew, s.LocaliserNeedle, s.GlideSlopeNeedle, s.HasGlideSlope, .. place, .. dated]);
        }
        foreach (var r in batch.Stages)
            Insert(tx, "stage_changes", id, r.Seq, Text(r.Stage), Ms(r.At), Text(r.Basis), Ms(r.NoticedAt), r.Segment);
        foreach (var r in batch.Events)
            Insert(tx, "events", id, r.Seq, Ms(r.At), Text(r.Kind), r.Detail, r.Segment);
        if (batch.Plan is { } plan) WritePlan(id, plan, tx);
        if (batch.Network is { } network) WriteNetwork(id, network, tx);
        if (batch.Gaps is { } gaps) WriteGaps(id, gaps, tx);
        if (batch.Services is { } services) WriteServices(id, services, tx);
        if (batch.Atc is { } atc) WriteAtc(id, atc, tx);
        EndGaps(batch.Flight, tx);
    }));

    private void WriteNetwork(string id, NetworkRows rows, SqliteTransaction tx)
    {
        // The rows mirror memory: what is no longer held is deleted, not left to come back on a restart. So goes the
        // disconnect of a pilot seen again.
        for (var place = 0; place < Network.NetworkFlow.RowEnds.Count; place++)
            if (rows.External.All(r => Network.NetworkFlow.PlaceOf(r.Kind) != place))
                Run("DELETE FROM external_records WHERE flight_id=$id AND seq=$seq", tx, ("$id", id), ("$seq", place));
        var held = rows.Asks.Select(a => a.Id).ToHashSet();
        foreach (var ask in ReadIds(id, tx).Where(a => !held.Contains(a)))
            Run("DELETE FROM asks WHERE flight_id=$id AND id=$ask", tx, ("$id", id), ("$ask", ask));
        // One row a kind: the kind is the key.
        foreach (var r in rows.External.Where(r => Network.NetworkFlow.PlaceOf(r.Kind) >= 0))
            Run("""
                INSERT INTO external_records VALUES ($id,$seq,$kind,$at,$source,$fetched,$imported,$detail)
                ON CONFLICT(flight_id, seq) DO UPDATE SET kind=$kind, at=$at, source=$source, fetched_at=$fetched, imported=$imported, detail=$detail
                """, tx, ("$id", id), ("$seq", Network.NetworkFlow.PlaceOf(r.Kind)), ("$kind", r.Kind), ("$at", Ms(r.At)),
                ("$source", r.Source), ("$fetched", Ms(r.FetchedAt)), ("$imported", r.Imported), ("$detail", r.Detail));
        foreach (var r in rows.Checks)
            Run("""
                INSERT INTO checks VALUES ($id,$check,$state,$note,$compared,$answer,$at)
                ON CONFLICT(flight_id, id) DO UPDATE SET state=$state, note=$note, compared=$compared, answer=$answer, at=$at
                """, tx, ("$id", id), ("$check", r.Id), ("$state", r.State), ("$note", r.Note), ("$compared", r.Compared),
                ("$answer", r.Answer), ("$at", Ms(r.At)));
        foreach (var r in rows.Asks)
            Run("""
                INSERT INTO asks VALUES ($id,$ask,$kind,$raised,$closed,$how,$fact)
                ON CONFLICT(flight_id, id) DO UPDATE SET kind=$kind, closed_at=$closed, closed_how=$how, fact=$fact
                """, tx, ("$id", id), ("$ask", r.Id), ("$kind", r.Kind), ("$raised", Ms(r.RaisedAt)), ("$closed", Ms(r.ClosedAt)),
                ("$how", r.ClosedHow), ("$fact", r.Fact));
    }

    private List<string> ReadIds(string id, SqliteTransaction tx)
    {
        List<string> ids = [];
        using var command = Command("SELECT id FROM asks WHERE flight_id=$id", tx, ("$id", id));
        using var row = command.ExecuteReader();
        while (row.Read()) ids.Add((string)row["id"]);
        return ids;
    }

    public NetworkRows LoadNetwork(string flightId) => Flights(() =>
    {
        static DateTimeOffset Time(object ms) => DateTimeOffset.FromUnixTimeMilliseconds((long)ms);
        List<T> Read<T>(string sql, Func<SqliteDataReader, T> read)
        {
            List<T> rows = [];
            using var command = Command(sql, null, ("$id", flightId));
            using var row = command.ExecuteReader();
            while (row.Read()) rows.Add(read(row));
            return rows;
        }
        return new NetworkRows(
            Read("SELECT * FROM external_records WHERE flight_id = $id ORDER BY seq", row => new ExternalRecord(
                (string)row["kind"], Time(row["at"]), (string)row["source"], Time(row["fetched_at"]), (long)row["imported"] != 0,
                (string)row["detail"])),
            Read("SELECT * FROM checks WHERE flight_id = $id ORDER BY rowid", row => new CheckRow(
                (string)row["id"], (string)row["state"], (string)row["note"], row["compared"] as string, row["answer"] as string,
                Time(row["at"]))),
            Read("SELECT * FROM asks WHERE flight_id = $id ORDER BY rowid", row => new AskRow(
                (string)row["id"], (string)row["kind"], Time(row["raised_at"]), row["closed_at"] is long closed ? Time(closed) : null,
                row["closed_how"] as string, row["fact"] as string)));
    });

    public void SavePlan(string flightId, PlanRecord plan) => Guard(() => InTransaction(tx => WritePlan(flightId, plan, tx)));

    private void WritePlan(string id, PlanRecord p, SqliteTransaction tx) => Run("""
        INSERT INTO plans VALUES ($id,$request,$static,$made,$picked,$raw)
        ON CONFLICT(flight_id) DO UPDATE SET request_id=$request, static_id=$static, made_at=$made, picked_at=$picked, raw_json=$raw
        """, tx, ("$id", id), ("$request", p.RequestId), ("$static", p.StaticId), ("$made", Ms(p.MadeAt)),
        ("$picked", Ms(p.PickedAt)), ("$raw", p.RawJson));

    public PlanRecord? LoadPlan(string flightId) => Flights<PlanRecord?>(() =>
    {
        using var command = Command("SELECT * FROM plans WHERE flight_id = $id", null, ("$id", flightId));
        using var row = command.ExecuteReader();
        return row.Read()
            ? new((string)row["request_id"], row["static_id"] as string, DateTimeOffset.FromUnixTimeMilliseconds((long)row["made_at"]),
                DateTimeOffset.FromUnixTimeMilliseconds((long)row["picked_at"]), (string)row["raw_json"])
            : null;
    });

    public IReadOnlyList<EventRow> LoadEvents(string id) => Flights<IReadOnlyList<EventRow>>(() =>
    {
        List<EventRow> rows = [];
        using var command = Command("SELECT * FROM events WHERE flight_id = $id ORDER BY seq", null, ("$id", id));
        using var row = command.ExecuteReader();
        while (row.Read())
            rows.Add(new((long)row["seq"], DateTimeOffset.FromUnixTimeMilliseconds((long)row["at"]),
                OldNames.Read<EventKind>((string)row["kind"]) ?? throw new ArgumentException("An event of no known kind."), row["detail"] as string, (int)(long)row["segment"]));
        return rows;
    });

    public IReadOnlyList<Metric> LoadMetrics(string flightId) => Flights<IReadOnlyList<Metric>>(() =>
    {
        List<Metric> metrics = [];
        using var command = Command("SELECT * FROM metrics WHERE flight_id = $id ORDER BY rowid", null, ("$id", flightId));
        using var row = command.ExecuteReader();
        while (row.Read())
            metrics.Add(new((string)row["key"], row["value"] is DBNull ? null : (double)row["value"], row["unit"] as string,
                Enum.Parse<Confidence>((string)row["confidence"], true), row["reason"] as string, (string)row["method"], (string)row["sources"]));
        return metrics;
    });

    public void SaveMetrics(string flightId, IReadOnlyList<Metric> metrics) => Guard(() => InTransaction(tx =>
    {
        Run("DELETE FROM metrics WHERE flight_id = $id", tx, ("$id", flightId));
        foreach (var m in metrics)
            Insert(tx, "metrics", flightId, m.Key, m.Value, m.Unit, m.Method, m.Sources, Text(m.Confidence),
                m.Confidence != Confidence.CantTell, m.Reason);
    }));

    public IReadOnlyList<EarlierFlight> LoadEarlier(string flightId) => Flights<IReadOnlyList<EarlierFlight>>(() =>
    {
        return Typed($"""
            JOIN flights this ON this.id = $id
            LEFT JOIN plans p ON p.flight_id = f.id
            WHERE {InLogbook} AND NOT {ToldStopped} AND f.source = this.source
              AND (f.started_at < this.started_at OR (f.started_at = this.started_at AND f.rowid < this.rowid))
            ORDER BY f.started_at DESC, f.rowid DESC
            """, ("$id", flightId));
    });

    public IReadOnlyList<EarlierFlight> LoadCompleted(string source) => Flights(() => Typed($"""
        LEFT JOIN plans p ON p.flight_id = f.id
        WHERE {InLogbook} AND f.source = $source
        ORDER BY f.started_at, f.rowid
        """, ("$source", source)));

    /// <summary>Flights with what names their aircraft type. <paramref name="rest"/> follows "FROM flights f".</summary>
    private IReadOnlyList<EarlierFlight> Typed(string rest, params (string, object?)[] parameters)
    {
        List<EarlierFlight> flights = [];
        // CASE, as a plain AND promises no order and one broken document would lose the list.
        using var command = Command($"""
            SELECT f.id, f.aircraft_title,
                   CASE WHEN json_valid(f.detector_state) THEN json_extract(f.detector_state, '$.Values.AircraftType.Value') END,
                   CASE WHEN json_valid(f.detector_state) THEN json_extract(f.detector_state, '$.Pick.AircraftType') END,
                   CASE WHEN json_valid(p.raw_json) THEN json_extract(p.raw_json, '$.aircraft.icaocode') END,
                   {ToldStopped}
            FROM flights f

            """ + rest, null, parameters);
        using var row = command.ExecuteReader();
        while (row.Read())
        {
            var type = new[] { row[2], row[3], row[4] }.OfType<string>().FirstOrDefault(t => t.Length > 0);
            flights.Add(new((string)row[0], row[1] as string, type) { Stopped = row.GetBoolean(5) });
        }
        return flights;
    }

    // CASE, as above: one broken document would lose the list.
    public IReadOnlyList<DateTimeOffset> LoadCutOff(string source) => Flights<IReadOnlyList<DateTimeOffset>>(() =>
    {
        List<DateTimeOffset> began = [];
        using var command = Command("""
            SELECT COALESCE(f.start_pressed_at, f.started_at) FROM flights f
            WHERE f.status = 'incomplete' AND f.source = $source
              AND (EXISTS (SELECT 1 FROM stage_changes s WHERE s.flight_id = f.id AND s.segment = 0 AND s.stage IS NOT NULL AND s.stage <> 'prepare')
                OR EXISTS (SELECT 1 FROM json_each(CASE WHEN json_valid(f.detector_state) THEN f.detector_state ELSE '{}' END, '$.Flown') m
                    WHERE json_extract(m.value, '$.Segment') = 0))
            ORDER BY 1
            """, null, ("$source", source));
        using var row = command.ExecuteReader();
        while (row.Read()) began.Add(DateTimeOffset.FromUnixTimeMilliseconds((long)row[0]));
        return began;
    });

    public IReadOnlyList<LandingOff> LoadLandings(string source) => Flights<IReadOnlyList<LandingOff>>(() =>
    {
        List<LandingOff> landings = [];
        using var command = Command("""
            SELECT f.id, r.value, c.value, r.method, c.method FROM flights f
            JOIN metrics r ON r.flight_id = f.id AND r.key = $end AND r.value IS NOT NULL
            JOIN metrics c ON c.flight_id = f.id AND c.key = $off AND c.value IS NOT NULL
            WHERE f.status = 'completed' AND f.source = $source
            """, null, ("$source", source), ("$end", Insights.MetricKeys.LandingRunway), ("$off", Insights.MetricKeys.LandingCentreline));
        using var row = command.ExecuteReader();
        while (row.Read()) landings.Add(new((string)row[0], (double)row[1], (double)row[2], ((string)row[3], (string)row[4])));
        return landings;
    });

    public TrackEnds LoadEnds(string id) => Flights(() =>
    {
        TrackPlace? End(string order)
        {
            using var command = Command($"""
                SELECT latitude, longitude, at FROM track_samples
                WHERE flight_id = $id AND segment = 0 AND latitude IS NOT NULL AND longitude IS NOT NULL
                ORDER BY seq {order} LIMIT 1
                """, null, ("$id", id));
            using var row = command.ExecuteReader();
            return row.Read() ? new((double)row[0], (double)row[1], DateTimeOffset.FromUnixTimeMilliseconds((long)row[2])) : null;
        }
        return new TrackEnds(End("ASC"), End("DESC"));
    });

    public IReadOnlyList<CoachingRow> LoadCoaching() => Flights<IReadOnlyList<CoachingRow>>(() =>
    {
        List<CoachingRow> rows = [];
        using var command = Command($"SELECT * FROM coaching WHERE kind <> '{Since}' ORDER BY rowid", null);
        using var row = command.ExecuteReader();
        while (row.Read())
            rows.Add(new((string)row["kind"], (string)row["topic"], DateTimeOffset.FromUnixTimeMilliseconds((long)row["at"]),
                row["until"] is long until ? DateTimeOffset.FromUnixTimeMilliseconds(until) : null,
                row["band_from"] as double?, row["band_to"] as double?));
        return rows;
    });

    public DateTimeOffset? LoadSince(string topic) => Flights(() =>
        Scalar($"SELECT at FROM coaching WHERE kind = '{Since}' AND topic = $topic", ("$topic", topic)) is long ms
            ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : (DateTimeOffset?)null);

    public void SaveCoaching(string kind, IReadOnlyList<CoachingRow> rows) => Guard(() => InTransaction(tx =>
    {
        if (kind == Since) throw new ArgumentException("The moment is written once.", nameof(kind));
        Run("DELETE FROM coaching WHERE kind = $kind", tx, ("$kind", kind));
        foreach (var r in rows)
            Insert(tx, "coaching", kind, r.Topic, Ms(r.At), Ms(r.Until), r.BandFrom, r.BandTo);
    }));

    public IReadOnlyList<ImportedSession> LoadImported(string origin) => Flights<IReadOnlyList<ImportedSession>>(() =>
    {
        static DateTimeOffset Time(object value) => DateTimeOffset.FromUnixTimeMilliseconds((long)value);
        List<ImportedSession> rows = [];
        using var command = Command("SELECT * FROM imported_sessions WHERE origin = $origin ORDER BY started_at, rowid", null,
            ("$origin", origin));
        using var row = command.ExecuteReader();
        while (row.Read())
            rows.Add(new(new((string)row["key"], row["callsign"] as string, Time(row["started_at"]), Time(row["ended_at"]),
                row["from_icao"] as string, row["to_icao"] as string), (string)row["source"], Time(row["imported_at"])));
        return rows;
    });

    public int SaveImported(string origin, string source, IReadOnlyList<HistorySession> sessions, DateTimeOffset at) => Guard(() =>
    {
        var added = 0;
        InTransaction(tx =>
        {
            foreach (var s in sessions)
            {
                // Not OR IGNORE, which would also pass over a row that breaks a rule of the table.
                using var insert = Command("""
                    INSERT INTO imported_sessions VALUES ($origin,$key,$source,$at,$callsign,$start,$end,$from,$to)
                    ON CONFLICT(origin, key) DO NOTHING
                    """, tx, ("$origin", origin), ("$key", s.Key), ("$source", source), ("$at", Ms(at)), ("$callsign", s.Callsign),
                    ("$start", Ms(s.Start)), ("$end", Ms(s.End)), ("$from", s.From), ("$to", s.To));
                if (insert.ExecuteNonQuery() > 0) added++;
                else Run("""
                    UPDATE imported_sessions SET from_icao = $from, to_icao = $to
                    WHERE origin = $origin AND key = $key AND from_icao IS NULL AND to_icao IS NULL
                    """, tx, ("$origin", origin), ("$key", s.Key), ("$from", s.From), ("$to", s.To));
            }
        });
        return added;
    });

    public int RemoveImported(string origin) => Guard(() =>
    {
        using var command = Command("DELETE FROM imported_sessions WHERE origin = $origin", null, ("$origin", origin));
        return command.ExecuteNonQuery();
    });

    public void RequestResume(string id, DateTimeOffset at) => Guard(() =>
        Run("UPDATE flights SET resume_requested_at = $at WHERE id = $id", null, ("$at", Ms(at)), ("$id", id)));

    /// <summary>The flight's new columns, its confirmed rows, the later flights and the events, all or nothing.</summary>
    public void Resume(ResumeBatch batch) => Guard(() => InTransaction(tx =>
    {
        var id = batch.Flight.Id;
        MoveOut(id, batch.Later, tx);
        // What is left above the last segment was never used.
        if (batch.LastSegment is { } last)
            foreach (var table in ChildTables) Run($"DELETE FROM {table} WHERE flight_id = $id AND segment > $last", tx, ("$id", id), ("$last", last));
        foreach (var segment in batch.Elsewhere)
            foreach (var table in ChildTables) Run($"DELETE FROM {table} WHERE flight_id = $id AND segment = $segment", tx, ("$id", id), ("$segment", segment));
        foreach (var seq in batch.DroppedStages) Run("DELETE FROM stage_changes WHERE flight_id = $id AND seq = $seq", tx, ("$id", id), ("$seq", seq));
        Upsert(batch.Flight, tx);
        foreach (var table in ChildTables) Run($"UPDATE {table} SET segment = 0 WHERE flight_id = $id", tx, ("$id", id));
        foreach (var r in batch.Events) Insert(tx, "events", id, r.Seq, Ms(r.At), Text(r.Kind), r.Detail, r.Segment);
        WriteGaps(id, batch.Flight.Gaps, tx);
        EndGaps(batch.Flight, tx);
    }));

    public void EndAsIncomplete(string id, IReadOnlyList<SplitFlight> kept) => Guard(() => InTransaction(tx =>
    {
        Run("UPDATE flights SET status = 'incomplete', ended_at = interrupted_at, resume_requested_at = NULL WHERE id = $id", tx, ("$id", id));
        MoveOut(id, kept, tx);
        foreach (var table in ChildTables) Run($"DELETE FROM {table} WHERE flight_id = $id AND segment > 0", tx, ("$id", id));
        if (_at >= WithGaps) Run("DELETE FROM gaps WHERE flight_id = $id AND segment > 0", tx, ("$id", id));
        EndGaps(id, tx);
    }));

    /// <summary>Makes each segment a flight of its own.</summary>
    private void MoveOut(string id, IReadOnlyList<SplitFlight> flights, SqliteTransaction tx)
    {
        foreach (var split in flights)
        {
            Upsert(split.Flight, tx);
            foreach (var table in ChildTables)
                Run($"UPDATE {table} SET flight_id = $new, segment = 0 WHERE flight_id = $id AND segment = $segment",
                    tx, ("$new", split.Flight.Id), ("$id", id), ("$segment", split.Segment));
            WriteGaps(split.Flight.Id, split.Flight.Gaps, tx);
            EndGaps(split.Flight, tx);
        }
    }

    public void Discard(string id) => Guard(() => InTransaction(tx => Delete(id, tx)));

    /// <summary>Among the request ids, which are digits: an older wayPoint reads the file as before.</summary>
    private const string OfBooking = "booking:", OfFiling = "filing:";

    public void Cancel(string id, CancelledFlight cancelled) => Guard(() => InTransaction(tx =>
    {
        var requests = cancelled.RequestIds.ToList();
        // The last plan written, read before it goes with the flight.
        using (var command = Command("SELECT request_id FROM plans WHERE flight_id = $id", tx, ("$id", id)))
        using (var row = command.ExecuteReader())
            while (row.Read()) requests.Add((string)row["request_id"]);
        if (cancelled.Booking is { } booking) requests.Add(OfBooking + booking);
        if (cancelled.Filing is { } filing) requests.Add(OfFiling + JsonSerializer.Serialize(filing));
        Delete(id, tx);
        Insert(tx, "cancelled_flights", Ms(cancelled.At), cancelled.StaticId, cancelled.Airline,
            JsonSerializer.Serialize(requests.Distinct().ToList()));
    }));

    public IReadOnlyList<CancelledFlight> LoadCancelled() => Flights<IReadOnlyList<CancelledFlight>>(() =>
    {
        List<CancelledFlight> rows = [];
        using var command = Command("SELECT * FROM cancelled_flights ORDER BY cancelled_at DESC, rowid DESC LIMIT 50", null);
        using var row = command.ExecuteReader();
        while (row.Read())
        {
            var kept = JsonSerializer.Deserialize<List<string>>((string)row["request_ids"]) ?? [];
            string? Beside(string what) => kept.FirstOrDefault(r => r.StartsWith(what, StringComparison.Ordinal))?[what.Length..];
            rows.Add(new(DateTimeOffset.FromUnixTimeMilliseconds((long)row["cancelled_at"]), (string)row["static_id"],
                (long)row["airline"] != 0, [.. kept.Where(r => !r.StartsWith(OfBooking, StringComparison.Ordinal) && !r.StartsWith(OfFiling, StringComparison.Ordinal))])
                { Booking = Beside(OfBooking), Filing = Beside(OfFiling) is { } filing ? JsonSerializer.Deserialize<FilingRecord>(filing) : null });
        }
        return rows;
    });

    private void Delete(string id, SqliteTransaction tx)
    {
        DeleteRows(id, tx);
        // Not in DeleteRows: a Replace save runs that, and the real-world rows must outlive it.
        Run("DELETE FROM real_world WHERE flight_id = $id", tx, ("$id", id));
        Run("DELETE FROM real_twins WHERE flight_id = $id", tx, ("$id", id));
        if (_at >= WithViews)
        {
            Run("DELETE FROM approaches WHERE flight_id = $id", tx, ("$id", id));
            Run("DELETE FROM briefings WHERE flight_id = $id", tx, ("$id", id));
        }
        Run("DELETE FROM flights WHERE id = $id", tx, ("$id", id));
    }

    private void DeleteRows(string id, SqliteTransaction tx)
    {
        foreach (var table in ChildTables.Concat(["plans", "external_records", "checks", "asks", "metrics"]))
            Run($"DELETE FROM {table} WHERE flight_id = $id", tx, ("$id", id));
        if (_at >= WithGaps) Run("DELETE FROM gaps WHERE flight_id = $id", tx, ("$id", id));
        if (_at >= WithServices) Run("DELETE FROM service_times WHERE flight_id = $id", tx, ("$id", id));
        if (_at >= WithAtc) Run("DELETE FROM atc_spans WHERE flight_id = $id", tx, ("$id", id));
    }

    private static readonly TimeSpan CallsKept = TimeSpan.FromDays(400);

    public void SaveReal(string flightId, string provider, string kind, string body, string? attribution, DateTimeOffset receivedAt) => Guard(() =>
        Run("""
            INSERT INTO real_world (flight_id, provider, kind, attribution, received_at, purge_after, body)
            VALUES ($f,$p,$k,$a,$r,$u,$b)
            ON CONFLICT(flight_id, kind) DO UPDATE SET provider=$p, attribution=$a, received_at=$r, purge_after=$u, body=$b
            """, null, ("$f", flightId), ("$p", provider), ("$k", kind), ("$a", attribution), ("$r", Ms(receivedAt)),
            ("$u", Ms(receivedAt.AddDays(_rules.For(provider).Days))), ("$b", body)));

    public RealRow? LoadReal(string flightId, string kind) => Flights(() =>
    {
        using var command = Command("SELECT * FROM real_world WHERE flight_id = $f AND kind = $k", null, ("$f", flightId), ("$k", kind));
        using var row = command.ExecuteReader();
        return row.Read()
            ? new RealRow((string)row["provider"], (string)row["kind"], (string)row["body"], row["attribution"] as string,
                DateTimeOffset.FromUnixTimeMilliseconds((long)row["received_at"]))
            : null;
    });

    public int PurgeReal(DateTimeOffset now) => Guard(() =>
    {
        var gone = 0;
        InTransaction(tx =>
        {
            gone = RealAnswers.ClearDue(_db, tx, _rules, now);
            if (gone == 0) return;
            WriteAnew("real_twins", tx);
            WriteAnew("real_world", tx);
        });
        return gone;
    });

    /// <summary>
    /// SQLite writes zeros over what is deleted (secure_delete), but moving rows between pages may leave a copy of one in a
    /// page's unused part. Emptying the table zeroes its pages whole. Both tables are small: no rebuild of the file.
    /// </summary>
    private void WriteAnew(string table, SqliteTransaction tx)
    {
        List<object?[]> rows = [];
        using (var command = Command($"SELECT * FROM {table} ORDER BY rowid", tx))
        using (var row = command.ExecuteReader())
            while (row.Read())
            {
                var values = new object[row.FieldCount];
                row.GetValues(values);
                rows.Add(values);
            }
        Run($"DELETE FROM {table}", tx);
        foreach (var values in rows) Insert(tx, table, values);
    }

    public bool RebuildOnce() => Guard(() =>
    {
        if (Scalar("PRAGMA application_id") is (long)Clean) return true;
        if (StoreCopy.NeedsRebuild(_db))
        {
            // The new file is built in SQLite's temporary folder, and the old one stands in the journal until it is done.
            if (StoreBackup.FreeSpace(_db.DataSource) is { } free && free < 2 * new FileInfo(_db.DataSource).Length + StoreBackup.Spare) return false;
            Run("VACUUM");
        }
        Run(MarkClean);
        return true;
    });

    public void SaveTwin(string flightId, TwinRecord twin) => Guard(() =>
        RealAnswers.Save(_db, _rules, flightId, twin.Source, JsonSerializer.Serialize(twin)));

    public TwinRecord? LoadTwin(string flightId) => Flights(() =>
        Scalar("SELECT body FROM real_twins WHERE flight_id = $f", ("$f", flightId)) is string body
            ? JsonSerializer.Deserialize<TwinRecord>(body) : null);

    public ApproachRecord? LoadApproach(string flightId) => LoadView<ApproachRecord>("approaches", flightId);
    public void SaveApproach(string flightId, ApproachRecord approach) => SaveView("approaches", flightId, approach);
    public BriefingRecord? LoadBriefing(string flightId) => LoadView<BriefingRecord>("briefings", flightId);
    public void SaveBriefing(string flightId, BriefingRecord briefing) => SaveView("briefings", flightId, briefing);

    /// <summary>A damaged row reads as none: the approach is worked out again, and the summary leaves its lines out.</summary>
    private T? LoadView<T>(string table, string flightId) where T : class => _at >= WithViews ? Flights(() =>
    {
        if (Scalar($"SELECT body FROM {table} WHERE flight_id = $f", ("$f", flightId)) is not string body) return null;
        try { return JsonSerializer.Deserialize<T>(body); }
        catch (JsonException) { return null; }
    }) : null;

    private void SaveView<T>(string table, string flightId, T view)
    {
        if (_at < WithViews) return;
        Guard(() => Run($"INSERT INTO {table} VALUES ($f,$b) ON CONFLICT(flight_id) DO UPDATE SET body=$b", null,
            ("$f", flightId), ("$b", JsonSerializer.Serialize(view))));
    }

    public IReadOnlyList<string> TwinsAwaitingFull(DateTimeOffset since) => Flights<IReadOnlyList<string>>(() =>
    {
        List<string> ids = [];
        using var command = Command("""
            SELECT t.flight_id, t.body FROM real_twins t JOIN flights f ON f.id = t.flight_id
            WHERE f.status = 'completed' AND json_valid(t.body)
              AND json_extract(t.body, '$.Outcome') = 'found'
              AND json_extract(t.body, '$.FullFetched') = 0 AND json_extract(t.body, '$.FullTries') < 2
            ORDER BY f.rowid
            """, null);
        using var row = command.ExecuteReader();
        while (row.Read())
        {
            TwinRecord? twin;
            try { twin = JsonSerializer.Deserialize<TwinRecord>((string)row[1]); }
            catch (JsonException) { continue; }
            if (twin is not null && twin.LookedAt >= since) ids.Add((string)row[0]);
        }
        return ids;
    });

    public void SaveCall(string provider, string call, int credits, DateTimeOffset at) => Guard(() => InTransaction(tx =>
    {
        Run("INSERT INTO real_world_calls VALUES ($p,$at,$c,$n)", tx, ("$p", provider), ("$at", Ms(at)), ("$c", call), ("$n", credits));
        Run("DELETE FROM real_world_calls WHERE at < $old", tx, ("$old", Ms(at - CallsKept)));
    }));

    public int CreditsBetween(string provider, DateTimeOffset from, DateTimeOffset to) => Flights(() =>
        Convert.ToInt32(Scalar("SELECT coalesce(sum(credits),0) FROM real_world_calls WHERE provider = $p AND at >= $a AND at < $b",
            ("$p", provider), ("$a", Ms(from)), ("$b", Ms(to))), CultureInfo.InvariantCulture));

    public int CallsBetween(string provider, DateTimeOffset from, DateTimeOffset to) => Flights(() =>
        Convert.ToInt32(Scalar("SELECT count(*) FROM real_world_calls WHERE provider = $p AND at >= $a AND at < $b",
            ("$p", provider), ("$a", Ms(from)), ("$b", Ms(to))), CultureInfo.InvariantCulture));

    public DateTimeOffset? HeldUntil(string provider) => Flights(() =>
        Scalar("SELECT until FROM real_world_holds WHERE provider = $p", ("$p", provider)) is long ms
            ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : (DateTimeOffset?)null);

    public void Hold(string provider, DateTimeOffset until) => Guard(() =>
        Run("INSERT INTO real_world_holds VALUES ($p,$u) ON CONFLICT(provider) DO UPDATE SET until=$u", null,
            ("$p", provider), ("$u", Ms(until))));

    public void Unhold(string provider) => Guard(() => Run("DELETE FROM real_world_holds WHERE provider = $p", null, ("$p", provider)));

    public void Dispose() => _db.Dispose();

    private void Upsert(StoredFlight f, SqliteTransaction tx) => Run("""
        INSERT INTO flights VALUES ($id,$status,$source,$aircraft,$started,$ended,$saved,$active,$interrupted,$cause,$resume,$state,$scenario,$from,$to,$pressed)
        ON CONFLICT(id) DO UPDATE SET status=$status, aircraft_title=$aircraft, started_at=$started, ended_at=$ended,
            last_saved_at=$saved, active=$active, interrupted_at=$interrupted, interruption_cause=$cause,
            resume_requested_at=$resume, detector_state=$state, scenario=$scenario, from_icao=$from, to_icao=$to,
            start_pressed_at=$pressed
        """, tx,
        ("$id", f.Id), ("$status", Text(f.Status)), ("$source", f.Source), ("$aircraft", f.AircraftTitle),
        ("$started", Ms(f.StartedAt)), ("$ended", Ms(f.EndedAt)), ("$saved", Ms(f.LastSavedAt)), ("$active", f.Active),
        ("$interrupted", Ms(f.InterruptedAt)), ("$cause", Text(f.InterruptionCause)), ("$resume", Ms(f.ResumeRequestedAt)),
        ("$state", JsonSerializer.Serialize(f.State with { Plugins = f.Start?.Plugins })),
        ("$scenario", f.Start?.Scenario), ("$from", f.Start?.From), ("$to", f.Start?.To), ("$pressed", Ms(f.Start?.At)));

    private static long? Ms(DateTimeOffset? time) => time?.ToUnixTimeMilliseconds();

    private static string? Text<T>(T? value) where T : struct, Enum =>
        value is { } v ? JsonNamingPolicy.CamelCase.ConvertName(v.ToString()) : null;

    private static string Text<T>(T value) where T : struct, Enum => OldNames.Of(value);

    private void Insert(SqliteTransaction tx, string table, params object?[] values)
    {
        var names = values.Select((_, i) => "$p" + i).ToArray();
        Run($"INSERT INTO {table} VALUES ({string.Join(",", names)})", tx, names.Zip(values).ToArray());
    }

    private SqliteCommand Command(string sql, SqliteTransaction? tx, params (string Name, object? Value)[] parameters)
    {
        var command = _db.CreateCommand();
        command.CommandText = sql;
        command.Transaction = tx;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }

    private void Run(string sql, SqliteTransaction? tx = null, params (string, object?)[] parameters)
    {
        using var command = Command(sql, tx, parameters);
        command.ExecuteNonQuery();
    }

    private object? Scalar(string sql, params (string, object?)[] parameters)
    {
        using var command = Command(sql, null, parameters);
        return command.ExecuteScalar();
    }

    private void InTransaction(Action<SqliteTransaction> work)
    {
        using var tx = _db.BeginTransaction();
        work(tx);
        tx.Commit();
    }

    private static void Guard(Action work) => Guard(() => { work(); return true; });

    private static T Guard<T>(Func<T> work)
    {
        try { return work(); }
        catch (Exception e) when (e is SqliteException or IOException or JsonException)
        {
            throw new StoreException("store-unavailable", e.Message, e);
        }
    }
}
