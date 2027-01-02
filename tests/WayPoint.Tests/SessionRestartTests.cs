using WayPoint.Tests.Plugins;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

public sealed class SessionRestartTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private Rig? _rig;

    public void Dispose()
    {
        _rig?.Dispose();
        _folder.Dispose();
    }

    /// <summary>Records into the cruise, stops the program and starts it again.</summary>
    private Rig StopInCruise()
    {
        var first = new Rig(_folder);
        first.Connect().Parked().Taxi().Climb(90).Level(310, 7500);
        Assert.Equal(S.Cruise, first.Now.Stage.Id);
        first.Session.Shutdown(At(first.T));
        first.Dispose();
        return Start(first.T + 60);
    }

    private Rig Start(int t)
    {
        _rig?.Dispose();
        return _rig = new Rig(_folder) { T = t };
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void A_file_with_the_import_ask_opens_without_it_and_keeps_its_row_and_event(bool moved, bool closed)
    {
        string id;
        using (var first = new Rig(_folder, Plans.Setup))
        {
            first.Connect();
            Assert.Equal(CommandResult.Ok, first.Session.Start(Plans.Start(Tools.SimBriefOffline), At(first.T)));
            first.Session.BeginStarts(At(first.T), TimeSpan.Zero);
            first.Parked();
            if (moved) first.Taxi();
            id = first.Id;
            first.Session.Shutdown(At(first.T));
            first.Query($"INSERT INTO asks VALUES ('{id}','importPlan','seen',1000,{(closed ? "2000,'seen','Any2GSX has tonight''s plan.'" : "NULL,NULL,NULL")})");
            if (closed)
                first.Query($$"""INSERT INTO events VALUES ('{{id}}',900,2000,'AskSeen','{"ask":"importPlan"}',0)""");
        }
        List<object?[]> Rows(Rig rig) => rig.Query($"SELECT * FROM asks WHERE flight_id='{id}' AND id='importPlan'");
        long Events(Rig rig) => rig.Count($"events WHERE flight_id='{id}' AND detail LIKE '%importPlan%'");

        using var after = new Rig(_folder, Plans.Setup) { T = 100 };
        var rows = Rows(after);
        Assert.Single(rows);
        after.Connect();
        if (moved) Assert.Equal(CommandResult.Ok, after.Session.Resume(id, At(after.T)));
        after.Parked(10);

        var flight = after.Now.Flight!;
        Assert.Equal((id, FlightStatus.Open), (flight.Id, flight.Status));
        Assert.Contains(flight.Asks!, a => a.Id == "makePlan");
        Assert.DoesNotContain(flight.Asks!, a => a.Id == "importPlan");
        // A change that rewrites the rows.
        Assert.Equal(CommandResult.Ok, after.Session.SkipAsk(id, AskId.MakePlan, At(after.T)));
        after.Parked();
        after.Session.Shutdown(At(after.T));
        Assert.Equal(rows[0], Rows(after)[0]);
        Assert.Equal(closed ? 1 : 0, Events(after));
    }

    [Theory]
    [InlineData("started")]
    [InlineData("planPicked")]
    [InlineData("engines")]
    [InlineData("loadedAfterStart")]
    public void A_cancelled_flight_is_gone_after_a_restart(string how)
    {
        var rig = new Rig(_folder);
        if (how != "started") rig.Connect().Parked();
        Assert.Equal(CommandResult.Ok, rig.Session.Start(new StartRequest("justFly", "XEXA", "XEXB"), At(rig.T)));
        var id = rig.Id;
        if (how == "planPicked") rig.Store.SavePlan(id, new("1", null, At(0), At(1), "{}"));
        if (how == "engines") rig.Run(6, _ => Ground(0, true));
        if (how == "loadedAfterStart") rig.Load().Parked();
        Assert.Equal(id, rig.Id);

        Assert.Equal(CommandResult.Ok, rig.Session.Cancel(id, At(rig.T)));

        foreach (var table in new[] { "track_samples", "stage_changes", "events", "plans", "external", "checks", "asks" })
            if (rig.Query($"SELECT name FROM sqlite_master WHERE name = '{table}'").Count > 0)
                Assert.Equal(0, rig.Count($"{table} WHERE flight_id = '{id}'"));
        Assert.Equal(0, rig.Count($"flights WHERE id = '{id}'"));
        rig.Session.Shutdown(At(rig.T));
        rig.Dispose();
        var after = Start(rig.T + 60);
        Assert.Null(after.Now.Flight);
        Assert.Empty(after.Now.Recent!);
    }

    [Fact]
    public void A_cancel_the_file_refuses_leaves_the_flight_as_it_was()
    {
        using var store = FlightStore.Open(_folder.Db);
        var broken = new Breakable(store) { DiscardFails = true };
        var session = new FlightSession(new FlightRecorder(broken), new StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);
        Assert.Equal(CommandResult.Ok, session.Start(new StartRequest("justFly", "XEXA", "XEXB"), At(0)));
        var id = session.FlightId!;
        var before = System.Text.Json.JsonSerializer.Serialize(session.Snapshot(At(1)), Snapshot.Json);
        var generation = session.Generation;

        Assert.Equal(CommandResult.StoreUnavailable, session.Cancel(id, At(1)));

        Assert.Equal(before, System.Text.Json.JsonSerializer.Serialize(session.Snapshot(At(1)), Snapshot.Json));
        Assert.Equal(generation, session.Generation);
        broken.DiscardFails = false;
        Assert.Equal(CommandResult.Ok, session.Cancel(id, At(2)));
        Assert.Null(store.Load(id));
    }

    [Fact]
    public void A_restart_asks_with_the_last_saved_time()
    {
        var rig = StopInCruise();
        var i = rig.Now.Flight!.Interruption!;
        Assert.Equal((InterruptionCause.CoreRestart, At(rig.T - 60), S.Cruise, EndEffect.Nothing), (i.Cause, i.At, i.StageBefore, i.OnEnd));
    }

    /// <summary>The version before kept the last level of the cruise alone.</summary>
    [Fact]
    public void A_flight_saved_in_a_descent_that_was_a_change_of_level_is_in_cruise_again_and_keeps_its_rows()
    {
        var first = new Rig(_folder);
        first.Connect().Parked().Taxi().Climb(560).Level(200, 20000);
        var from = first.T;
        first.Run(60, t => Air(20000 - (t - from) * 35, t, 5000)).Level(60, 18000);
        Assert.Equal(S.Descent, first.Now.Stage.Id);
        first.Session.Shutdown(At(first.T));
        first.Dispose();
        Value("UPDATE flights SET detector_state = json_remove(detector_state, '$.Detector.Held', '$.Detector.Top', '$.Detector.Below', '$.Detector.Leaving') RETURNING 1");

        var rig = Start(first.T + 60);
        var before = rig.Store.Load(rig.Id)!.Stages;
        rig.Connect().Level(100, 18000);
        Assert.Equal(CommandResult.Ok, rig.Session.Resume(rig.Id, At(rig.T)));
        Assert.Equal(S.Descent, rig.Now.Stage.Id);
        rig.Level(30, 18000);
        Assert.Equal(new StageView(S.Cruise, null, null), rig.Now.Stage);
        Assert.Equal([(S.Prepare, false), (S.TaxiOut, false), (S.Climb, false), (S.Cruise, false)], rig.Now.Flight!.Stages.Select(s => (s.Id, s.Repeat)));
        var after = rig.Store.Load(rig.Id)!.Stages;
        Assert.Equal(before, after.SkipLast(1));
        Assert.Equal((S.Descent, S.Cruise), (after[^2].Stage, after[^1].Stage));
    }

    [Fact]
    public void Resume_keeps_the_samples_since_and_the_flight_completes()
    {
        var rig = StopInCruise();
        rig.Connect().Level(30, 7500);
        Assert.Equal(S.Cruise, rig.Now.Stage.Id);
        Assert.NotNull(rig.Now.Flight!.Interruption!.RecordingSince);
        Assert.Equal(CommandResult.Ok, rig.Session.Resume(rig.Id, At(rig.T)));
        rig.Land(rig.T * 0.001 - 25);
        Assert.Equal(FlightStatus.Completed, rig.Now.Flight!.Status);
        Assert.InRange(rig.Count("track_samples"), 460, 466);
    }

    [Fact]
    public void End_drops_only_unconfirmed()
    {
        var rig = StopInCruise();
        var confirmed = rig.Count("track_samples");
        rig.Connect().Level(30, 7500);
        Assert.Equal(EndEffect.Dropped, rig.Now.Flight!.Interruption!.OnEnd);
        var id = rig.Id;

        Assert.Equal(CommandResult.Ok, rig.Session.EndAsIncomplete(id, At(rig.T)));

        Assert.Equal(confirmed, rig.Count("track_samples"));
        var row = rig.Query("SELECT status, ended_at = interrupted_at FROM flights")[0];
        Assert.Equal(["incomplete", 1L], row);
        Assert.Null(rig.Now.Flight);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_flight_ended_as_incomplete_is_in_the_logbook_as_one_that_was_stopped(bool landed)
    {
        var first = new Rig(_folder);
        first.Connect().Parked().Taxi().Climb(90).Level(310, 7500);
        if (landed) first.Run(10, _ => Ground(30, true, lon: first.T * 0.001 - 25));
        first.Session.Shutdown(At(first.T));
        first.Dispose();
        var rig = Start(first.T + 60);
        Assert.Equal(landed, rig.Now.Flight!.Interruption!.LandedAt is not null);
        var id = rig.Id;

        Assert.Equal(CommandResult.Ok, rig.Session.EndAsIncomplete(id, At(rig.T)));

        var ended = new EndedView(landed ? EndKind.StoppedAfterLanding : EndKind.StoppedInFlight, null);
        var debrief = rig.Session.Debrief(id, At(rig.T)).Debrief!;
        Assert.Equal((ended, landed), (debrief.Ended, debrief.Figures.LandedAt is not null));
        Assert.Equal((CommandResult.Ok, false), rig.Session.FillBook(10));
        var (result, book) = rig.Session.Insights(At(rig.T), TimeZoneInfo.Utc);
        Assert.Equal((CommandResult.Ok, 0, 0), (result, book!.Flights, book.Logbook.Count));
        Assert.Equal((ended, null, null), (book.Stopped!.Single().Row.Ended, debrief.Landing, debrief.Flight));
    }

    private static ShownQuestion Shown(InterruptionView i) => new(
        i.At, i.OnEnd, i.RecordingSince, i.KeptSince, i.KeptFlights, i.DroppedSince, i.ResumeWaits, i.ResumeSplits);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_answer_to_what_has_changed_since_it_was_read_does_nothing(bool end)
    {
        var rig = StopInCruise();
        var shown = Shown(rig.Now.Flight!.Interruption!);
        rig.Connect().Level(5, 7500);
        var events = rig.Count("events");

        var result = end ? rig.Session.EndAsIncomplete(rig.Id, At(rig.T), shown) : rig.Session.Resume(rig.Id, At(rig.T), shown);

        Assert.Equal(CommandResult.QuestionChanged, result);
        Assert.Equal((FlightStatus.Interrupted, events), (rig.Now.Flight!.Status, rig.Count("events")));
        shown = Shown(rig.Now.Flight.Interruption!);
        Assert.Equal(CommandResult.Ok,
            end ? rig.Session.EndAsIncomplete(rig.Id, At(rig.T), shown) : rig.Session.Resume(rig.Id, At(rig.T), shown));
    }

    [Fact]
    public void Resume_says_whether_it_waits()
    {
        var rig = StopInCruise();
        Assert.True(rig.Now.Flight!.Interruption!.ResumeWaits);
        rig.Connect().Level(5, 7500);
        Assert.False(rig.Now.Flight!.Interruption!.ResumeWaits);
    }

    [Fact]
    public void A_landing_under_the_question_is_not_among_what_End_keeps()
    {
        var rig = StopInCruise();
        var before = rig.Now.Flight!.Interruption!;
        rig.Connect().Level(30, 7500);
        rig.Land(rig.T * 0.001 - 25);

        var now = rig.Now.Flight!;

        Assert.NotNull(now.Figures.LandedAt);
        Assert.Null(now.Interruption!.LandedAt);
        Assert.Equal((before.OffBlocksAt, before.FirstStage), (now.Interruption.OffBlocksAt, now.Interruption.FirstStage));
        Assert.NotNull(before.OffBlocksAt);
    }

    [Fact]
    public void No_new_flight_in_mid_air_after_End()
    {
        var rig = StopInCruise();
        rig.Connect().Level(5, 7500);
        rig.Session.EndAsIncomplete(rig.Id, At(rig.T));
        rig.Level(20, 7500);
        Assert.Null(rig.Now.Flight);
        Assert.Equal("notRecording", rig.Now.Stage.Reason);
        rig.Load().Level(5, 7500);
        Assert.NotNull(rig.Now.Flight);
    }

    [Fact]
    public void A_second_restart_keeps_the_first_interruption()
    {
        var rig = StopInCruise();
        var at = rig.Now.Flight!.Interruption!.At;
        rig.Connect().Level(30, 7500);
        rig.Session.Shutdown(At(rig.T));
        rig = Start(rig.T + 60);
        Assert.Equal(at, rig.Now.Flight!.Interruption!.At);
    }

    [Fact]
    public void Second_answer_is_refused()
    {
        var rig = StopInCruise();
        var id = rig.Id;
        rig.Session.EndAsIncomplete(id, At(rig.T));
        var rows = rig.Count("events");
        Assert.Equal(CommandResult.NotInterrupted, rig.Session.Resume(id, At(rig.T)));
        Assert.Equal(CommandResult.NotInterrupted, rig.Session.EndAsIncomplete(id, At(rig.T)));
        Assert.Equal(rows, rig.Count("events"));
    }

    [Fact]
    public void A_waiting_resume_survives_no_restart_and_can_still_be_ended()
    {
        var rig = StopInCruise();
        rig.Session.Resume(rig.Id, At(rig.T));
        Assert.True(rig.Now.Flight!.Interruption!.ResumeWaiting);
        rig = Start(rig.T + 5);
        Assert.False(rig.Now.Flight!.Interruption!.ResumeWaiting);
        rig.Session.Resume(rig.Id, At(rig.T));
        Assert.Equal(CommandResult.Ok, rig.Session.EndAsIncomplete(rig.Id, At(rig.T)));
    }

    [Fact]
    public void The_initial_load_in_mid_air_keeps_the_restored_stage()
    {
        var rig = StopInCruise();
        rig.Connect().Level(2, 7500);
        Assert.Equal(S.Cruise, rig.Now.Stage.Id);
    }

    [Fact]
    public void Landing_before_the_answer_stops_recording_and_resume_completes()
    {
        var rig = StopInCruise();
        rig.Connect();
        rig.Land(rig.T * 0.001 - 25);
        var samples = rig.Count("track_samples");
        rig.Parked(30);
        Assert.Equal(FlightStatus.Interrupted, rig.Now.Flight!.Status);
        Assert.False(rig.Now.Flight!.Interruption!.ResumeSplits); // Landed, with no later flight.
        rig.Session.Resume(rig.Id, At(rig.T));
        Assert.Equal(FlightStatus.Completed, rig.Now.Flight!.Status);
        Assert.Equal(samples, rig.Count("track_samples"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_flight_loaded_after_the_old_one_landed_is_recorded_after_End(bool sameRunLoad)
    {
        var rig = StopInCruise();
        rig.Connect();
        rig.Land(rig.T * 0.001 - 25);
        var old = rig.Id;
        if (sameRunLoad) rig.Load();
        else rig.Close().Connect();
        rig.Run(5, _ => Ground(10, true, 10, 10));

        rig.Session.EndAsIncomplete(old, At(rig.T));
        rig.Run(5, _ => Ground(10, true, 10, 10));

        Assert.NotNull(rig.Now.Flight);
        Assert.NotEqual(old, rig.Id);
    }

    [Fact]
    public void Another_aircraft_parked_far_away_after_a_restart_is_no_landing()
    {
        var rig = StopInCruise();
        rig.Connect().Run(20, _ => Ground(lat: 30, lon: 30));
        var flight = rig.Now.Flight!;
        Assert.DoesNotContain(flight.Stages, e => e.Id is S.TaxiIn or S.OnStand);
        rig.Session.Resume(rig.Id, At(rig.T));
        Assert.NotEqual(FlightStatus.Completed, rig.Now.Flight!.Status);
    }

    [Fact]
    public void Parked_near_the_last_position_after_a_restart_reads_as_landed()
    {
        var rig = StopInCruise();
        var lon = rig.T * 0.001 - 25;
        rig.Connect().Run(20, _ => Ground(lon: lon));
        rig.Session.Resume(rig.Id, At(rig.T));
        Assert.Equal(FlightStatus.Completed, rig.Now.Flight!.Status);
    }

    private static SimSample Landed(double lon, double speed = 0) =>
        Ground(speed, speed > 0, lon: lon) with { TouchdownVelocityFps = 5, TouchdownPitchDeg = 3, TouchdownBankDeg = 1, PeakG = 1.6 };

    /// <summary>In the cruise, then either stopped with Resume pressed before the sim is read again, or loaded on the ground near.</summary>
    private Rig LandingUnseen(bool restart, Func<int, SimSample> then)
    {
        if (restart)
        {
            var rig = StopInCruise();
            Assert.Equal(CommandResult.Ok, rig.Session.Resume(rig.Id, At(rig.T)));
            return rig.Connect().Run(1, then);
        }
        _rig = new Rig(_folder);
        _rig.Connect().Parked().Taxi().Climb(90).Level(310, 7500).Load().Run(10, then);
        Assert.Equal(CommandResult.Ok, _rig.Session.Resume(_rig.Id, At(_rig.T)));
        return _rig;
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void A_flight_whose_landing_nobody_saw_ends_and_nothing_is_made_up_about_it(bool restart, bool taxis)
    {
        const double there = -24.5;
        var rig = LandingUnseen(restart, _ => Landed(there, taxis ? 10 : 0));
        Assert.Equal((FlightStatus.Open, null), (rig.Now.Flight!.Status, rig.Now.Stage.Id));
        if (taxis)
        {
            rig.Run(6, _ => Landed(there, 10));
            Assert.Equal((S.TaxiIn, null), (rig.Now.Stage.Id, rig.Now.Stage.Since));
        }
        var parkedFrom = rig.T;
        rig.Run(8, _ => Landed(there));

        var flight = rig.Now.Flight!;
        Assert.Equal((FlightStatus.Completed, S.OnStand), (flight.Status, rig.Now.Stage.Id));
        Assert.Equal((null, null), (flight.Figures.LandedAt, flight.Figures.Touchdown));
        Assert.Equal(taxis ? At(parkedFrom) : null, flight.Figures.OnBlocksAt);
        Assert.Equal([["inferred", DBNull.Value]], rig.Query("SELECT basis, at FROM stage_changes WHERE stage = 'taxiIn'"));
        Assert.DoesNotContain(flight.Alerts ?? [], a => a.Kind == WayPoint.Core.Notifications.ToastKind.Landing);

        var debrief = rig.Session.Debrief(flight.Id, At(rig.T)).Debrief!;
        var landing = debrief.Metrics.Where(m => m.Key.StartsWith("landing.", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(landing);
        Assert.All(landing, m => Assert.Null(m.Value.Value));
        Assert.Null(debrief.Landing?.Number);
        Assert.Equal((CommandResult.Ok, false), rig.Session.FillBook(10));
        var row = Assert.Single(rig.Session.Insights(At(rig.T), TimeZoneInfo.Utc).View!.Logbook);
        Assert.Equal((null, null, null), (row.Rate, row.G, row.Word));
    }

    [Theory]
    [InlineData("back at the departure")]
    [InlineData("still in the air")]
    [InlineData("paused")]
    [InlineData("another load")]
    [InlineData("where the sim holds it while it loads")]
    [InlineData("no position")]
    public void What_shows_no_landing_does_not_end_a_flight_taken_up_again(string what)
    {
        const double there = -24.5;
        var rig = LandingUnseen(true, t => what switch
        {
            "back at the departure" => Ground(),
            "still in the air" => Air(3000, t, 3000) with { Longitude = there + t * 0.001 },
            _ => Ground(lon: there),
        });
        switch (what)
        {
            case "back at the departure": rig.Parked(60).Run(60, _ => Ground(10, true)); break;
            case "still in the air": rig.Run(60, t => Air(3000, t, 3000) with { Longitude = there + t * 0.001 }); break;
            case "paused": rig.Pause(1).Run(60, _ => Ground(lon: there)); break;
            case "another load": rig.Load().Run(60, _ => Ground(lon: there)); break;
            case "no position": rig.Run(60, _ => Ground() with { Latitude = null, Longitude = null }); break;
            default: rig.Run(60, _ => Ground(lat: 0, lon: 90.0003)); break;
        }
        Assert.NotEqual(FlightStatus.Completed, rig.Now.Flight!.Status);
        Assert.Equal(0, rig.Count("stage_changes WHERE stage IN ('taxiIn', 'onStand')"));
    }

    [Fact]
    public void A_flight_that_never_flew_is_not_landed_by_standing_elsewhere_after_a_restart()
    {
        var first = new Rig(_folder);
        first.Connect().Parked().Taxi(30);
        first.Session.Shutdown(At(first.T));
        first.Dispose();
        var rig = Start(first.T + 60);
        Assert.Equal(CommandResult.Ok, rig.Session.Resume(rig.Id, At(rig.T)));
        rig.Connect().Run(60, _ => Ground(lon: -23));
        Assert.NotEqual(FlightStatus.Completed, rig.Now.Flight!.Status);
        Assert.Equal(0, rig.Count("stage_changes WHERE stage IN ('taxiIn', 'onStand')"));
    }

    [Fact]
    public void Resume_is_complete_in_the_file_as_soon_as_the_store_call_returns()
    {
        var rig = StopInCruise();
        rig.Connect().Level(30, 7500);
        var id = rig.Id;
        using var copy = new TempFolder();
        rig.Recorder.Flush(At(rig.T));
        var store = new CrashAfterResume(rig.Store, () => File.Copy(_folder.Db, copy.Db, true));
        var session = new FlightSession(new FlightRecorder(store), new WayPoint.Core.Stages.StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);
        session.Handle(new SimConnected(At(rig.T), "MSFS 2024"));
        session.Handle(new SimSampled(At(rig.T), Air(7500, rig.T)));
        Assert.Equal(CommandResult.Ok, session.Resume(id, At(rig.T)));

        using var reopened = FlightStore.Open(copy.Db);
        var saved = reopened.LoadUnfinished()!;
        Assert.Equal((FlightStatus.Open, 0, null, null), (saved.Status, saved.State.Segment, saved.State.RecordingSince, saved.State.SegmentCause));
    }

    private sealed class CrashAfterResume(IFlightStore inner, Action copy) : IFlightStore
    {
        public StoredFlight? Load(string id) => inner.Load(id);
        public IReadOnlyList<RecentFlight> LoadRecent(int count) => inner.LoadRecent(count);
        public IReadOnlyList<StoredFlight> LoadNewest(string source, int count, bool completedOnly = false) => inner.LoadNewest(source, count, completedOnly);
        public IReadOnlyList<AirportSeen> LoadAirports(string source, IReadOnlyList<string>? flightIds = null) => inner.LoadAirports(source, flightIds);
        public StoredFlight? LoadUnfinished() => inner.LoadUnfinished();
        public IReadOnlyList<TrackRow> LoadTrack(string id) => inner.LoadTrack(id);
        public void Save(FlightBatch batch) => inner.Save(batch);
        public void RequestResume(string id, DateTimeOffset at) => inner.RequestResume(id, at);
        public void Resume(ResumeBatch batch)
        {
            inner.Resume(batch);
            copy();
        }
        public void EndAsIncomplete(string id, IReadOnlyList<SplitFlight> kept) => inner.EndAsIncomplete(id, kept);
        public void Cancel(string id, CancelledFlight cancelled) => inner.Cancel(id, cancelled);
        public IReadOnlyList<CancelledFlight> LoadCancelled() => inner.LoadCancelled();
        public void Discard(string id) => inner.Discard(id);
        public void SavePlan(string flightId, PlanRecord plan) => inner.SavePlan(flightId, plan);
        public PlanRecord? LoadPlan(string flightId) => inner.LoadPlan(flightId);
        public NetworkRows LoadNetwork(string flightId) => inner.LoadNetwork(flightId);
        public IReadOnlyList<EventRow> LoadEvents(string id) => inner.LoadEvents(id);
        public IReadOnlyList<WayPoint.Core.Insights.Metric> LoadMetrics(string flightId) => inner.LoadMetrics(flightId);
        public void SaveMetrics(string flightId, IReadOnlyList<WayPoint.Core.Insights.Metric> metrics) => inner.SaveMetrics(flightId, metrics);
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
    public void An_earlier_clock_after_a_restart_still_saves()
    {
        var rig = StopInCruise();
        rig.T -= 3600;
        var before = rig.Count("track_samples");
        rig.Connect().Level(30, 7500);
        Assert.True(rig.Count("track_samples") > before);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [InlineData(true, 3)]
    public void A_locked_file_is_opened_later_and_the_question_appears(bool flyMeanwhile, int away = 60)
    {
        var first = new Rig(_folder);
        first.Connect().Parked().Taxi().Climb(200);
        var old = first.Id;
        first.Session.Shutdown(At(first.T));
        first.Dispose();

        using var locker = Lock(_folder.Db);
        using var store = new ReopeningStore(() => FlightStore.Open(_folder.Db));
        var t = first.T + away;
        Assert.False(store.TryOpen(At(t)));
        var session = new FlightSession(new FlightRecorder(store), new WayPoint.Core.Stages.StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);
        session.Handle(new SimConnected(At(t), "MSFS 2024"));
        session.Handle(new SimRunning(At(t), true));
        if (flyMeanwhile)
            for (var i = 0; i < 5; i++) session.Handle(new SimSampled(At(t + i), Ground(10, true, 10, 10 + i * 1e-5)));
        Assert.Equal((RecorderState.Failed, "store-unavailable"),
            (session.Snapshot(At(t)).Recorder.State, session.Snapshot(At(t)).Recorder.Problem));

        locker.Dispose();
        session.Tick(At(t + 30));

        var snapshot = session.Snapshot(At(t + 30));
        Assert.Null(snapshot.Recorder.Problem);
        Assert.Equal((old, FlightStatus.Interrupted), (snapshot.Flight!.Id, snapshot.Flight.Status));
        Assert.Equal(flyMeanwhile ? EndEffect.NewFlight : EndEffect.Nothing, snapshot.Flight.Interruption!.OnEnd);
        if (!flyMeanwhile) return;
        Assert.Equal((At(first.T - 1), At(t)), store.Load(old)!.Gaps.Select(g => (g.From, g.To)).Single());
        Assert.Equal(CommandResult.Ok, session.EndAsIncomplete(old, At(t + 31)));
        var next = session.Snapshot(At(t + 31)).Flight!;
        using var check = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_folder.Db};Pooling=False");
        check.Open();
        using var command = check.CreateCommand();
        command.CommandText = $"SELECT count(*) FROM track_samples WHERE flight_id = '{next.Id}'";
        Assert.Equal(5L, command.ExecuteScalar());
    }

    [Fact]
    public void A_newer_file_is_not_tried_again()
    {
        var attempts = 0;
        using var store = new ReopeningStore(() =>
        {
            attempts++;
            throw new StoreException("store-newer", "newer");
        });
        store.TryOpen(At(0));
        store.TryOpen(At(100));
        Assert.Equal((1, "store-newer"), (attempts, store.Problem));
    }

    private static Microsoft.Data.Sqlite.SqliteConnection Lock(string path)
    {
        var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "BEGIN EXCLUSIVE";
        command.ExecuteNonQuery();
        return db;
    }

    public enum InFile { Unused, Interrupted, Landed }

    private sealed record LateOpened(
        FlightSession Session, ReopeningStore Store, string Old, int T, long OldRows, long OldRowsEver, int Landed) : IDisposable
    {
        public void Dispose() => Store.Dispose();
    }

    /// <summary>
    /// Leaves a flight in the file, locks it, taxis one or two flights told apart by latitude, then unlocks it.
    /// </summary>
    private LateOpened OpenLate(InFile inFile, int flights = 2, Func<IFlightStore, IFlightStore>? wrap = null)
    {
        var first = new Rig(_folder);
        first.Connect().Parked(12);
        if (inFile != InFile.Unused) first.Taxi().Climb(200);
        var old = first.Id;
        first.Session.Shutdown(At(first.T));
        var landed = 0;
        if (inFile == InFile.Landed)
        {
            first.Dispose();
            first = Start(first.T + 60);
            first.Connect().Land(first.T * 0.001 - 25);
            landed = first.T;
            first.Session.Shutdown(At(first.T));
        }
        first.Dispose();
        _rig = null;
        var t = first.T + 60;
        // An unused flight is dropped when it is read.
        var oldRows = inFile == InFile.Unused ? 0 : Scalar($"SELECT count(*) FROM track_samples WHERE flight_id = '{old}' AND segment = 0");
        var oldRowsEver = inFile == InFile.Unused ? 0 : Scalar($"SELECT count(*) FROM track_samples WHERE flight_id = '{old}'");

        using var locker = Lock(_folder.Db);
        var store = new ReopeningStore(() => wrap is null ? FlightStore.Open(_folder.Db) : wrap(FlightStore.Open(_folder.Db)));
        store.TryOpen(At(t));
        var session = new FlightSession(new FlightRecorder(store), new WayPoint.Core.Stages.StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);
        session.Handle(new SimConnected(At(t), "MSFS 2024"));
        session.Handle(new SimRunning(At(t), true));
        for (var i = 0; i < 30; i++, t++) session.Handle(new SimSampled(At(t), Ground(10, true, 10, 10 + i * 1e-5)));
        var (lat, lon) = (10d, 10 + 30 * 1e-5);
        if (flights == 2)
        {
            session.Handle(new SimFlightLoaded(At(t), false, false));
            for (var i = 0; i < 35; i++, t++) session.Handle(new SimSampled(At(t), Ground(10, true, 20, 20 + i * 1e-5)));
            (lat, lon) = (20, 20 + 35 * 1e-5);
        }
        locker.Dispose();
        session.Tick(At(t + 30));
        for (var i = 0; i < 5; i++, t++) session.Handle(new SimSampled(At(t + 31), Ground(10, true, lat, lon + i * 1e-5)));
        return new(session, store, old, t + 40, oldRows, oldRowsEver, landed);
    }

    /// <summary>Two flights, told apart by latitude, are taxied while the file is locked.</summary>
    [Theory]
    [InlineData(InFile.Unused)]
    [InlineData(InFile.Interrupted)]
    [InlineData(InFile.Landed)]
    public void A_file_opened_late_keeps_every_flight_apart(InFile inFile)
    {
        using var late = OpenLate(inFile);
        var (session, old, t) = (late.Session, late.Old, late.T);

        var asked = session.Snapshot(At(t)).Flight!;
        Assert.Equal(CommandResult.Ok, session.EndAsIncomplete(asked.Id, At(t)));
        session.Shutdown(At(t + 1));

        Assert.Equal(late.OldRows, Scalar($"SELECT count(*) FROM track_samples WHERE flight_id = '{old}' AND latitude NOT IN (10, 20)"));
        Assert.Equal(0L, Scalar($"SELECT count(*) FROM track_samples WHERE flight_id = '{old}' AND latitude IN (10, 20)"));
        Assert.Equal(1L, Scalar("SELECT count(DISTINCT flight_id) FROM track_samples WHERE latitude = 10"));
        Assert.Equal(1L, Scalar("SELECT count(DISTINCT flight_id) FROM track_samples WHERE latitude = 20"));
        Assert.Equal(30L, Scalar("SELECT count(*) FROM track_samples WHERE latitude = 10"));
        Assert.InRange(Scalar("SELECT count(*) FROM track_samples WHERE latitude = 20"), 35, 40);
        Assert.Equal(0L, Scalar("SELECT count(*) FROM track_samples a JOIN track_samples b ON a.flight_id = b.flight_id WHERE a.latitude = 10 AND b.latitude = 20"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Resume_after_a_late_open_completes_the_landed_flight_alone(int flights)
    {
        using var late = OpenLate(InFile.Landed, flights);
        var (session, old, t) = (late.Session, late.Old, late.T);
        Assert.True(session.Snapshot(At(t)).Flight!.Interruption!.ResumeSplits);

        Assert.Equal(CommandResult.Ok, session.Resume(old, At(t)));

        AssertTheLandedFlightAlone(late, flights);
        var next = session.Snapshot(At(t)).Flight!;
        Assert.NotEqual(old, next.Id);
        Assert.Equal(FlightStatus.Open, next.Status);
        var rows = Scalar($"SELECT count(*) FROM track_samples WHERE flight_id = '{next.Id}'");
        var lat = flights == 1 ? 10 : 20;
        for (var i = 0; i < 6; i++) session.Handle(new SimSampled(At(t + i), Ground(10, true, lat, lat + (50 + i) * 1e-5)));
        session.Shutdown(At(t + 6));
        Assert.Equal(rows + 6, Scalar($"SELECT count(*) FROM track_samples WHERE flight_id = '{next.Id}'"));
    }

    /// <summary>The flight from the file is completed and owns exactly what it had; the later ones own the rest.</summary>
    private void AssertTheLandedFlightAlone(LateOpened late, int flights)
    {
        var old = late.Old;
        Assert.Equal("completed", Text($"SELECT status FROM flights WHERE id = '{old}'"));
        Assert.InRange(Scalar($"SELECT ended_at FROM flights WHERE id = '{old}'"),
            At(late.Landed - 20).ToUnixTimeMilliseconds(), At(late.Landed).ToUnixTimeMilliseconds());
        Assert.Equal(late.OldRowsEver, Scalar($"SELECT count(*) FROM track_samples WHERE flight_id = '{old}'"));
        Assert.Equal(0L, Scalar($"SELECT count(*) FROM track_samples WHERE flight_id = '{old}' AND latitude IN (10, 20)"));
        Assert.Equal(1L, Scalar("SELECT count(DISTINCT flight_id) FROM track_samples WHERE latitude = 10"));
        if (flights == 2)
        {
            Assert.Equal(1L, Scalar("SELECT count(DISTINCT flight_id) FROM track_samples WHERE latitude = 20"));
            Assert.Equal(0L, Scalar("SELECT count(*) FROM track_samples a JOIN track_samples b ON a.flight_id = b.flight_id WHERE a.latitude = 10 AND b.latitude = 20"));
        }
        foreach (var table in new[] { "track_samples", "stage_changes", "events" })
            Assert.Equal(0L, Scalar($"SELECT count(*) FROM {table} WHERE segment > 0"));
        Assert.InRange(Scalar("SELECT count(*) FROM flights WHERE status IN ('open','interrupted')"), 0, 1);
    }

    private string Text(string sql) => (string)Value(sql);

    private long Scalar(string sql) => (long)Value(sql);

    private object Value(string sql)
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_folder.Db};Pooling=False");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar()!;
    }

    [Fact]
    public void The_landing_is_remembered_over_another_restart()
    {
        using var late = OpenLate(InFile.Landed);
        late.Session.Shutdown(At(late.T));
        late.Store.Dispose();
        var rig = Start(late.T + 60);

        Assert.Equal(CommandResult.Ok, rig.Session.Resume(late.Old, At(rig.T)));

        AssertTheLandedFlightAlone(late, 2);
    }

    [Fact]
    public void A_waiting_resume_after_a_restart_remembers_a_flight_without_a_named_stage()
    {
        var first = new Rig(_folder);
        first.Connect().Run(30, t => Air(3000, t, 3000));
        first.Session.Shutdown(At(first.T));
        first.Dispose();
        var rig = Start(first.T + 60);
        Assert.Equal(CommandResult.Ok, rig.Session.Resume(rig.Id, At(rig.T)));

        rig.Connect().Parked(120);

        Assert.Equal((FlightStatus.Open, null), (rig.Now.Flight!.Status, rig.Now.Stage.Id));
        Assert.Empty(rig.Now.Flight.Stages);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_late_open_keeps_that_a_flight_without_a_named_stage_flew(bool heldFlew)
    {
        var first = new Rig(_folder);
        first.Connect();
        if (heldFlew) first.Parked().Taxi();
        else first.Run(30, t => Air(3000, t, 3000));
        var old = first.Id;
        first.Session.Shutdown(At(first.T));
        first.Dispose();
        var t = first.T + 60;

        using var locker = Lock(_folder.Db);
        using var store = new ReopeningStore(() => FlightStore.Open(_folder.Db));
        store.TryOpen(At(t));
        var session = new FlightSession(new FlightRecorder(store), new WayPoint.Core.Stages.StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);
        void Feed(int seconds, Func<int, SimSample> sample)
        {
            for (var i = 0; i < seconds; i++, t++) session.Handle(new SimSampled(At(t), sample(t)));
        }
        session.Handle(new SimConnected(At(t), "MSFS 2024"));
        session.Handle(new SimRunning(At(t), true));
        if (heldFlew)
        {
            Feed(30, s => Air(3000, s, 3000));
            session.Handle(new SimClosed(At(t)));
            session.Handle(new SimConnected(At(t), "MSFS 2024"));
            session.Handle(new SimRunning(At(t), true));
            Feed(10, _ => Ground(10, true));
        }
        locker.Dispose();
        session.Tick(At(t += 30));
        // Resume takes every segment as this flight's, those of the one held included.
        Assert.Equal(CommandResult.Ok, session.Resume(old, At(t)));
        Feed(120, _ => Ground());

        Assert.NotEqual(S.Prepare, session.Snapshot(At(t)).Stage.Id);
        session.Shutdown(At(t));
        // MSFS closed on the flight held, and that is this flight's now.
        Assert.Equal(heldFlew ? new ReportMarks(Interrupted: true) : null, store.Load(old)!.State.ReportMarks);
        // The one taxied before it flew keeps its Prepare from before; none is added after the flying.
        Assert.Equal(heldFlew ? 1L : 0L, Scalar($"SELECT count(*) FROM stage_changes WHERE stage = 'prepare' AND flight_id = '{old}'"));
    }

    [Fact]
    public void The_answer_leaves_the_stage_of_the_next_flight_alone()
    {
        var first = new Rig(_folder);
        first.Connect().Parked(12).Taxi().Climb(200);
        var old = first.Id;
        first.Session.Shutdown(At(first.T));
        first.Dispose();
        first = Start(first.T + 60);
        first.Connect().Land(first.T * 0.001 - 25);
        first.Session.Shutdown(At(first.T));
        first.Dispose();
        _rig = null;
        var t = first.T + 60;

        using var locker = Lock(_folder.Db);
        using var store = new ReopeningStore(() => FlightStore.Open(_folder.Db));
        store.TryOpen(At(t));
        var session = new FlightSession(new FlightRecorder(store), new WayPoint.Core.Stages.StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);
        session.Handle(new SimConnected(At(t), "MSFS 2024"));
        session.Handle(new SimRunning(At(t), true));
        for (var i = 0; i < 10; i++, t++) session.Handle(new SimSampled(At(t), Ground(lat: 10, lon: 10)));
        for (var i = 0; i < 3; i++, t++) session.Handle(new SimSampled(At(t), Ground(0, true, 10, 10)));
        Assert.Equal(S.Prepare, session.Snapshot(At(t)).Stage.Id);
        locker.Dispose();
        session.Tick(At(t + 30));
        t += 30;

        Assert.Equal(CommandResult.Ok, session.Resume(old, At(t)));

        Assert.Equal(S.Prepare, session.Snapshot(At(t)).Stage.Id);
        Assert.Equal([S.Prepare], session.Snapshot(At(t)).Flight!.Stages.Select(e => e.Id));
        for (var i = 0; i < 10; i++, t++) session.Handle(new SimSampled(At(t), Ground(10, true, 10, 10 + i * 1e-5)));
        Assert.Equal(S.TaxiOut, session.Snapshot(At(t)).Stage.Id);
    }

    [Fact]
    public void A_failed_resume_after_a_late_open_changes_nothing()
    {
        Breakable? broken = null;
        FlightStore? real = null;
        using var late = OpenLate(InFile.Landed, wrap: inner => broken = new Breakable(real = (FlightStore)inner));
        using var disposeReal = real;
        var (session, old, t) = (late.Session, late.Old, late.T);
        session.Shutdown(At(t));
        string Owners() => string.Join(";", Rows("SELECT flight_id, segment, count(*) FROM track_samples GROUP BY 1, 2 ORDER BY 1, 2"));
        var before = Owners();
        broken!.ResumeFails = true;

        Assert.Equal(CommandResult.StoreUnavailable, session.Resume(old, At(t)));

        Assert.Equal("interrupted", Text($"SELECT status FROM flights WHERE id = '{old}'"));
        Assert.Equal((old, FlightStatus.Interrupted), (session.Snapshot(At(t)).Flight!.Id, session.Snapshot(At(t)).Flight!.Status));
        Assert.Equal(before, Owners());
        broken.ResumeFails = false;
        Assert.Equal(CommandResult.Ok, session.Resume(old, At(t)));
        AssertTheLandedFlightAlone(late, 2);
    }

    [Fact]
    public void Resume_after_a_late_open_when_the_next_flight_landed_too()
    {
        using var late = OpenLate(InFile.Landed);
        var (session, old, t) = (late.Session, late.Old, late.T);
        void Feed(int seconds, Func<int, SimSample> sample)
        {
            for (var i = 0; i < seconds; i++, t++) session.Handle(new SimSampled(At(t), sample(i)));
        }
        Feed(20, i => Air(1000 + i * 35, t, 2000) with { Latitude = 20, Longitude = 20 + i * 1e-4 });
        Feed(10, i => Ground(30, true, 20, 20.002 + i * 1e-5));
        Feed(10, _ => Ground(0, false, 20, 20.0021));
        var landed = t;
        t += 3600;

        Assert.Equal(CommandResult.Ok, session.Resume(old, At(t)));

        var next = session.Snapshot(At(t)).Flight!;
        Assert.Equal(FlightStatus.Completed, next.Status);
        Assert.InRange(next.EndedAt!.Value, At(landed - 20), At(landed));
        Assert.Equal("completed", Text($"SELECT status FROM flights WHERE id = '{old}'"));
        Assert.InRange(Scalar($"SELECT ended_at FROM flights WHERE id = '{old}'"),
            At(late.Landed - 20).ToUnixTimeMilliseconds(), At(late.Landed).ToUnixTimeMilliseconds());
    }

    private List<string> Rows(string sql)
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_folder.Db};Pooling=False");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<string>();
        while (reader.Read()) rows.Add($"{reader.GetValue(0)} {reader.GetValue(1)} {reader.GetValue(2)}");
        return rows;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_failing_pick_up_is_tried_every_five_seconds(bool savesFailToo)
    {
        var (session, store, _, t) = Waiting();
        var before = _rig!.Count("track_samples");
        (store.ResumeFails, store.SaveFails) = (true, savesFailToo);
        t = Cruise(session, t, 60);

        Assert.InRange(store.Failures, 1, 14);

        (store.ResumeFails, store.SaveFails) = (false, false);
        t = Cruise(session, t, 6);
        session.Shutdown(At(t));
        Assert.Null(session.Snapshot(At(t)).Flight!.Interruption);
        Assert.Equal(before + 66, _rig.Count("track_samples"));
    }

    [Fact]
    public void A_pick_up_starts_even_when_saving_already_failed()
    {
        var (session, store, _, t) = Waiting();
        var before = _rig!.Count("track_samples");
        (store.ResumeFails, store.SaveFails) = (true, true);
        session.Handle(new SimPaused(At(t), 1));
        session.Handle(new SimPaused(At(t), 0));
        for (var i = 0; i < 8; i++, t++) session.Tick(At(t));
        Assert.Equal(RecorderState.Failed, session.Snapshot(At(t)).Recorder.State);
        t = Cruise(session, t, 20);

        (store.ResumeFails, store.SaveFails) = (false, false);
        t = Cruise(session, t, 6);
        session.Shutdown(At(t));

        Assert.Null(session.Snapshot(At(t)).Flight!.Interruption);
        Assert.Equal(before + 26, _rig.Count("track_samples"));
    }

    [Fact]
    public void A_landed_pick_up_is_finished_after_the_sim_closed()
    {
        var (session, store, _, t) = Waiting();
        store.ResumeFails = true;
        t = Cruise(session, t, 30);
        var lon = -25 + t * 0.001;
        void Feed(int seconds, SimSample sample)
        {
            for (var i = 0; i < seconds; i++, t++)
            {
                session.Handle(new SimSampled(At(t), sample));
                session.Tick(At(t));
            }
        }
        Feed(10, Ground(30, true, lon: lon));
        Feed(10, Ground(0, false, lon: lon));
        var landed = t;
        session.Handle(new SimClosed(At(t)));

        store.ResumeFails = false;
        for (var i = 0; i < 6; i++, t++) session.Tick(At(t));

        var snapshot = session.Snapshot(At(t));
        Assert.Equal(FlightStatus.Completed, snapshot.Flight!.Status);
        Assert.NotEqual(RecorderState.Failed, snapshot.Recorder.State);
        Assert.InRange(snapshot.Flight.EndedAt!.Value, At(landed - 20), At(landed));
        Assert.Equal(0, _rig!.Count("track_samples WHERE segment > 0"));
    }

    [Fact]
    public void Resume_during_taxi_in_reaches_on_stand_after_a_landing_under_the_question()
    {
        var rig = StopInCruise();
        rig.Connect().Level(5, 7500);
        var lon = rig.T * 0.001 - 25;
        rig.Run(10, _ => Ground(30, true, lon: lon));
        rig.Close().Connect().Run(5, _ => Ground(10, true, lon: lon));

        Assert.Equal(CommandResult.Ok, rig.Session.Resume(rig.Id, At(rig.T)));

        Assert.Equal(S.TaxiIn, rig.Now.Stage.Id);
        rig.Run(20, _ => Ground(0, false, lon: lon));
        Assert.Equal(FlightStatus.Completed, rig.Now.Flight!.Status);
    }

    /// <summary>Restarts in the cruise, answers Resume with the sim off, and hands back a store that can be broken.</summary>
    private (FlightSession Session, Breakable Store, string Id, int T) Waiting()
    {
        var rig = StopInCruise();
        var store = new Breakable(rig.Store);
        var session = new FlightSession(new FlightRecorder(store), new WayPoint.Core.Stages.StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);
        var id = session.Snapshot(At(rig.T)).Flight!.Id;
        Assert.Equal(CommandResult.Ok, session.Resume(id, At(rig.T)));
        session.Handle(new SimConnected(At(rig.T), "MSFS 2024"));
        return (session, store, id, rig.T);
    }

    private static int Cruise(FlightSession session, int t, int seconds)
    {
        for (var i = 0; i < seconds; i++, t++)
        {
            session.Handle(new SimSampled(At(t), Air(7500, t)));
            session.Tick(At(t));
        }
        return t;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Nothing_is_lost_while_a_waiting_resume_cannot_be_written(bool savesFailToo)
    {
        var (session, store, _, t) = Waiting();
        var before = _rig!.Count("track_samples");
        (store.ResumeFails, store.SaveFails) = (true, savesFailToo);
        t = Cruise(session, t, 300);

        var snapshot = session.Snapshot(At(t));
        Assert.Equal(RecorderState.Failed, snapshot.Recorder.State);
        Assert.NotEqual("noFlight", snapshot.Stage.Reason);

        (store.ResumeFails, store.SaveFails) = (false, false);
        t = Cruise(session, t, 5);
        Assert.Null(session.Snapshot(At(t)).Flight!.Interruption);
        t = Cruise(session, t, 5);
        session.Shutdown(At(t));

        Assert.Equal(before + 310, _rig.Count("track_samples"));
        Assert.Equal(0, _rig.Count("track_samples WHERE segment > 0"));
    }

    [Fact]
    public void Another_load_during_a_failing_pick_up_asks_again_and_keeps_the_rows()
    {
        var (session, store, id, t) = Waiting();
        var before = _rig!.Count("track_samples");
        store.ResumeFails = true;
        t = Cruise(session, t, 30);
        session.Handle(new SimFlightLoaded(At(t), false, false));

        var interruption = session.Snapshot(At(t)).Flight!.Interruption!;
        Assert.False(interruption.ResumeWaiting);
        store.ResumeFails = false;
        t = Cruise(session, t, 10);
        Assert.Equal(id, session.Snapshot(At(t)).Flight!.Id);
        Assert.NotNull(session.Snapshot(At(t)).Flight!.Interruption);
        session.Shutdown(At(t));
        Assert.Equal(before + 40, _rig.Count("track_samples"));
    }

    internal sealed class Breakable(IFlightStore inner) : IFlightStore
    {
        public StoredFlight? Load(string id) => inner.Load(id);
        public IReadOnlyList<RecentFlight> LoadRecent(int count) => inner.LoadRecent(count);
        public IReadOnlyList<StoredFlight> LoadNewest(string source, int count, bool completedOnly = false) => inner.LoadNewest(source, count, completedOnly);
        public IReadOnlyList<AirportSeen> LoadAirports(string source, IReadOnlyList<string>? flightIds = null) => inner.LoadAirports(source, flightIds);
        public bool SaveFails, ResumeFails, TrackFails, DiscardFails;
        public int Failures;
        private StoreException Broken()
        {
            Failures++;
            return new("store-unavailable", "broken");
        }
        public StoredFlight? LoadUnfinished() => inner.LoadUnfinished();
        public IReadOnlyList<TrackRow> LoadTrack(string id) => TrackFails ? throw Broken() : inner.LoadTrack(id);
        public void Save(FlightBatch batch) { if (SaveFails) throw Broken(); inner.Save(batch); }
        public void RequestResume(string id, DateTimeOffset at) => inner.RequestResume(id, at);
        public void Resume(ResumeBatch batch) { if (ResumeFails) throw Broken(); inner.Resume(batch); }
        public void EndAsIncomplete(string id, IReadOnlyList<SplitFlight> kept) => inner.EndAsIncomplete(id, kept);
        public void Cancel(string id, CancelledFlight cancelled) { if (DiscardFails) throw Broken(); inner.Cancel(id, cancelled); }
        public IReadOnlyList<CancelledFlight> LoadCancelled() => inner.LoadCancelled();
        public void Discard(string id) { if (DiscardFails) throw Broken(); inner.Discard(id); }
        public void SavePlan(string flightId, PlanRecord plan) => inner.SavePlan(flightId, plan);
        public PlanRecord? LoadPlan(string flightId) => inner.LoadPlan(flightId);
        public NetworkRows LoadNetwork(string flightId) => inner.LoadNetwork(flightId);
        public IReadOnlyList<EventRow> LoadEvents(string id) => inner.LoadEvents(id);
        public IReadOnlyList<WayPoint.Core.Insights.Metric> LoadMetrics(string flightId) => inner.LoadMetrics(flightId);
        public void SaveMetrics(string flightId, IReadOnlyList<WayPoint.Core.Insights.Metric> metrics) => inner.SaveMetrics(flightId, metrics);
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
    public void Figures_after_a_restart_equal_those_before_it_with_the_gap_between()
    {
        var first = new Rig(_folder);
        first.Connect().Parked().Taxi().Climb(90).Level(310, 7500);
        var before = first.Now.Flight!;
        first.Session.Shutdown(At(first.T));
        first.Dispose();

        var rig = Start(first.T + 60);
        var after = rig.Now.Flight!;
        Assert.Equal(before.Figures, after.Figures);
        Assert.NotNull(after.Figures.TakeOffAt);
        Assert.Equal(before.Profile.Points[^1], after.Profile.Points[^1]);
        Assert.Equal(At(first.T - 1), after.Interruption!.LastSeen!.At);

        rig.Connect().Level(30, 7500);
        var later = rig.Now.Flight!;
        Assert.Equal(At(first.T - 1), Assert.Single(later.Profile.Gaps).From);
        Assert.Equal(At(first.T - 1), later.Interruption!.LastSeen!.At);
    }

    [Fact]
    public void Figures_go_on_after_Resume_and_a_second_interruption_sees_the_confirmed_rows()
    {
        var rig = StopInCruise();
        var takeOff = rig.Now.Flight!.Figures.TakeOffAt;
        rig.Connect().Level(30, 7500);
        var last = At(rig.T - 1);
        Assert.Equal(CommandResult.Ok, rig.Session.Resume(rig.Id, At(rig.T)));
        Assert.Equal(takeOff, rig.Now.Flight!.Figures.TakeOffAt);
        rig.Close();
        Assert.Equal(last, rig.Now.Flight!.Interruption!.LastSeen!.At);
    }

    [Fact]
    public void A_flight_kept_by_End_has_only_its_own_figures()
    {
        var rig = StopInCruise();
        var started = rig.T;
        rig.Connect().Load().Parked().Taxi().Close();
        rig.Connect().Parked();
        Assert.Equal(CommandResult.Ok, rig.Session.EndAsIncomplete(rig.Id, At(rig.T)));
        var flight = rig.Now.Flight!;
        Assert.Null(flight.Figures.TakeOffAt);
        Assert.NotNull(flight.Figures.OffBlocksAt);
        Assert.All(flight.Profile.Points, p => Assert.True(p.At >= At(started)));
    }

    [Fact]
    public void A_track_that_cannot_be_read_stops_nothing()
    {
        StopInCruise();
        _rig!.Dispose();
        _rig = null;
        using var inner = FlightStore.Open(_folder.Db);
        var store = new Breakable(inner) { TrackFails = true };
        var session = new FlightSession(new FlightRecorder(store), new WayPoint.Core.Stages.StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);
        const int t = 100_000;
        var flight = session.Snapshot(At(t)).Flight!;
        Assert.False(flight.Figures.Readable);
        Assert.Null(flight.Figures.TakeOffAt);
        Assert.Empty(flight.Profile.Points);
        Assert.Null(flight.Interruption!.LastSeen);

        session.Handle(new SimConnected(At(t), "MSFS 2024"));
        session.Handle(new SimRunning(At(t), true));
        session.Handle(new SimSampled(At(t), Air(7500, t)));
        Assert.False(session.Snapshot(At(t)).Flight!.Figures.Readable);
        Assert.Equal(CommandResult.Ok, session.EndAsIncomplete(flight.Id, At(t)));
        session.Handle(new SimFlightLoaded(At(t), false, false));
        session.Handle(new SimSampled(At(t + 1), Air(7500, t + 1)));
        var next = session.Snapshot(At(t + 1)).Flight!;
        Assert.True(next.Figures.Readable);
        Assert.Single(next.Profile.Points);
        session.Shutdown(At(t + 2));
    }

    [Fact]
    public void A_file_opened_late_keeps_the_figures_of_the_flight_being_recorded()
    {
        var first = new Rig(_folder);
        first.Connect().Parked(20);
        first.Dispose(); // an unused flight stays in the file

        using var locker = Lock(_folder.Db);
        using var store = new ReopeningStore(() => FlightStore.Open(_folder.Db));
        var t = first.T + 60;
        store.TryOpen(At(t));
        var session = new FlightSession(new FlightRecorder(store), new WayPoint.Core.Stages.StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);
        session.Handle(new SimConnected(At(t), "MSFS 2024"));
        session.Handle(new SimRunning(At(t), true));
        for (var i = 0; i < 20; i++) session.Handle(new SimSampled(At(t + i), Ground(10, true, lon: -25 + i * 1e-4)));
        var before = session.Snapshot(At(t + 20)).Flight!.Figures;
        Assert.NotNull(before.DistanceNm);

        locker.Dispose();
        session.Tick(At(t + 30));

        Assert.Equal(before, session.Snapshot(At(t + 30)).Flight!.Figures);
    }

    [Fact]
    public void Resume_after_landing_keeps_the_time_on_stand()
    {
        var rig = StopInCruise();
        rig.Connect();
        rig.Land(rig.T * 0.001 - 25);
        var landed = rig.T;
        rig.T += 3600;
        rig.Session.Resume(rig.Id, At(rig.T));
        Assert.InRange(rig.Now.Flight!.EndedAt!.Value, At(landed - 20), At(landed));
    }

    [Fact]
    public void A_damaged_row_reads_as_an_unreadable_file()
    {
        StopInCruise().Dispose();
        _rig = null;
        Scalar("UPDATE flights SET interruption_cause = 'nonsense' RETURNING 1");
        using var store = FlightStore.Open(_folder.Db);
        Assert.Equal("store-unreadable", Assert.Throws<StoreException>(() => store.LoadUnfinished()).Code);
    }

    [Fact]
    public void An_unused_flight_is_dropped_at_restart()
    {
        var first = new Rig(_folder);
        first.Connect().Parked(20);
        first.Dispose();
        var rig = Start(100);
        Assert.Null(rig.Now.Flight);
        Assert.Equal(0, rig.Count("flights"));
    }
}

/// <summary>What a restart and an answer do to what was typed at Start.</summary>
public sealed class StartedRestartTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private static readonly StartRequest Typed = new("justFly", "XEXA", null);

    private Rig Started()
    {
        var rig = new Rig(_folder);
        rig.Connect();
        Assert.Equal(CommandResult.Ok, rig.Session.Start(Typed, At(rig.T)));
        return rig;
    }

    [Fact]
    public void A_dispatched_flight_that_never_moved_is_kept_over_every_restart()
    {
        string id;
        using (var first = Started()) { first.Parked(); id = first.Id; first.Session.Shutdown(At(first.T)); }
        for (var i = 0; i < 2; i++)
        {
            using var rig = new Rig(_folder);
            Assert.Equal((id, FlightStatus.Open, "XEXA"), (rig.Id, rig.Now.Flight!.Status, rig.Now.Flight.Start!.From));
            rig.Session.Shutdown(At(100 + i));
        }
        // A day later the pilot is told, and a flight that moves meanwhile is one of its own.
        using var late = new Rig(_folder) { T = 3600 * 24 };
        late.Connect().Parked();
        Assert.Equal((id, "longAgo"), (late.Id, late.Now.Flight!.AtGate));
        late.Taxi();
        Assert.NotEqual(id, late.Id);
        Assert.Equal(FlightStatus.Incomplete, late.Store.Load(id)!.Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_typed_values_stay_through_a_restart_and_the_answer(bool resume)
    {
        string id;
        using (var first = Started()) { first.Parked().Taxi(); id = first.Id; first.Session.Shutdown(At(first.T)); }
        using var rig = new Rig(_folder) { T = 100 };
        rig.Connect().Parked(10);
        Assert.Equal(CommandResult.Ok, resume ? rig.Session.Resume(id, At(rig.T)) : rig.Session.EndAsIncomplete(id, At(rig.T)));
        Assert.Equal("XEXA", rig.Store.Load(id)!.Start!.From);
    }

    [Fact]
    public void A_flight_split_off_has_no_Start()
    {
        using var rig = Started();
        rig.Parked().Taxi();
        var id = rig.Id;
        rig.Close().Connect().Parked().Taxi();
        Assert.Equal(CommandResult.Ok, rig.Session.EndAsIncomplete(id, At(rig.T)));
        Assert.NotEqual(id, rig.Id);
        Assert.Null(rig.Now.Flight!.Start);
        Assert.Equal("XEXA", rig.Store.Load(id)!.Start!.From);
    }

    [Fact]
    public void A_completed_flight_is_not_picked_up_again_and_its_page_stays()
    {
        using (var first = Started())
        {
            first.Parked().Taxi().Climb();
            first.Land(first.T * 0.001 - 25);
            first.Session.Shutdown(At(first.T));
        }
        using var rig = new Rig(_folder);
        Assert.Equal((FlightStatus.Completed, true, false), (rig.Now.Flight!.Status, rig.Now.Flight.AllOver, rig.Now.FlightOpen));
        Assert.Equal("XEXA", Assert.Single(rig.Now.Recent!).From);
    }
}
