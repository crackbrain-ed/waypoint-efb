using WayPoint.Tests.Plugins;
using System.Text.Json;
using WayPoint.Core.Insights;
using WayPoint.Core.Recording;
using WayPoint.Core.Replay;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>A real store and a driven session: what the debrief answers, and what is stored with a flight.</summary>
public sealed class DebriefSessionTests : IDisposable
{
    private const string Approach = "example-flight-approach.jsonl";
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private static string Json(object? value) => JsonSerializer.Serialize(value, Snapshot.Json);

    /// <summary>A completed flight of the approach fixture, copied into <paramref name="store"/> under another id.</summary>
    internal static void Store(IFlightStore store, string id, int daysEarlier, string source = "real",
        FlightStatus status = FlightStatus.Completed, string? title = null, string? type = null, Func<SimSample, SimSample>? change = null, IReadOnlyList<EventRow>? events = null, Func<int, bool>? keeps = null, IReadOnlyList<Emergency>? emergencies = null)
    {
        var flown = Flown.From(Approach);
        var shift = TimeSpan.FromDays(-daysEarlier);
        var flight = flown.Flight with
        {
            Id = id, Source = source, Status = status, StartedAt = flown.Flight.StartedAt + shift, EndedAt = flown.Flight.EndedAt + shift,
            AircraftTitle = title ?? flown.Flight.AircraftTitle,
            State = flown.Flight.State with
            {
                // As an older version left it: nobody judged how it ended.
                End = null,
                Values = null, Emergencies = emergencies, Pick = type is null ? null : new("X-EXMP", type, null, At(0)),
            },
        };
        store.Save(new(flight,
            flown.Rows.Where((_, i) => keeps?.Invoke(i) != false).Select(r => r with { At = r.At + shift, Sample = change?.Invoke(r.Sample) ?? r.Sample }).ToList(),
            flown.Flight.Stages.Select(s => s with { At = s.At + shift, NoticedAt = s.NoticedAt + shift }).ToList(), events ?? []));
    }

    private static DebriefView Debrief(FlightSession session, string id)
    {
        var (result, debrief) = session.Debrief(id, At(3000));
        Assert.Equal(CommandResult.Ok, result);
        return debrief!;
    }

    private static FlightSession Session(IFlightStore store, Action<string>? log = null) =>
        new(new FlightRecorder(store), new StageRules(), new SessionRules(), log: log, plugins: SimBriefPlugged.Quiet);

    [Fact]
    public void The_metrics_are_stored_when_a_flight_completes_and_are_the_same_from_the_file()
    {
        using var rig = new Rig(_folder, quick: true);
        var fixture = Flown.Fixture(Approach);
        foreach (var signal in fixture.Signals())
        {
            rig.Session.Handle(signal);
            if (rig.Session.Snapshot(signal.At).Flight is { Status: FlightStatus.Completed }) break;
        }
        var id = rig.Session.Snapshot(At(3000)).Flight!.Id;
        var live = rig.Store.LoadMetrics(id);
        Assert.NotEmpty(live);
        Assert.Equal(live, FlightMetrics.From(rig.Store.Load(id)!, rig.Store.LoadTrack(id), rig.Store.LoadEvents(id), null));

        var first = Debrief(rig.Session, id);
        rig.Query("DELETE FROM metrics");
        var again = Debrief(Session(rig.Store), id);
        Assert.Equal(Json(first), Json(again));
        Assert.Equal(live, rig.Store.LoadMetrics(id));
    }

    [Fact]
    public void Metrics_of_another_method_are_worked_out_again()
    {
        using var store = QuickStore.Open(_folder.Db);
        Store(store, "a", 0);
        store.SaveMetrics("a", [new("landing.rate", 999, "ft/min", Confidence.Measured, null, "metrics 0", "track")]);
        var debrief = Debrief(Session(store), "a");
        Assert.Equal(150, debrief.Metrics["landing.rate"].Value!.Value, 0);
        Assert.All(store.LoadMetrics("a"), m => Assert.Equal(FlightMetrics.Method, m.Method));
    }

