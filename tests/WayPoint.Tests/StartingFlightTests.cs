using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The run of starting programs as the session keeps it: on the flight, over restarts, and on the page.</summary>
public sealed class StartingFlightTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private FlightStore? _store;
    private FlightSession _session = null!;
    private SetupSettings _setup = Plans.Setup with
    {
        Tools = Support.Programs.All.ToDictionary(t => t, _ => true), Airline = AirlineSite.Parse("airline.example"), Vatsim = VatsimId.Parse("9000001"),
    };
    private int _t;

    public StartingFlightTests() => Open();

    public void Dispose()
    {
        _store?.Dispose();
        _folder.Dispose();
    }

    /// <summary>A session on the file, as a program that has just started.</summary>
    private void Open(Func<IFlightStore, IFlightStore>? wrap = null)
    {
        _store?.Dispose();
        _store = FlightStore.Open(_folder.Db);
        _session = new(new FlightRecorder(wrap?.Invoke(_store) ?? _store), new StageRules(), new SessionRules(), setup: () => _setup, plugins: BuiltIns());
        _session.ToolsFound(Support.Programs.All.ToDictionary(t => t, _ => true));
    }

    private void Restart(Func<IFlightStore, IFlightStore>? wrap = null)
    {
        _session.Shutdown(At(_t));
        _t += 60;
        Open(wrap);
    }

    private string Start(string scenario = Tools.JustFly)
    {
        var request = Tools.HasPlan(scenario) ? Plans.Start(scenario, "XMP123") : new StartRequest(scenario, "XEXA", null);
        Assert.Equal(CommandResult.Ok, _session.Start(request, At(++_t)));
        _session.BeginStarts(At(_t), TimeSpan.FromSeconds(_t));
        return _session.FlightId!;
    }

    /// <summary>One look of the run; every program it is not told about does not run.</summary>
    private string? Step(Func<string, bool?>? running = null)
    {
        _t++;
        var look = _session.StartLook(TimeSpan.FromSeconds(_t));
        if (look.Count == 0) return null;
        return _session.StartStep(look.ToDictionary(t => t, t => running is null ? false : running(t)), new HashSet<string>(),
            TimeSpan.FromSeconds(_t), TimeSpan.FromSeconds(_t), At(_t))?.Entry.Tool;
    }

    private FlightView Flight => _session.Snapshot(At(_t)).Flight!;
    private string States => string.Join(" ", Flight.Starting!.Tools.Select(t => $"{t.Id}:{t.State}"));
    private string? Ask(string id) => Flight.Asks.SingleOrDefault(a => a.Id == id)?.State;

    [Theory]
    [InlineData(Tools.JustFly, "activeSky msfs2024")]
    [InlineData(Tools.SimBriefOffline, "activeSky msfs2024")]
    [InlineData(Tools.SimBriefVatsim, "activeSky msfs2024 vpilot")]
    [InlineData(Tools.VamsysOffline, "activeSky msfs2024 pegasus")]
    [InlineData(Tools.VamsysVatsim, "activeSky msfs2024 vpilot pegasus")]
    public void Each_scenario_starts_its_own_programs_and_never_GSX_or_Any2GSX(string scenario, string expected)
    {
        Start(scenario);
        _session.Handle(new WayPoint.Core.Sim.SimConnected(At(_t), "MSFS 2024"));
        List<string> started = [];
        HashSet<string> running = [];
        for (var i = 0; i < 10; i++)
            if (Step(t => running.Contains(t)) is { } tool)
            {
                started.Add(tool);
                running.Add(tool);
            }
        Assert.Equal(expected, string.Join(" ", started));
    }

    [Fact]
    public void A_flight_that_began_by_itself_starts_nothing()
    {
        _session.Handle(new WayPoint.Core.Sim.SimConnected(At(1), "MSFS 2024"));
        _session.Handle(new WayPoint.Core.Sim.SimSampled(At(2), Ground(0, true)));
        _t = 2;
        Assert.NotNull(_session.FlightId);
        _session.BeginStarts(At(3), TimeSpan.FromSeconds(3));
        Assert.Null(Flight.Starting);
        Assert.Empty(_session.StartLook(TimeSpan.FromSeconds(4)));
    }

    [Fact]
    public void GSX_and_Any2GSX_say_With_the_sim_until_they_run()
    {
        Start(Tools.SimBriefOffline);
        _session.ToolsSeen(Support.Programs.All.ToDictionary(t => t, _ => (bool?)false));
        var rows = _session.Snapshot(At(_t)).Tools.ToDictionary(t => t.Id, t => t.State);
        Assert.Equal(("withSim", "withSim", "waiting"), (rows["gsx"], rows["any2gsx"], rows["msfs2024"]));
    }

    [Fact]
    public void The_rows_follow_the_run_and_a_program_closed_later_reads_not_running()
    {
        Start();
        Assert.Equal(ProgramId.ActiveSky, Step());
        string Row(string id) => _session.Snapshot(At(_t)).Tools.Single(t => t.Id == id).State;
        Assert.Equal("starting", Row("activeSky"));
        Step(t => t == ProgramId.ActiveSky);
        Assert.Equal("running", Row("activeSky"));
        // An older poll of the local tools must not undo the newer look.
        _session.ToolsSeen(Support.Programs.All.ToDictionary(t => t, _ => (bool?)false), TimeSpan.FromSeconds(1));
        Assert.Equal("running", Row("activeSky"));
        _session.ToolsSeen(Support.Programs.All.ToDictionary(t => t, _ => (bool?)false), TimeSpan.FromSeconds(_t + 1));
        Assert.Equal("notRunning", Row("activeSky"));
    }

    [Fact]
    public void A_start_ask_is_current_before_the_plans_and_answering_it_is_remembered()
    {
        var id = Start(Tools.SimBriefOffline);
        Assert.Equal(ProgramId.ActiveSky, Step());
        Restart();
        // Not before the programs have been looked for.
        Assert.Equal((null, null), (Ask("startRest"), Ask("startActiveSky")));
        Step();
        Assert.Equal(("current", "waiting", "waiting", "waiting"), (Ask("startRest"), Ask("startActiveSky"), Ask("startMsfs"), Ask("makePlan")));
        Assert.Equal("startRest", Flight.Asks[0].Id);
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.StartActiveSky, At(_t)));
        Assert.Equal(CommandResult.Ok, _session.DoneAsk(id, AskId.StartMsfs, At(_t)));
        Assert.Equal(("skipped", "done", "current"), (Ask("startActiveSky"), Ask("startMsfs"), Ask("makePlan")));
        Assert.Equal(CommandResult.AskClosed, _session.DoneAsk(id, AskId.StartMsfs, At(_t)));
        Assert.Equal(CommandResult.NoAsk, _session.SkipAsk(id, AskId.StartVpilot, At(_t)));
        Restart();
        Step();
        Assert.Equal(("skipped", "done"), (Ask("startActiveSky"), Ask("startMsfs")));
    }

    [Fact]
    public void Restart_while_starting_makes_no_second_attempt()
    {
        var id = Start();
        Assert.Equal(ProgramId.ActiveSky, Step());
        Restart();
        Assert.Equal(id, _session.FlightId);
        for (var i = 0; i < 300; i++) Assert.Null(Step());
        Assert.False(Flight.Starting!.Live);
        Assert.Equal("activeSky:didntStart msfs2024:left", States);
        Assert.Equal(("current", "waiting", "waiting"), (Ask("startRest"), Ask("startActiveSky"), Ask("startMsfs")));
        Assert.All(Flight.Asks.Where(a => a.Id is "startActiveSky" or "startMsfs"), a => Assert.True(a.InRest));
        Assert.Equal(1, WayPoint.Core.Lock.OpenAsks.Count(_session.Snapshot(At(_t))));
        Assert.True(Flight.CanCancel);
        Assert.Equal(CommandResult.Ok, _session.Cancel(id, At(_t)));
    }

    private sealed class RefusesSaves(IFlightStore inner) : Wrapped(inner)
    {
        public bool Refuses;
        public override void Save(FlightBatch batch)
        {
            if (Refuses) throw new StoreException("store-unavailable", "no");
            base.Save(batch);
        }
    }

    private void Release() => _session.ReleaseStarts(At(_t), TimeSpan.FromSeconds(_t));

    private List<string> Run(int steps = 10)
    {
        List<string> started = [];
        for (var i = 0; i < steps; i++)
            if (Step(t => started.Contains(t)) is { } tool) started.Add(tool);
        return started;
    }

    [Fact]
    public void With_the_gate_open_at_the_restart_nothing_is_judged_before_the_programs_and_the_settings_are_known()
    {
        Start();
        _t += 60;
        var setup = _setup;
        _setup = SetupSettings.Unread;
        _store!.Dispose();
        _store = FlightStore.Open(_folder.Db);
        _session = new(new FlightRecorder(_store), new StageRules(), new SessionRules(), setup: () => _setup, plugins: BuiltIns());
        Release();
        Assert.True(Flight.Starting!.Held);
        _setup = setup;
        Release();
        Assert.True(Flight.Starting!.Held);
        _session.ToolsFound(Support.Programs.All.ToDictionary(t => t, _ => true));
        Release();
        Assert.Equal([ProgramId.ActiveSky, ProgramId.Msfs2024], Run());
    }

    [Fact]
    public void A_flight_of_yesterday_starts_nothing_by_itself_and_one_press_does()
    {
        var id = Start();
        Restart();
        _t += 13 * 3600;
        Release();
        Assert.Empty(Run());
        Assert.Equal(("current", "Still to start: Active Sky and MSFS 2024. This flight was started more than 12 hours ago."),
            (Ask("startRest")!, Flight.Asks.Single(a => a.Id == "startRest").Line));
        Assert.Equal(CommandResult.Ok, _session.StartRest(id, At(_t), TimeSpan.FromSeconds(_t)));
        Assert.Equal([ProgramId.ActiveSky, ProgramId.Msfs2024], Run());
    }

    [Fact]
    public void Start_the_rest_is_saved_first_and_pressed_twice_starts_each_once()
    {
        var id = Start();
        Step();
        Restart();
        Step();
        Assert.Equal(CommandResult.NothingHeld, _session.StartRest("other", At(_t), TimeSpan.FromSeconds(_t)));
        Assert.Equal(CommandResult.Ok, _session.StartRest(id, At(_t), TimeSpan.FromSeconds(_t)));
        Assert.Equal(["waiting", "waiting"], _store!.Load(id)!.State.Starts!.Tools.Select(t => t.State));
        Assert.Equal(CommandResult.Ok, _session.StartRest(id, At(_t), TimeSpan.FromSeconds(_t)));
        Assert.Equal([ProgramId.ActiveSky, ProgramId.Msfs2024], Run());
        Assert.Equal(CommandResult.NothingHeld, _session.StartRest(id, At(_t), TimeSpan.FromSeconds(_t)));
    }

    [Fact]
    public void A_press_that_cant_be_saved_changes_nothing()
    {
        var id = Start();
        Step();
        RefusesSaves? file = null;
        Restart(store => file = new RefusesSaves(store));
        Step();
        var before = States;
        file!.Refuses = true;
        Assert.Equal(CommandResult.StoreUnavailable, _session.StartRest(id, At(_t), TimeSpan.FromSeconds(_t)));
        Assert.Equal((before, "current"), (States, Ask("startRest")));
        Assert.Empty(Run());
        file.Refuses = false;
        Assert.Equal(CommandResult.Ok, _session.StartRest(id, At(_t), TimeSpan.FromSeconds(_t)));
        Assert.Equal([ProgramId.ActiveSky, ProgramId.Msfs2024], Run());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void They_run_already_and_Not_this_time_close_the_one_ask(bool done)
    {
        var id = Start();
        Step();
        Restart();
        Step();
        Assert.Equal(CommandResult.Ok, done ? _session.DoneAsk(id, AskId.StartRest, At(_t)) : _session.SkipAsk(id, AskId.StartRest, At(_t)));
        Assert.Null(Ask("startRest"));
        Assert.Equal((done ? "done" : "skipped", 2, 0), (Ask("startMsfs")!, Flight.Starting!.Closed, Flight.Starting.Missing.Count));
        Assert.Equal(CommandResult.NoAsk, _session.DoneAsk(id, AskId.StartRest, At(_t)));
        Restart();
        Assert.Empty(Run());
        Assert.Null(Ask("startRest"));
    }

    [Fact]
    public void A_file_of_1_0_4_stopped_by_its_bug_gets_the_one_press()
    {
        var id = Start();
        _session.Shutdown(At(_t));
        // As 1.0.4 left it: released after a restart, and every program stopped.
        var stored = _store!.Load(id)!;
        var marks = stored.State.Starts!.Tools.Select(t => t with { State = "left", Why = "stopped" }).ToList();
        Assert.True(Saved(stored, new(marks)));
        Open();
        Release();
        Assert.Empty(Run());
        Assert.Equal(("current", true), (Ask("startRest"), Flight.Starting!.CanRest));
    }

    private bool Saved(StoredFlight flight, StartRun run)
    {
        var recorder = new FlightRecorder(_store!);
        recorder.Begin(flight, At(_t), stored: true);
        flight.State.Starts = run;
        recorder.Touch();
        return recorder.Flush(At(_t));
    }

    [Fact]
    public void A_flight_loaded_after_Start_keeps_its_run_and_is_reopened_from_the_file()
    {
        var id = Start();
        Step();
        _session.Handle(new WayPoint.Core.Sim.SimConnected(At(++_t), "MSFS 2024"));
        _session.Handle(new WayPoint.Core.Sim.SimFlightLoaded(At(++_t), false, false));
        Assert.Equal(id, _session.FlightId);
        Assert.True(Flight.Starting!.Live);
        Assert.Equal(ProgramId.Msfs2024, Step(t => t == ProgramId.ActiveSky));
        _session.Handle(new WayPoint.Core.Sim.SimClosed(At(++_t)));
        Assert.True(Flight.Starting!.Live);
        Restart();
        Assert.Equal("activeSky:cantTell msfs2024:didntStart", States);
        // It counts once it was looked for.
        Assert.Equal((0, 0), (Flight.Starting!.Up, Flight.Starting.Missing.Count));
        Step(t => t == ProgramId.ActiveSky);
        Assert.Equal((1, "msfs2024"), (Flight.Starting!.Up, Assert.Single(Flight.Starting.Missing)));
    }

    [Fact]
    public void An_interrupted_flight_starts_nothing_more_also_after_Resume()
    {
        var id = Start();
        Step();
        _session.Handle(new WayPoint.Core.Sim.SimConnected(At(++_t), "MSFS 2024"));
        _session.Handle(new WayPoint.Core.Sim.SimRunning(At(_t), true));
        for (var i = 0; i < 5; i++) _session.Handle(new WayPoint.Core.Sim.SimSampled(At(++_t), Ground(0, true)));
        Assert.True(Flight.Active);
        _session.Handle(new WayPoint.Core.Sim.SimClosed(At(++_t)));
        Assert.Null(Flight.Starting);
        Assert.Null(Step());
        Restart();
        _session.Handle(new WayPoint.Core.Sim.SimConnected(At(++_t), "MSFS 2024"));
        _session.Handle(new WayPoint.Core.Sim.SimRunning(At(_t), true));
        _session.Handle(new WayPoint.Core.Sim.SimSampled(At(++_t), Ground(0, true)));
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(++_t)));
        for (var i = 0; i < 100; i++) Assert.Null(Step());
        Assert.Equal("activeSky:didntStart msfs2024:left", States);
    }

    [Fact]
    public void A_flight_interrupted_before_anything_started_starts_nothing_after_Resume_and_the_rest_is_one_press()
    {
        var id = Start();
        void On()
        {
            Sim(at => new WayPoint.Core.Sim.SimConnected(at, "MSFS 2024"));
            Sim(at => new WayPoint.Core.Sim.SimRunning(at, true));
            for (var i = 0; i < 5; i++) Sim(at => new WayPoint.Core.Sim.SimSampled(at, Ground(0, true)));
        }
        On();
        Assert.True(Flight.Active);
        // Closed and opened again while it flew: the file says open, the flight is taken as interrupted.
        Restart();
        On();
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(++_t)));
        for (var i = 0; i < 20; i++)
        {
            Release();
            Assert.Null(Step(t => t == ProgramId.Msfs2024));
        }
        Assert.Equal((false, "activeSky"), (Flight.Starting!.Held, Assert.Single(Flight.Starting.Missing)));
        Assert.Equal(CommandResult.Ok, _session.StartRest(id, At(_t), TimeSpan.FromSeconds(_t)));
        Assert.Equal(ProgramId.ActiveSky, Step(t => t == ProgramId.Msfs2024));
    }

    private void Sim(Func<DateTimeOffset, WayPoint.Core.Sim.SimSignal> signal) => _session.Handle(signal(At(++_t)));

    private void Fly(int seconds, Func<int, WayPoint.Core.Sim.SimSample> sample)
    {
        for (var i = 0; i < seconds; i++)
        {
            _t++;
            _session.Handle(new WayPoint.Core.Sim.SimSampled(At(_t), sample(i)));
            _session.Tick(At(_t));
        }
    }

    [Fact]
    public void A_flight_completed_on_stand_has_nothing_left_to_start()
    {
        var id = Start();
        Assert.Equal(ProgramId.ActiveSky, Step());
        Sim(at => new WayPoint.Core.Sim.SimConnected(at, "MSFS 2024"));
        Sim(at => new WayPoint.Core.Sim.SimRunning(at, true));
        Fly(6, _ => Ground());
        Fly(10, i => Ground(10, true, lon: -25 + i * 1e-5));
        Fly(60, i => Air(500 + i * 35, i));
        Fly(10, _ => Ground(30, true, lon: -25));
        Fly(10, _ => Ground(0, false, lon: -25));
        Assert.Equal((id, FlightStatus.Completed), (_session.FlightId!, Flight.Status));
        Assert.Empty(_session.StartLook(TimeSpan.FromSeconds(_t + 60)));
        _session.Shutdown(At(_t));
        var stored = _store!.Load(id)!.State.Starts!.Tools;
        Assert.Equal(["didntStart", "left"], stored.Select(t => t.State));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_next_leg_has_a_run_of_its_own_and_what_still_runs_was_already_running(bool closedOne)
    {
        var first = Start();
        Assert.Equal(ProgramId.ActiveSky, Step());
        Sim(at => new WayPoint.Core.Sim.SimConnected(at, "MSFS 2024"));
        Sim(at => new WayPoint.Core.Sim.SimRunning(at, true));
        Fly(6, _ => Ground());
        Fly(10, i => Ground(10, true, lon: -25 + i * 1e-5));
        Fly(60, i => Air(500 + i * 35, i));
        Fly(10, _ => Ground(30, true, lon: -25));
        Fly(10, _ => Ground(0, false, lon: -25));
        Assert.Equal(CommandResult.Ok, _session.FlyOn(first, false, At(_t), TimeSpan.Zero, new WayPoint.Core.VPilot.VPilotState.None()).Result);
        Assert.NotEqual(first, Start());
        // Nothing of the first leg's run is carried over: a program the pilot closed is started again, the others are not.
        string? started = null;
        for (var i = 0; i < 6; i++) started ??= Step(t => !(closedOne && t == ProgramId.ActiveSky));
        Assert.Equal(closedOne ? ProgramId.ActiveSky : null, started);
        if (closedOne) return;
        Assert.All(Flight.Starting!.Tools, t => Assert.Equal("wasRunning", t.State));
        Assert.Null(Ask("startRest"));
    }

    [Fact]
    public void An_MSFS_found_running_at_the_second_look_raises_no_sim_ask_of_the_page()
    {
        var id = Start();
        Step();
        Assert.Equal(ProgramId.Msfs2024, Step(t => t == ProgramId.ActiveSky));
        _session.StartAnswered(id, ProgramId.Msfs2024, WayPoint.Core.Starting.StartResult.AlreadyRunning, TimeSpan.FromSeconds(_t), At(_t));
        Assert.True(Flight.Starting!.CoversSim);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_read_back_that_fails_once_loses_neither_the_flight_nor_the_plan_nor_the_run(bool loadedMeanwhile)
    {
        var id = Start(Tools.SimBriefOffline);
        _session.PlanArrived(_session.PressedTicket(), Plans.Read("matching.json", SimBriefAddress.StaticId(id)), At(++_t));
        Assert.NotNull(Flight.Plan);
        Step();
        Restart(store => new FailsOnce(store) { FailPlan = true });
        Assert.Equal(id, _session.FlightId);
        if (loadedMeanwhile)
        {
            _session.Handle(new WayPoint.Core.Sim.SimConnected(At(++_t), "MSFS 2024"));
            _session.Handle(new WayPoint.Core.Sim.SimFlightLoaded(At(++_t), false, false));
        }
        _session.Tick(At(_t += 10));
        Assert.Equal(id, _session.FlightId);
        Assert.Equal(("seen", true), (Ask("makePlan")!, Flight.Plan is not null));
        Assert.Equal("activeSky:didntStart msfs2024:left vpilot:left".Replace(" vpilot:left", ""), States);
        Restart();
        Assert.Equal((id, true), (_session.FlightId!, Flight.Plan is not null));
    }

    [Fact]
    public void A_file_opened_late_under_a_flight_under_way_drops_the_unused_one()
    {
        var unused = Start();
        _session.Shutdown(At(_t));
        _store!.Dispose();
        var locked = true;
        var reopening = new ReopeningStore(() => locked ? throw new StoreException("store-unavailable", "no") : FlightStore.Open(_folder.Db));
        _session = new(new FlightRecorder(reopening), new StageRules(), new SessionRules(), setup: () => _setup, plugins: BuiltIns());
        _session.Handle(new WayPoint.Core.Sim.SimConnected(At(++_t), "MSFS 2024"));
        _session.Handle(new WayPoint.Core.Sim.SimRunning(At(_t), true));
        for (var i = 0; i < 5; i++) _session.Handle(new WayPoint.Core.Sim.SimSampled(At(++_t), Ground(0, true)));
        var held = _session.FlightId!;
        locked = false;
        _session.Tick(At(_t += 20));
        Assert.Equal(held, _session.FlightId);
        Assert.NotEqual(unused, held);
        Assert.Null(Flight.Interruption);
        _store = null;
        reopening.Dispose();
    }

    [Fact]
    public void A_start_ask_holds_the_bar_and_a_stopped_booking_waits_behind_it()
    {
        _setup = _setup with { BookForMe = true };
        var id = Start(Tools.VamsysOffline);
        Assert.Equal(ProgramId.ActiveSky, Step());
        _session.StartAnswered(id, ProgramId.ActiveSky, WayPoint.Core.Starting.StartResult.NeedsAdmin, TimeSpan.FromSeconds(_t), At(_t));
        _session.Booking(id, new(WayPoint.Core.Booking.BookingAt.SignedOut), At(_t));
        // While the others still start nothing is asked about it.
        Assert.True(Flight.Starting!.Live);
        Assert.Equal((null, "current"), (Ask("startActiveSky"), Ask("makePlan")));
        Assert.Equal("didntStart", Flight.Starting.Tools[0].State);
        while (Flight.Starting!.Live)
            if (Step() is { } tool) _session.StartAnswered(id, tool, WayPoint.Core.Starting.StartResult.NeedsAdmin, TimeSpan.FromSeconds(_t), At(_t));
        Assert.Equal(("current", "waiting"), (Ask("startRest"), Ask("makePlan")));
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.StartRest, At(_t)));
        Assert.Equal("current", Ask("makePlan"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_MSFS_opened_a_day_later_starts_nothing_unless_the_pilot_pressed(bool pressed)
    {
        var id = Start(Tools.VamsysVatsim);
        Assert.Equal(ProgramId.ActiveSky, Step());
        Assert.Equal(ProgramId.Msfs2024, Step(t => t == ProgramId.ActiveSky));
        _session.StartAnswered(id, ProgramId.Msfs2024, WayPoint.Core.Starting.StartResult.NeedsAdmin, TimeSpan.FromSeconds(_t), At(_t));
        Step(t => t == ProgramId.ActiveSky);
        Assert.Contains("once MSFS is ready", Flight.Asks.Single(a => a.Id == "startRest").Line);
        // wayPoint stays open overnight.
        _t += 13 * 3600;
        if (pressed)
        {
            Step(t => t == ProgramId.ActiveSky);
            Assert.Equal(CommandResult.Ok, _session.StartRest(id, At(_t), TimeSpan.FromSeconds(_t)));
            Step(t => t == ProgramId.ActiveSky);
        }
        _session.Handle(new WayPoint.Core.Sim.SimConnected(At(++_t), "MSFS 2024"));
        List<string> started = [];
        for (var i = 0; i < 40; i++)
            if (Step(t => t is ProgramId.ActiveSky or ProgramId.Msfs2024 || started.Contains(t)) is { } tool) started.Add(tool);
        Assert.Equal(pressed ? [ProgramId.VPilot, ProgramId.Pegasus] : [], started);
        if (!pressed) Assert.Equal(("current", true), (Ask("startRest"), Flight.Starting!.CanRest));
    }

    [Fact]
    public void Apps_are_not_looked_for_before_the_settings_are_read()
    {
        _setup = _setup with { Apps = [new("volanta", "Volanta", @"C:\Invented\Volanta.exe", "hash", true, WayPoint.Core.Apps.AppMoment.BeforeSim, false)] };
        var id = Start();
        Assert.Equal(ProgramId.ActiveSky, Step());
        Step(t => t == ProgramId.ActiveSky);
        _session.AppStartAnswered(id, "volanta", WayPoint.Core.Apps.AppStartResult.Started, At(_t));
        Assert.Equal("running", Flight.Starting!.Tools.Single(t => t.Id == "volanta").State);
        var setup = _setup;
        _setup = SetupSettings.Unread;
        Restart();
        Assert.Empty(_session.StartLookApps(TimeSpan.FromSeconds(_t)));
        _setup = setup;
        Assert.Equal(["volanta"], _session.StartLookApps(TimeSpan.FromSeconds(_t)));
    }
}
