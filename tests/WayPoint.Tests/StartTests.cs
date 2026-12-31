using WayPoint.Tests.Plugins;
using System.Text.Json;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Airports;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>Start, Done and the life of a started flight.</summary>
public sealed class StartTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private Rig _rig;

    public StartTests() => _rig = new(_folder);

    public void Dispose()
    {
        _rig.Dispose();
        _folder.Dispose();
    }

    /// <summary>The program stops and starts again over the same flight file.</summary>
    private void Restart()
    {
        var t = _rig.T;
        _rig.Session.Shutdown(At(t));
        _rig.Dispose();
        _rig = new(_folder) { T = t };
    }

    private static StartRequest Typed(string? from = "XEXA", string? to = "XEXB", string? scenario = "justFly") => new(scenario, from, to);

    private CommandResult Start(StartRequest? request = null) => _rig.Session.Start(request ?? Typed(), At(_rig.T));

    private StartInfo Stored(string id) => _rig.Store.Load(id)!.Start!;

    private void Complete()
    {
        _rig.Connect().Parked().Taxi().Climb();
        _rig.Land(_rig.T * 0.001 - 25);
        Assert.Equal(S.OnStand, _rig.Now.Stage.Id);
    }

    [Fact]
    public void Start_keeps_what_was_typed()
    {
        _rig.T = 3;
        Assert.Equal(CommandResult.Ok, Start());

        var flight = _rig.Now.Flight!;
        Assert.Equal((FlightStatus.Open, false, false), (flight.Status, flight.Active, flight.Closed));
        Assert.Equal(new StartView("justFly", "XEXA", "XEXB", At(3)), flight.Start);
        Assert.Equal(new StartInfo("justFly", "XEXA", "XEXB", At(3)), Stored(flight.Id));
        Assert.Equal((SimState.Off, "simOff"), (_rig.Now.Sim.State, _rig.Now.Stage.Reason));
    }

    /// <summary>What the page is shown and what the command answers are one rule.</summary>
    private void Cancellable(bool expected)
    {
        var view = _rig.Now.Flight!;
        Assert.Equal(expected, view.CanCancel);
        Assert.Equal(expected ? CommandResult.Ok : CommandResult.NotCancellable, _rig.Session.Cancel(view.Id, At(_rig.T)));
    }

    [Theory]
    [InlineData("simOff")]
    [InlineData("parked")]
    [InlineData("enginesInPrepare")]
    [InlineData("pushStarting")]
    [InlineData("silenceStandingStill")]
    [InlineData("restartStandingStill")]
    [InlineData("silenceEnginesOffStandingStill")]
    [InlineData("positionUnreadAfterSilenceEnginesOff")]
    [InlineData("positionUnreadThenStandingStillEnginesOff")]
    [InlineData("movedInSilenceBeforeStart")]
    public void A_flight_that_has_not_left_the_blocks_can_be_cancelled(string at)
    {
        if (at != "simOff") _rig.Connect().Parked();
        // Put elsewhere before there is a Start: it has not left since.
        if (at == "movedInSilenceBeforeStart") SilenceEnginesOff(-25 + 0.01);
        Start();
        if (at is "enginesInPrepare" or "pushStarting") _rig.Run(6, _ => Ground(0, true));
        // Ramped: below 2 kt the aircraft does not move yet.
        if (at == "pushStarting") _rig.Run(1, _ => Ground(0.6, true)).Run(1, _ => Ground(1.3, true));
        if (at == "silenceStandingStill") Silence(lon: -25);
        if (at == "restartStandingStill") RestartAndResume(lon: -25);
        if (at.EndsWith("EnginesOffStandingStill") || at.EndsWith("SilenceEnginesOff")) SilenceEnginesOff(at.StartsWith("position") ? null : -25);
        if (at == "positionUnreadThenStandingStillEnginesOff")
        {
            SilenceEnginesOff(null);
            _rig.Run(6, _ => Ground(0, false, lon: -25));
        }
        Cancellable(true);
    }

    /// <summary>Engines off, 60 s with no samples; they return standing still, at <paramref name="lon"/> or unreadable.</summary>
    private void SilenceEnginesOff(double? lon)
    {
        _rig.T += 60;
        _rig.Run(6, _ => lon is { } x ? Ground(0, false, lon: x) : Ground() with { Latitude = null, Longitude = null });
    }

    /// <summary>Engines on in Prepare, then 60 s with no samples; they return standing still at <paramref name="lon"/>.</summary>
    private void Silence(double lon)
    {
        _rig.Run(6, _ => Ground(0, true));
        _rig.T += 60;
        _rig.Run(6, _ => Ground(0, true, lon: lon));
        Assert.Equal(S.Prepare, _rig.Now.Stage.Id);
    }

    private void RestartAndResume(double lon, bool waits = false)
    {
        _rig.Run(6, _ => Ground(0, true));
        Restart();
        _rig.T += 60;
        if (waits) Assert.Equal(CommandResult.Ok, _rig.Session.Resume(_rig.Id, At(_rig.T)));
        _rig.Connect().Run(6, _ => Ground(0, true, lon: lon));
        if (!waits) Assert.Equal(CommandResult.Ok, _rig.Session.Resume(_rig.Id, At(_rig.T)));
        _rig.Run(6, _ => Ground(0, true, lon: lon));
        Assert.Equal(FlightStatus.Open, _rig.Now.Flight!.Status);
    }

    [Theory]
    [InlineData("moving")]
    [InlineData("taxiOut")]
    [InlineData("backOnStand")]
    [InlineData("airborne")]
    [InlineData("interrupted")]
    [InlineData("completed")]
    [InlineData("stageUnknown")]
    [InlineData("silent")]
    [InlineData("speedUnread")]
    [InlineData("noStart")]
    [InlineData("movedInSilence")]
    [InlineData("movedInSilenceThenRestart")]
    [InlineData("movedOverRestart")]
    [InlineData("movedOverRestartResumeWaiting")]
    [InlineData("engineStartedAndMovedInSilence")]
    [InlineData("positionUnreadAfterSilence")]
    [InlineData("loadedThenResumed")]
    [InlineData("pushedInSilenceEnginesOff")]
    [InlineData("pushedInSilenceEnginesStartLater")]
    [InlineData("pushedInSilencePositionUnreadAtFirst")]
    public void A_flight_that_has_left_or_may_have_cannot_be_cancelled(string at)
    {
        switch (at)
        {
            case "moving":
                _rig.Connect().Parked();
                Start();
                _rig.Run(1, _ => Ground(0, true)).Run(1, _ => Ground(0.6, true)).Run(1, _ => Ground(1.3, true)).Run(1, _ => Ground(2.1, true));
                Assert.Equal(S.Prepare, _rig.Now.Stage.Id);
                break;
            case "taxiOut":
                _rig.Connect().Parked();
                Start();
                _rig.Taxi();
                break;
            case "backOnStand":
                _rig.Connect().Parked();
                Start();
                _rig.Taxi().Run(20, _ => Ground(0, false, lon: -25 + 1e-4));
                break;
            case "airborne":
                _rig.Connect().Parked();
                Start();
                _rig.Taxi().Climb();
                break;
            case "interrupted":
                _rig.Connect().Parked();
                Start();
                _rig.Taxi();
                _rig.Close();
                break;
            case "completed":
                Start();
                Complete();
                break;
            case "stageUnknown":
                _rig.Connect().Run(3, _ => Ground(0, true));
                Start();
                break;
            case "silent":
                _rig.Connect().Parked();
                Start();
                _rig.Run(3, _ => Ground(0, true));
                _rig.T += 20;
                break;
            case "speedUnread":
                _rig.Connect().Parked();
                Start();
                _rig.Run(3, _ => Ground(0, true)).Run(1, _ => Ground(0, true) with { GroundSpeedKt = null });
                break;
            case "noStart":
                _rig.Connect().Parked();
                break;
            // About 0.5 nm east of the stand.
            case "movedInSilence":
                _rig.Connect().Parked();
                Start();
                Silence(lon: -25 + 0.01);
                break;
            case "movedInSilenceThenRestart":
                _rig.Connect().Parked();
                Start();
                Silence(lon: -25 + 0.01);
                Restart();
                _rig.T += 60;
                _rig.Connect().Run(6, _ => Ground(0, true, lon: -25 + 0.01));
                Assert.Equal(CommandResult.Ok, _rig.Session.Resume(_rig.Id, At(_rig.T)));
                _rig.Run(6, _ => Ground(0, true, lon: -25 + 0.01));
                break;
            case "movedOverRestart":
            case "movedOverRestartResumeWaiting":
                _rig.Connect().Parked();
                Start();
                RestartAndResume(-25 + 0.01, waits: at == "movedOverRestartResumeWaiting");
                break;
            case "engineStartedAndMovedInSilence":
                _rig.Connect().Parked();
                Start();
                _rig.T += 60;
                _rig.Run(6, _ => Ground(0, true, lon: -25 + 0.01));
                break;
            case "positionUnreadAfterSilence":
                _rig.Connect().Parked();
                Start();
                _rig.Run(6, _ => Ground(0, true));
                _rig.T += 60;
                _rig.Run(6, _ => Ground(0, true) with { Latitude = null, Longitude = null });
                break;
            case "loadedThenResumed":
                _rig.Connect().Parked();
                Start();
                _rig.Run(6, _ => Ground(0, true)).Load().Run(6, _ => Ground(0, true));
                Assert.Equal(CommandResult.Ok, _rig.Session.Resume(_rig.Id, At(_rig.T)));
                _rig.Run(6, _ => Ground(0, true));
                break;
            case "pushedInSilenceEnginesOff":
            case "pushedInSilenceEnginesStartLater":
                _rig.Connect().Parked();
                Start();
                SilenceEnginesOff(-25 + 0.01);
                if (at == "pushedInSilenceEnginesStartLater") _rig.Run(6, _ => Ground(0, true, lon: -25 + 0.01));
                break;
            case "pushedInSilencePositionUnreadAtFirst":
                _rig.Connect().Parked();
                Start();
                SilenceEnginesOff(null);
                _rig.Run(6, _ => Ground(0, false, lon: -25 + 0.01)).Run(6, _ => Ground(0, true, lon: -25 + 0.01));
                break;
        }
        Cancellable(false);
        Assert.NotNull(_rig.Now.Flight);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_sample_of_the_main_menu_does_not_refuse_a_waiting_flight(bool airborne)
    {
        _rig.Connect();
        Start();
        _rig.Load(mainMenu: true).Run(3, t => airborne ? Air(5000, t) : Ground(10));
        Cancellable(true);
    }

    [Fact]
    public void A_cancel_names_its_flight()
    {
        Assert.Equal(CommandResult.NoFlight, _rig.Session.Cancel("x", At(0)));
        Start();
        var id = _rig.Id;
        Assert.Equal(CommandResult.NoFlight, _rig.Session.Cancel("x", At(1)));
        Assert.Equal(CommandResult.Ok, _rig.Session.Cancel(id, At(1)));
        Assert.Equal(CommandResult.NoFlight, _rig.Session.Cancel(id, At(1)));
        Assert.Null(_rig.Now.Flight);
        Assert.Equal(0, _rig.Count("flights"));
    }

    /// <summary>A completed flight in the logbook that left XEXC (at -35, -25) and stopped at XEXB (at -35, -20).</summary>
    private void Landed(string? aircraft = null, string id = "done")
    {
        var flight = new StoredFlight
        {
            Id = id, Source = "real", Status = FlightStatus.Completed, StartedAt = At(-600), EndedAt = At(-100),
            Start = new StartInfo("justFly", "XEXC", "XEXB", At(-600)),
            State = new SavedState { Detector = new DetectorState { Latitude = -35, Longitude = -20 } },
        };
        _rig.Store.Save(new FlightBatch(flight, [new TrackRow(0, At(-500), false, 0, Ground())],
            [new StageRow(0, S.TaxiOut, At(-400), StageBasis.Observed, At(-400), 0)], []));
    }

    private static readonly SuggestedFrom LastArrival = new("XEXB", "lastFlight"), Standing = new("XEXC", "sim");

    /// <summary>A finished flight, older than the one of <see cref="Landed"/>, whose plan gave these airports.</summary>
    private void Planned(params (string Node, string Icao, double Lat, double Lon)[] airports)
    {
        var flight = new StoredFlight { Id = "older", Source = "real", Status = FlightStatus.Completed, StartedAt = At(-900), EndedAt = At(-700) };
        _rig.Store.Save(new FlightBatch(flight, [], [], []));
        var raw = JsonSerializer.Serialize(airports.ToDictionary(a => a.Node, a => new { icao_code = a.Icao, pos_lat = a.Lat, pos_long = a.Lon }));
        _rig.Store.SavePlan(flight.Id, new("1", null, At(-900), At(-900), raw));
    }

    /// <summary>XEXC is where <see cref="Ground"/> stands by default; a plan is the only way wayPoint knows it.</summary>
    private void Known() => Planned(("origin", "XEXC", -35, -25));

    private SuggestedFrom? From => _rig.Now.Offer!.From;

    [Fact]
    public void From_is_where_the_aircraft_stands_else_where_the_last_flight_ended_while_the_sim_has_no_flight()
    {
        Landed();
        Known();
        // The sim is off.
        Assert.Equal(LastArrival, From);
        _rig.Connect().Parked();
        Assert.Equal(Standing, From);
        // At a place wayPoint doesn't know: the last landing is not where the aircraft is.
        _rig.Run(1, _ => Ground(lat: -34));
        Assert.Null(From);
        // The sim closed: the last landing again.
        _rig.Close();
        Assert.Equal(LastArrival, From);
    }

    [Theory]
    [InlineData(EndKind.Diverted, FlightStatus.Completed, "XEXD")]
    [InlineData(EndKind.StoppedAfterLanding, FlightStatus.Incomplete, "XEXD")]
    [InlineData(EndKind.StoppedInFlight, FlightStatus.Incomplete, "XEXB")]
    public void The_airport_the_pilot_landed_at_last_is_offered(EndKind kind, FlightStatus status, string offered)
    {
        Landed();
        Landed(id: "last");
        var landed = _rig.Store.Load("last")!;
        landed.EndedAt = At(-50);
        landed.Status = status;
        landed.State.End = new(kind, true, kind == EndKind.StoppedInFlight ? null : "XEXD", SaidBy.WayPoint, SaidBy.Pilot, SaidBy.WayPoint, null);
        _rig.Store.Save(new(landed, [], [], []));
        Known();
        Assert.Equal(new(offered, "lastFlight"), From);
    }

    [Fact]
    public void Two_airports_near_the_aircraft_are_not_guessed_between()
    {
        Landed();
        Planned(("origin", "XEXC", -35, -25), ("destination", "XEXD", -35 + 4.0 / 60, -25));
        _rig.Connect().Parked();
        // Nor is the last landing offered in their place.
        Assert.Null(From);
    }

    [Theory]
    [InlineData("silent", "elsewhere")]
    [InlineData("silent", "load")]
    [InlineData("silent", "mainMenu")]
    [InlineData("silent", "startCancel")]
    [InlineData("closed", "elsewhere")]
    [InlineData("closed", "load")]
    [InlineData("closed", "mainMenu")]
    [InlineData("closed", "startCancel")]
    public void The_sims_airport_stays_over_a_silence_until_the_sim_reports_again(string how, string then)
    {
        Landed();
        Known();
        _rig.Connect().Parked();
        Assert.Equal(Standing, From);
        if (how == "silent") _rig.T += 20;
        else _rig.Close();
        Assert.Equal(Standing, From);
        switch (then)
        {
            case "elsewhere":
                if (how == "closed") _rig.Send(at => new SimConnected(at, "MSFS 2024")).Send(at => new SimRunning(at, true));
                _rig.Run(1, _ => Ground(lat: -34));
                break;
            case "load": _rig.Load(); break;
            case "mainMenu": _rig.Load(mainMenu: true); break;
            case "startCancel":
                Assert.Equal(CommandResult.Ok, Start(Typed("XEXC")));
                Assert.Equal(CommandResult.Ok, _rig.Session.Cancel(_rig.Id, At(_rig.T)));
                break;
        }
        // The sim running with a flight at a place wayPoint doesn't know offers no last landing.
        Assert.Equal(then == "elsewhere" ? null : LastArrival, From);
    }

    [Theory]
    [InlineData("silent")]
    [InlineData("closed")]
    public void A_sim_airport_never_offered_is_not_kept(string how)
    {
        Landed();
        Known();
        _rig.Connect().Parked();
        if (how == "silent") _rig.T += 20;
        else _rig.Close();
        Assert.Equal(LastArrival, From);
    }

    [Fact]
    public void A_flight_under_way_ends_the_kept_sim_airport()
    {
        Landed();
        Known();
        _rig.Connect().Parked();
        Assert.Equal(Standing, From);
        // No Start: the flight begins by itself, flies away and the sim closes before it is finished.
        _rig.Taxi().Climb();
        var id = _rig.Id;
        _rig.Close();
        Assert.Equal(CommandResult.Ok, _rig.Session.EndAsIncomplete(id, At(_rig.T)));
        Assert.Equal(LastArrival, From);
    }

    [Theory]
    [InlineData("mainMenu")]
    [InlineData("airborne")]
    [InlineData("onGroundUnread")]
    [InlineData("loaded")]
    public void An_aircraft_wayPoint_cant_place_on_the_ground_gives_no_suggestion_from_the_sim(string how)
    {
        Landed();
        Known();
        _rig.Connect().Parked();
        switch (how)
        {
            case "mainMenu": _rig.Load(mainMenu: true); break;
            case "airborne": _rig.Run(1, t => Air(5000, t) with { Longitude = -25 }); break;
            case "onGroundUnread": _rig.Run(1, _ => Ground() with { OnGround = null }); break;
            case "loaded": _rig.Load(); break;
        }
        // An airborne sample makes the flight active, and Start is then not offered.
        if (how == "airborne") Assert.Null(_rig.Now.Offer);
        // The sim tells of a flight: the last landing is not offered either. In its menu it tells nothing.
        else if (how == "mainMenu") Assert.Equal(LastArrival, From);
        else Assert.Null(From);
    }

    /// <summary>The rig again, with a shipped file of these invented airports.</summary>
    private AirportDirectory WithFile(params (string Icao, double Lat, double Lon)[] airports)
    {
        var lines = string.Join('\n', airports.Select(a => FormattableString.Invariant($"{a.Icao}\t\tExample Field\tExampleton\tXA\t{a.Lat}\t{a.Lon}\tS")));
        var file = AirportDirectoryTests.Read($"# example\n# countries\nXA\tExampleland\n# airports\n{lines}\n");
        _rig.Dispose();
        _rig = new(_folder, directory: file);
        return file;
    }

    [Fact]
    public void The_file_is_scanned_again_only_when_the_aircraft_moved()
    {
        var file = WithFile(("XEXA", -35, -25));
        _rig.Connect().Parked();
        Assert.Equal(["XEXA"], Near);
        var scans = file.NearScans;
        // Snapshots and samples with the aircraft where it was.
        Assert.Equal(["XEXA"], Near);
        Assert.Equal(["XEXA"], Near);
        _rig.Run(3, _ => Ground());
        Assert.Equal(["XEXA"], Near);
        Assert.Equal(scans, file.NearScans);
        // Moved: scanned once more.
        _rig.Run(1, _ => Ground(lat: -34));
        Assert.Empty(Near);
        Assert.Empty(Near);
        Assert.Equal(scans + 1, file.NearScans);
    }

    private IReadOnlyList<string> Near => _rig.Now.Offer!.Near;

    [Fact]
    public void An_airport_never_planned_is_found_in_the_file()
    {
        WithFile(("XEXA", -35, -25));
        Landed();
        _rig.Connect().Parked();
        Assert.Equal(new SuggestedFrom("XEXA", "sim"), From);
        Assert.Equal(["XEXA"], Near);
    }

    [Fact]
    public void An_airport_in_the_file_and_in_a_plan_is_near_once()
    {
        WithFile(("XEXC", -35, -25));
        Known();
        _rig.Connect().Parked();
        Assert.Equal(Standing, From);
        Assert.Equal(["XEXC"], Near);
    }

    [Fact]
    public void Two_close_airports_leave_From_empty_and_are_both_near()
    {
        // XEXA from the file 3 nm away, XEXC from a plan under the aircraft.
        WithFile(("XEXA", -35 + 3.0 / 60, -25));
        Landed();
        Known();
        _rig.Connect().Parked();
        Assert.Null(From);
        Assert.Equal(["XEXA", "XEXC"], Near);
    }

    [Theory]
    [InlineData("mainMenu")]
    [InlineData("loaded")]
    [InlineData("onGroundUnread")]
    public void A_position_the_sim_does_not_stand_by_gives_no_near_airports(string how)
    {
        WithFile(("XEXA", -35, -25));
        _rig.Connect().Parked();
        Assert.Equal(["XEXA"], Near);
        switch (how)
        {
            case "mainMenu": _rig.Load(mainMenu: true).Run(1, _ => Ground()); break;
            case "loaded": _rig.Load(); break;
            case "onGroundUnread": _rig.Run(1, _ => Ground() with { OnGround = null }); break;
        }
        Assert.Empty(Near);
        Assert.Null(From);
    }

    [Fact]
    public void Nothing_known_gives_no_suggestion()
    {
        _rig.Connect().Parked();
        Assert.Null(From);
    }

    [Theory]
    [InlineData("whole", false)]
    [InlineData("loadedElsewhere", false)]
    [InlineData("silentBeforeOffBlocks", false)]
    [InlineData("closedResumed", false)]
    [InlineData("whole", true)]
    [InlineData("loadedElsewhere", true)]
    [InlineData("silentBeforeOffBlocks", true)]
    [InlineData("closedResumed", true)]
    public void No_flight_adds_or_changes_a_position(string how, bool planned)
    {
        // The planned airport is away from where the flight is, so that a position learned here would show.
        if (planned) Planned(("origin", "XEXC", -34, -25));
        _rig.Connect().Parked();
        Assert.Equal(CommandResult.Ok, Start(Typed("XEXD")));
        _rig.Run(6, _ => Ground());
        if (how == "loadedElsewhere") _rig.Load().Run(6, _ => Ground());
        if (how == "silentBeforeOffBlocks")
        {
            _rig.T += 60;
            _rig.Run(6, _ => Ground());
        }
        if (how == "closedResumed")
        {
            _rig.Run(6, _ => Ground(0, true));
            _rig.Close();
            _rig.T += 60;
            _rig.Connect().Run(6, _ => Ground(0, true));
            Assert.Equal(CommandResult.Ok, _rig.Session.Resume(_rig.Id, At(_rig.T)));
            _rig.Run(6, _ => Ground(0, true));
        }
        _rig.Run(10, t => Ground(10, true, lon: -25 + t * 1e-5)).Climb();
        var lon = _rig.T * 0.001 - 25;
        _rig.Land(lon);
        Assert.Equal(S.OnStand, _rig.Now.Stage.Id);

        Assert.Equal(planned ? ["XEXC"] : [], _rig.Store.LoadAirports("real").Select(a => a.Icao));
        _rig.Connect().Load().Run(6, _ => Ground());
        Assert.NotEqual("sim", From?.Source);
    }

    [Fact]
    public void The_logbook_is_read_when_a_flight_finishes_not_at_every_snapshot_and_a_failure_is_tried_after_the_next()
    {
        var counting = new CountingStore(_rig.Store) { Fail = true };
        var session = new FlightSession(new FlightRecorder(counting), new StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);
        Landed();
        for (var i = 0; i < 5; i++) Assert.Null(session.Snapshot(At(i)).Offer!.From);
        Assert.Equal((1, 2), (counting.Airports, counting.Newest));

        // A flight finishes: everything is read again, all the airports included.
        counting.Fail = false;
        var t = 10;
        void Feed(int n, Func<int, SimSample> sample)
        {
            for (var i = 0; i < n; i++, t++) session.Handle(new SimSampled(At(t), sample(t)));
        }
        session.Handle(new SimConnected(At(t), "MSFS 2024"));
        session.Handle(new SimRunning(At(t), true));
        Feed(6, _ => Ground());
        Feed(10, i => Ground(10, true, lon: -25 + i * 1e-5));
        var start = t;
        Feed(60, i => Air(500 + (i - start) * 35, i));
        var lon = t * 0.001 - 25;
        Feed(10, _ => Ground(30, true, lon: lon));
        Feed(10, _ => Ground(0, false, lon: lon));
        session.Snapshot(At(t));
        Assert.Equal(S.OnStand, session.Snapshot(At(t)).Stage.Id);
        Assert.Equal(CommandResult.Ok, session.Done(session.FlightId!, At(t)));
        Feed(1, _ => Ground(0, false, lon: lon));
        for (var i = 0; i < 5; i++) session.Snapshot(At(t));
        Assert.Equal(2, counting.Airports);
        Assert.Null(counting.LastIds);
    }

    private sealed class CountingStore(IFlightStore inner) : IFlightStore
    {
        public bool Fail;
        public int Airports, Newest;
        public IReadOnlyList<string>? LastIds;
        private static StoreException Broken() => new("store-unavailable", "no");
        public IReadOnlyList<AirportSeen> LoadAirports(string source, IReadOnlyList<string>? flightIds = null)
        {
            Airports++;
            LastIds = flightIds;
            return Fail ? throw Broken() : inner.LoadAirports(source, flightIds);
        }
        public IReadOnlyList<StoredFlight> LoadNewest(string source, int count, bool completedOnly = false)
        {
            Newest++;
            return Fail ? throw Broken() : inner.LoadNewest(source, count, completedOnly);
        }
        public StoredFlight? LoadUnfinished() => inner.LoadUnfinished();
        public IReadOnlyList<TrackRow> LoadTrack(string id) => inner.LoadTrack(id);
        public StoredFlight? Load(string id) => inner.Load(id);
        public IReadOnlyList<RecentFlight> LoadRecent(int count) => inner.LoadRecent(count);
        public void Save(FlightBatch batch) => inner.Save(batch);
        public void RequestResume(string id, DateTimeOffset at) => inner.RequestResume(id, at);
        public void Resume(ResumeBatch batch) => inner.Resume(batch);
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

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void To_is_optional(string? to)
    {
        Assert.Equal(CommandResult.Ok, Start(Typed(to: to)));
        Assert.Null(_rig.Now.Flight!.Start!.To);
    }

    [Theory]
    [InlineData("XEXA", "XEXB", "cargo", CommandResult.UnknownScenario)]
    [InlineData("XEXA", "XEXB", null, CommandResult.UnknownScenario)]
    [InlineData("XEX", null, "justFly", CommandResult.BadCode)]
    [InlineData("xexa", null, "justFly", CommandResult.BadCode)]
    [InlineData("XEXA\n", null, "justFly", CommandResult.BadCode)]
    [InlineData(null, null, "justFly", CommandResult.BadCode)]
    [InlineData("XEXA", "XE", "justFly", CommandResult.BadCode)]
    public void A_refused_Start_changes_nothing(string? from, string? to, string? scenario, CommandResult refusal)
    {
        Assert.Equal(refusal, Start(new(scenario, from, to)));
        Assert.Null(_rig.Now.Flight);
        Assert.Equal(0, _rig.Count("flights"));
    }

    [Fact]
    public void Start_is_refused_while_a_flight_is_open()
    {
        Assert.Equal(CommandResult.Ok, Start());
        Assert.Equal(CommandResult.FlightOpen, Start(Typed("XEXC")));
        _rig.Connect().Parked().Taxi();
        Assert.Equal(CommandResult.FlightOpen, Start(Typed("XEXC")));
        _rig.Close();
        Assert.Equal(FlightStatus.Interrupted, _rig.Now.Flight!.Status);
        Assert.Equal(CommandResult.FlightOpen, Start(Typed("XEXC")));
        Assert.Equal("XEXA", _rig.Now.Flight!.Start!.From);
        Assert.Equal(1, _rig.Count("flights"));
    }

    [Fact]
    public void Start_attaches_to_a_flight_that_began_by_itself()
    {
        _rig.Connect().Parked();
        var id = _rig.Id;
        Assert.Equal(CommandResult.Ok, Start());
        Assert.Equal((id, "XEXA"), (_rig.Id, _rig.Now.Flight!.Start!.From));
        Assert.Equal("XEXA", Stored(id).From);
        Assert.Equal(At(0), _rig.Now.Flight!.StartedAt);
        Assert.True(_rig.Count("track_samples") > 0);
    }

    [Fact]
    public void The_first_usable_sample_sets_the_start_time_and_the_aircraft()
    {
        Start();
        var id = _rig.Id;
        _rig.T = 30;
        _rig.Connect().Run(5, _ => Ground(lat: 0, lon: 0));
        _rig.Load(mainMenu: true).Run(5, _ => Ground());
        Assert.Equal(RecorderState.Waiting, _rig.Now.Recorder.State);
        Assert.Equal(0, _rig.Count("track_samples"));

        _rig.Load().Parked(10);

        var flight = _rig.Now.Flight!;
        Assert.Equal((id, At(40)), (flight.Id, flight.StartedAt));
        Assert.Equal("Example Twinjet", _rig.Store.Load(id)!.AircraftTitle);
        Assert.Equal((S.Prepare, RecorderState.Recording), (_rig.Now.Stage.Id, _rig.Now.Recorder.State));
    }

    [Theory]
    [InlineData("load")]
    [InlineData("close")]
    [InlineData("jump")]
    public void A_started_flight_survives_it(string what)
    {
        _rig.Connect().Parked();
        Start();
        var id = _rig.Id;
        _rig.Pause(1).Pause(0);
        SimSample Other() => Ground(lat: what == "jump" ? 10 : -35) with { AircraftTitle = "Example Turboprop" };

        if (what == "load") _rig.Load();
        else if (what == "close") _rig.Close().Connect();
        _rig.T += 2;
        var from = _rig.T;
        _rig.Run(10, _ => Other());

        var flight = _rig.Now.Flight!;
        Assert.Equal((id, FlightStatus.Open, false, "XEXA"), (flight.Id, flight.Status, flight.Active, flight.Start!.From));
        Assert.Equal(At(from), flight.StartedAt);
        var stored = _rig.Store.Load(id)!;
        Assert.Equal("Example Turboprop", stored.AircraftTitle);
        Assert.Equal(At(0 + 6), stored.Start!.At);
        Assert.All(_rig.Store.LoadTrack(id), r => Assert.True(r.At >= At(from)));
        Assert.All(stored.Stages, s => Assert.True(s.NoticedAt >= At(from)));
        Assert.Equal(1, _rig.Count("flights"));
    }

    [Fact]
    public void An_aircraft_loaded_in_the_air_is_active_at_once()
    {
        Start();
        _rig.Connect().Level(5);
        Assert.True(_rig.Now.Flight!.Active);
    }

    [Fact]
    public void Start_after_On_stand_and_after_Done_begins_a_new_flight()
    {
        Complete();
        var first = _rig.Id;
        Assert.Equal(CommandResult.Ok, Start());
        Assert.NotEqual(first, _rig.Id);
        Assert.Equal((FlightStatus.Open, false), (_rig.Now.Flight!.Status, _rig.Now.Flight.Active));
        Assert.Equal(FlightStatus.Completed, _rig.Store.Load(first)!.Status);
        Assert.Equal(CommandResult.NotCompleted, _rig.Session.Done(first, At(_rig.T)));
    }

    [Fact]
    public void Start_works_after_End_as_incomplete()
    {
        _rig.Connect().Parked().Taxi().Close();
        Assert.Equal(CommandResult.Ok, _rig.Session.EndAsIncomplete(_rig.Id, At(_rig.T)));
        Assert.Equal(CommandResult.Ok, Start());
        Assert.Equal("XEXA", _rig.Now.Flight!.Start!.From);
    }

    [Fact]
    public void Done_is_a_way_back_only()
    {
        Assert.Equal(CommandResult.NotCompleted, _rig.Session.Done("none", At(0)));
        _rig.Connect().Parked();
        Assert.Equal(CommandResult.NotCompleted, _rig.Session.Done(_rig.Id, At(_rig.T)));
        _rig.Taxi().Climb();
        _rig.Land(_rig.T * 0.001 - 25);
        var before = _rig.Query("SELECT * FROM flights");

        Assert.Equal(CommandResult.Ok, _rig.Session.Done(_rig.Id, At(_rig.T)));
        Assert.Equal(CommandResult.Ok, _rig.Session.Done(_rig.Id, At(_rig.T)));

        Assert.True(_rig.Now.Flight!.Closed);
        // Only that it is put away, so that a restart does not bring it back.
        var putAway = before.Select(row => row.Select(v => v is string text ? text.Replace("\"OnStand\":true", "\"OnStand\":false") : v));
        Assert.Equal(putAway, _rig.Query("SELECT * FROM flights"));
    }

    [Fact]
    public void The_sim_name_is_kept_after_a_close()
    {
        Assert.Null(_rig.Now.Sim.LastName);
        _rig.Connect().Close();
        Assert.Equal(((string?)null, "MSFS 2024"), (_rig.Now.Sim.Name, _rig.Now.Sim.LastName));
    }

    [Fact]
    public void Recent_flights_are_read_again_after_a_completion_and_an_End()
    {
        Assert.Empty(_rig.Now.Recent!);
        Start(Typed(to: null));
        Assert.Empty(_rig.Now.Recent!);
        _rig.Connect().Parked().Taxi().Climb();
        _rig.Land(_rig.T * 0.001 - 25);

        var recent = Assert.Single(_rig.Now.Recent!);
        Assert.Equal((_rig.Id, FlightStatus.Completed, "XEXA", (string?)null, "Example Twinjet", S.OnStand),
            (recent.Id, recent.Status, recent.From, recent.To, recent.Aircraft, recent.LastStage!.Value));
        Assert.NotNull(recent.OnBlocksAt);
        Assert.Same(_rig.Now.Recent, _rig.Now.Recent);

        _rig.Run(5, _ => Ground(10, true, lon: _rig.T * 0.001 - 25)).Close();
        _rig.Session.EndAsIncomplete(_rig.Id, At(_rig.T));
        Assert.Equal(2, _rig.Now.Recent!.Count);
    }

    [Fact]
    public void Recent_flights_are_at_most_three_and_read_at_start_up()
    {
        using var folder = new TempFolder();
        using (var store = FlightStore.Open(folder.Db))
            for (var i = 0; i < 5; i++)
                store.Save(new(new StoredFlight { Id = "f" + i, Source = "real", Status = FlightStatus.Completed, StartedAt = At(i), EndedAt = At(i + 1) }, [], [], []));
        using var rig = new Rig(folder);
        Assert.Equal(["f4", "f3", "f2"], rig.Now.Recent!.Select(r => r.Id));
    }

    [Fact]
    public void A_store_that_never_opened_refuses_Start_and_has_no_list()
    {
        var store = new ReopeningStore(() => throw new StoreException("store-unavailable", "locked"));
        var session = new FlightSession(new FlightRecorder(store), new StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);

        Assert.Equal(CommandResult.StoreUnavailable, session.Start(Typed(), At(0)));

        Assert.Null(session.Snapshot(At(0)).Flight);
        Assert.Null(session.Snapshot(At(0)).Recent);
        Assert.Equal(CommandResult.StoreUnavailable, session.Debrief("x", At(0)).Result);
    }

    [Fact]
    public void The_list_is_read_when_the_file_opens_late()
    {
        _rig.Store.Save(new(new StoredFlight { Id = "old", Source = "real", Status = FlightStatus.Completed, StartedAt = At(0) }, [], [], []));
        var locked = true;
        var store = new ReopeningStore(() => locked ? throw new StoreException("store-unavailable", "locked") : FlightStore.Open(_rig.DbPath));
        var session = new FlightSession(new FlightRecorder(store), new StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);
        session.Tick(At(0));
        Assert.Null(session.Snapshot(At(0)).Recent);

        locked = false;
        session.Tick(At(20));

        Assert.Equal("old", Assert.Single(session.Snapshot(At(20)).Recent!).Id);
        store.Dispose();
    }

    [Fact]
    public void A_Start_that_can_not_be_saved_stays_open_and_is_retried()
    {
        var store = new SessionRestartTests.Breakable(_rig.Store) { SaveFails = true };
        var session = new FlightSession(new FlightRecorder(store), new StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);

        Assert.Equal(CommandResult.Ok, session.Start(Typed(), At(0)));
        Assert.Equal(RecorderState.Failed, session.Snapshot(At(0)).Recorder.State);
        Assert.Equal(CommandResult.FlightOpen, session.Start(Typed(), At(1)));

        store.SaveFails = false;
        session.Tick(At(10));
        Assert.Equal(1, _rig.Count("flights"));
    }

    [Fact]
    public void Start_is_refused_while_saving_fails()
    {
        var store = new SessionRestartTests.Breakable(_rig.Store);
        var session = new FlightSession(new FlightRecorder(store), new StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);
        session.Handle(new SimConnected(At(0), "Example sim"));
        var t = 0;
        void Run(int seconds, Func<int, SimSample> sample)
        {
            for (var i = 0; i < seconds; i++, t++) session.Handle(new SimSampled(At(t), sample(t)));
        }
        Run(6, _ => Ground());
        Run(10, s => Ground(10, true, lon: -25 + s * 1e-5));
        Run(60, s => Air(500 + (s - 16) * 35, s));
        var lon = -25 + t * 0.001;
        Run(10, _ => Ground(30, true, lon: lon));
        store.SaveFails = true;
        Run(10, _ => Ground(0, false, lon: lon));
        var done = session.Snapshot(At(t)).Flight!;
        Assert.Equal(FlightStatus.Completed, done.Status);

        Assert.Equal(CommandResult.StoreUnavailable, session.Start(Typed(), At(t)));
        Assert.Equal(done.Id, session.Snapshot(At(t)).Flight!.Id);
    }
}