    private sealed class NoMetrics(IFlightStore inner) : IFlightStore
    {
        public StoredFlight? LoadUnfinished() => inner.LoadUnfinished();
        public IReadOnlyList<TrackRow> LoadTrack(string id) => inner.LoadTrack(id);
        public StoredFlight? Load(string id) => inner.Load(id);
        public IReadOnlyList<RecentFlight> LoadRecent(int count) => inner.LoadRecent(count);
        public IReadOnlyList<StoredFlight> LoadNewest(string source, int count, bool completedOnly = false) => inner.LoadNewest(source, count, completedOnly);
        public IReadOnlyList<AirportSeen> LoadAirports(string source, IReadOnlyList<string>? flightIds = null) => inner.LoadAirports(source, flightIds);
        public void Save(FlightBatch batch) => inner.Save(batch);
        public void RequestResume(string id, DateTimeOffset at) => inner.RequestResume(id, at);
        public void Resume(ResumeBatch batch) => inner.Resume(batch);
        public void EndAsIncomplete(string id, IReadOnlyList<SplitFlight> kept) => inner.EndAsIncomplete(id, kept);
        public void Discard(string id) => inner.Discard(id);
        public void Cancel(string id, CancelledFlight cancelled) => inner.Cancel(id, cancelled);
        public IReadOnlyList<CancelledFlight> LoadCancelled() => inner.LoadCancelled();
        public void SavePlan(string flightId, PlanRecord plan) => inner.SavePlan(flightId, plan);
        public PlanRecord? LoadPlan(string flightId) => inner.LoadPlan(flightId);
        public NetworkRows LoadNetwork(string flightId) => inner.LoadNetwork(flightId);
        public IReadOnlyList<EventRow> LoadEvents(string id) => inner.LoadEvents(id);
        public IReadOnlyList<Metric> LoadMetrics(string flightId) => inner.LoadMetrics(flightId);
        public void SaveMetrics(string flightId, IReadOnlyList<Metric> metrics) => throw new StoreException("store-unavailable", "no");
        public IReadOnlyList<EarlierFlight> LoadEarlier(string flightId) => inner.LoadEarlier(flightId);
        public IReadOnlyList<EarlierFlight> LoadCompleted(string source) => inner.LoadCompleted(source);
        public TrackEnds LoadEnds(string id) => inner.LoadEnds(id);
        public IReadOnlyList<CoachingRow> LoadCoaching() => inner.LoadCoaching();
        public void SaveCoaching(string kind, IReadOnlyList<CoachingRow> rows) => inner.SaveCoaching(kind, rows);
        public DateTimeOffset? LoadSince(string topic) => inner.LoadSince(topic);
        public IReadOnlyList<ImportedSession> LoadImported(string origin) => inner.LoadImported(origin);
        public int SaveImported(string origin, string source, IReadOnlyList<WayPoint.Core.Network.HistorySession> sessions, DateTimeOffset at) => inner.SaveImported(origin, source, sessions, at);
        public int RemoveImported(string origin) => inner.RemoveImported(origin);
        public void SaveReal(string flightId, string provider, string kind, string body, string? attribution, DateTimeOffset receivedAt) => inner.SaveReal(flightId, provider, kind, body, attribution, receivedAt);
        public WayPoint.Core.Recording.RealRow? LoadReal(string flightId, string kind) => inner.LoadReal(flightId, kind);
        public int PurgeReal(DateTimeOffset now) => inner.PurgeReal(now);
        public bool RebuildOnce() => inner.RebuildOnce();
        public void SaveTwin(string flightId, WayPoint.Core.Recording.TwinRecord twin) => inner.SaveTwin(flightId, twin);
        public WayPoint.Core.Recording.TwinRecord? LoadTwin(string flightId) => inner.LoadTwin(flightId);
        public WayPoint.Core.Recording.ApproachRecord? LoadApproach(string flightId) => inner.LoadApproach(flightId);
        public void SaveApproach(string flightId, WayPoint.Core.Recording.ApproachRecord approach) => inner.SaveApproach(flightId, approach);
        public WayPoint.Core.Recording.BriefingRecord? LoadBriefing(string flightId) => inner.LoadBriefing(flightId);
        public void SaveBriefing(string flightId, WayPoint.Core.Recording.BriefingRecord briefing) => inner.SaveBriefing(flightId, briefing);
        public IReadOnlyList<string> TwinsAwaitingFull(DateTimeOffset since) => inner.TwinsAwaitingFull(since);
        public void SaveCall(string provider, string call, int credits, DateTimeOffset at) => inner.SaveCall(provider, call, credits, at);
        public int CreditsBetween(string provider, DateTimeOffset from, DateTimeOffset to) => inner.CreditsBetween(provider, from, to);
        public int CallsBetween(string provider, DateTimeOffset from, DateTimeOffset to) => inner.CallsBetween(provider, from, to);
        public DateTimeOffset? HeldUntil(string provider) => inner.HeldUntil(provider);
        public void Hold(string provider, DateTimeOffset until) => inner.Hold(provider, until);
        public void Unhold(string provider) => inner.Unhold(provider);
        public void Dispose() { }
    }

    [Fact]
    public void A_failed_metrics_write_changes_nothing()
    {
        using var store = QuickStore.Open(_folder.Db);
        List<string> log = [];
        var session = new FlightSession(new FlightRecorder(new NoMetrics(store)), new StageRules(), new SessionRules(), log: log.Add, plugins: SimBriefPlugged.Quiet);
        foreach (var signal in Flown.Fixture(Approach).Signals())
        {
            session.Handle(signal);
            if (session.Snapshot(signal.At).Flight is { Status: FlightStatus.Completed }) break;
        }
        var flight = session.Snapshot(At(3000)).Flight!;
        Assert.Equal(FlightStatus.Completed, flight.Status);
        Assert.Equal(FlightStatus.Completed, store.Load(flight.Id)!.Status);
        Assert.NotEmpty(log);
        Assert.Equal(150, Debrief(session, flight.Id).Metrics["landing.rate"].Value!.Value, 0);
        Assert.Empty(store.LoadMetrics(flight.Id));
    }

    [Fact]
    public void Earlier_flights_on_the_type_count_by_code_else_by_title_completed_ones_of_the_source_only()
    {
        using var store = QuickStore.Open(_folder.Db);
        Store(store, "code", 1, type: "XTWN", title: "Another paint");
        Store(store, "other-code", 2, type: "XTRI");
        Store(store, "title", 3);
        Store(store, "other-title", 4, title: "Example Trijet");
        Store(store, "replay", 5, source: "replay", type: "XTWN");
        Store(store, "incomplete", 6, status: FlightStatus.Incomplete, type: "XTWN");
        Store(store, "tonight", 0, type: "XTWN");

        var debrief = Debrief(Session(store), "tonight");

        Assert.Equal(("XTWN", 3), (debrief.Type!.Name, debrief.Type.Number));
        Assert.Equal("partsOnly", debrief.Landing!.State);
        Assert.Null(debrief.First);
    }

    [Fact]
    public void The_fourth_flight_on_a_type_has_a_number_and_an_old_debrief_stays_as_it_was()
    {
        using var store = QuickStore.Open(_folder.Db);
        for (var day = 3; day >= 1; day--) Store(store, "f" + day, day);
        var session = Session(store);
        var before = Json(Debrief(session, "f1"));
        Store(store, "tonight", 0);

        var debrief = Debrief(session, "tonight");
        Assert.Equal(("scored", 4), (debrief.Landing!.State, debrief.Type!.Number));
        Assert.NotNull(debrief.Landing.Number);
        Assert.Equal(("draft 3", 100d, 300d), (debrief.Method, debrief.Band!.From, debrief.Band.To));
        Assert.Equal(["inBand", "slowEarlier"], debrief.Notes.Select(n => n.Topic));
        Assert.Equal(before, Json(Debrief(session, "f1")));
    }

    [Fact]
    public void A_muted_topic_leaves_the_numbers()
    {
        using var store = QuickStore.Open(_folder.Db);
        for (var day = 3; day >= 1; day--) Store(store, "f" + day, day);
        Store(store, "tonight", 0);
        var session = Session(store);
        var before = Debrief(session, "tonight");
        Assert.Equal(["inBand", "slowEarlier"], before.Notes.Select(n => n.Topic));

        store.SaveCoaching("mute", [new("mute", "slowEarlier", At(0), At(3000 + 60), null, null)]);
        var muted = Debrief(session, "tonight");
        Assert.Equal(["inBand"], muted.Notes.Select(n => n.Topic));
        Assert.Equal(Json(before with { Notes = [] }), Json(muted with { Notes = [] }));
        // It ends on time.
        Assert.Equal(["inBand", "slowEarlier"], session.Debrief("tonight", At(3000 + 60)).Debrief!.Notes.Select(n => n.Topic));
        // And for good stays.
        store.SaveCoaching("mute", [new("mute", "slowEarlier", At(0), null, null, null)]);
        Assert.Equal(["inBand"], session.Debrief("tonight", At(3e9)).Debrief!.Notes.Select(n => n.Topic));
    }

    [Fact]
    public void A_rejected_take_off_and_an_emergency_are_facts_of_the_debrief_and_change_no_score_no_note_and_no_goal()
    {
        var rows = Flown.From(Approach).Rows;
        var (began, ended) = (rows[100].At, rows[140].At);
        EventRow Event(int seq, RejectedRoll roll, int segment = 0) => new(seq, ended.AddSeconds(seq), EventKind.TakeOffRejected, roll.ToDetail(), segment);
        IReadOnlyList<EventRow> events = [Event(0, new(began, 143.4, "Runway 27", "XEXA")), Event(1, new(null, 90, null, null)), Event(2, new(began, 80, null, null), 1)];

        (DebriefView Debrief, string Home) Told(IReadOnlyList<EventRow>? kept, Func<SimSample, SimSample>? change = null, Func<int, bool>? keeps = null, IReadOnlyList<Emergency>? emergencies = null)
        {
            using var folder = new TempFolder();
            using var store = QuickStore.Open(folder.Db);
            for (var day = 9; day >= 1; day--) Store(store, "f" + day, day);
            Store(store, "a", 0, events: kept, change: change, keeps: keeps, emergencies: emergencies);
            var session = Session(store);
            Assert.Equal(CommandResult.Ok, session.SaveGoals([new("stable")], "", At(3000), TimeZoneInfo.Utc).Result);
            return (Debrief(session, "a"), Json(session.Insights(At(3000), TimeZoneInfo.Utc).View));
        }
        var (without, with) = (Told(null), Told(events));
        var called = Told(null, emergencies: [new(began, ended, EmergencyBy.Network)]);
        Assert.Equal([new(began, ended, EmergencyBy.Network)], called.Debrief.Emergencies!);
        Assert.Equal((Json(without.Debrief), without.Home), (Json(called.Debrief with { Emergencies = null }), called.Home));
        Assert.Null(without.Debrief.Rejected);
        Assert.Equal([new(ended, 143.4, "Runway 27"), new(ended.AddSeconds(1), null, null)], with.Debrief.Rejected!);
        Assert.Equal(Json(without.Debrief), Json(with.Debrief with { Rejected = null }));
        Assert.Equal(without.Home, with.Home);
        // One second of the roll was not read: it may have been faster then.
        var second = 0;
        Assert.Null(Told(events, s => second++ == 120 ? s with { GroundSpeedKt = null } : s).Debrief.Rejected![0].TopKt);
        Assert.Null(Told(events, keeps: i => i is < 118 or > 121).Debrief.Rejected![0].TopKt);
        Assert.Null(Told(events, keeps: i => i is < 137 or > 140).Debrief.Rejected![0].TopKt);
    }

    [Theory]
    [InlineData(-20.965, "XEXB")]
    [InlineData(-19.0, null)]
    public void The_first_flight_of_all_says_where_it_landed_only_when_it_stopped_there(double destination, string? landedAt)
    {
        using var store = QuickStore.Open(_folder.Db);
        Store(store, "a", 0);
        var raw = Plans.Text("matching.json").Replace("\"-20.965000\"", $"\"{destination.ToString(System.Globalization.CultureInfo.InvariantCulture)}\"");
        store.SavePlan("a", new("1", null, At(0), At(0), raw));
        var first = Debrief(Session(store), "a").First!;
        Assert.Equal((landedAt, "XX-EXA", false), (first.LandedAt, first.Registration, first.Connected));
    }

    /// <summary>It stands where its plan's destination is.</summary>
    [Theory]
    [InlineData(EndKind.Arrived, "XEXB", "XEXB", true)]
    [InlineData(EndKind.NotKnown, null, "XEXB", true)]
    [InlineData(EndKind.Returned, "XEXC", null, true)]
    [InlineData(EndKind.Diverted, "XEXD", null, true)]
    [InlineData(EndKind.AwayFromAirport, null, null, true)]
    [InlineData(EndKind.StoppedAfterLanding, "XEXB", null, false)]
    [InlineData(EndKind.StoppedInFlight, null, null, false)]
    public void The_first_flight_of_all_landed_where_it_was_judged_to_end_and_a_stopped_one_is_no_first(EndKind kind, string? airport, string? landedAt, bool first)
    {
        using var store = QuickStore.Open(_folder.Db);
        Store(store, "a", 0, status: first ? FlightStatus.Completed : FlightStatus.Incomplete);
        store.SavePlan("a", new("1", null, At(0), At(0), Plans.Text("matching.json")));
        var flight = store.Load("a")!;
        flight.State.End = new(kind, true, airport, SaidBy.WayPoint, SaidBy.Pilot, null, null);
        store.Save(new(flight, [], [], []));
        var debrief = Debrief(Session(store), "a");
        Assert.Equal((first, landedAt), (debrief.First is not null, debrief.First?.LandedAt));
        Assert.Equal((first, first), (debrief.Landing is not null, debrief.Flight is not null));
    }

    [Theory]
    [InlineData(1, null)]
    [InlineData(2, null)]
    [InlineData(1, "noFlaps")]
    public void A_handle_that_never_moved_is_not_drawn_whatever_spoils_the_approach(double simRate, string? without)
    {
        using var store = QuickStore.Open(_folder.Db);
        Store(store, "a", 0, change: s => s with
        {
            FlapsIndex = without is null ? 0 : null, GearDown = true, SimRate = s.OnGround == false ? simRate : 1,
        });
        var approach = Debrief(Session(store), "a").Approach!;
        Assert.All(approach.Points, p => Assert.Equal((null, null), ((int?)p.Flaps, (bool?)p.GearDown)));
        Assert.Equal((without is null ? "neverMoved" : "notRecorded", "neverMoved"), (approach.FlapsReason, approach.GearReason));
    }

    [Fact]
    public void The_approach_is_drawn_from_the_recorded_samples_with_the_gates_kept()
    {
        using var store = QuickStore.Open(_folder.Db);
        Store(store, "a", 0);
        var approach = Debrief(Session(store), "a").Approach!;
        Assert.Null(approach.Reason);
        Assert.Equal((null, null), (approach.FlapsReason, approach.GearReason));
        Assert.Contains(approach.Points, p => p.Flaps > 0);
        Assert.InRange(approach.Points.Count, 50, 120);
        Assert.Equal((0d, 0d), (approach.Points[^1].DistanceNm, approach.Points[^1].HeightFt));
        Assert.Equal(150, approach.TouchdownRateFpm!.Value, 0);
        Assert.Contains(approach.Points, p => p.HeightFt is <= 1000 and > 985);
        Assert.Contains(approach.Points, p => p.HeightFt is <= 500 and > 485);
    }
}
