using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Tests.Plugins;
using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>A press is in the flight file: whatever happens to the flight afterwards, it is not made again.</summary>
public sealed class PegasusHandlingRestartTests : IDisposable
{
    private static readonly PegasusNames Proven = PegasusNames.Shipped with
    {
        Controls =
        [
            new(PegasusControl.Refresh, "Refresh", true), new(PegasusControl.Start, "Start", true),
            new(PegasusControl.Continue, "Continue", true), new(PegasusControl.Next, "Next", true),
        ],
    };

    private readonly TempFolder _folder = new();
    private FlightStore _store;
    private FlightSession _session;
    private int _turns;
    private SetupSettings _setup = Plans.Setup with
    {
        Tools = Support.Programs.All.ToDictionary(t => t, _ => true), Airline = AirlineSite.Parse("airline.example"), HandleTracker = true,
    };

    public PegasusHandlingRestartTests()
    {
        _store = FlightStore.Open(_folder.Db);
        _session = Open();
    }

    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    private WayPoint.Core.Plugins.PluginRegistry _plugins = SimBriefPlugged.QuietWithTracker;
    private FlightSession Open() => new(new FlightRecorder(_store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup, plugins: _plugins)
    {
        TrackerPresses = Proven.Steps(),
    };

    private void Parked(int from)
    {
        _session.Handle(new SimConnected(At(from), "MSFS 2024"));
        _session.Handle(new SimRunning(At(from), true));
        for (var t = from; t < from + 5; t++)
        {
            _session.Handle(new SimSampled(At(t), Ground()));
            _session.Tick(At(t));
        }
    }

    /// <summary>A booked flight in Prepare whose tools wayPoint started, so it outlives a restart before it moved.</summary>
    private void Booked()
    {
        var found = Support.Programs.All.ToDictionary(t => t, _ => true);
        _session.ToolsFound(found);
        _session.ToolsSeen(found.ToDictionary(t => t.Key, _ => (bool?)false));
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysOffline), At(10)));
        _session.BeginStarts(At(10), TimeSpan.Zero);
        var id = _session.FlightId!;
        var ticket = _session.TakeWantedRead() ?? _session.PlanRead(id, ReadReason.MadeThePlan).Ticket!;
        _session.PlanArrived(ticket, Plans.Read("vamsys.json", SimBriefAddress.StaticId(id)), At(11));
        Parked(12);
    }

    /// <summary>One handling turn on the empty page, where Refresh is the press.</summary>
    private TrackerStep? Turn(PegasusLook? look = null)
    {
        var at = TimeSpan.FromSeconds(10 * ++_turns);
        var given = _session.TrackerTurn(At(20 + _turns), at, true, true, (look ?? Looks.Empty).Told(), _session.TrackerLogNow());
        if (given is not { } press) return null;
        _session.TrackerAnswered(press.FlightId, press.Step, new(PressResult.Pressed), at);
        return press.Step;
    }

    /// <summary>Turns until a press is given: a countdown takes a few.</summary>
    private TrackerStep? Pressed(PegasusLook? look = null)
    {
        for (var i = 0; i < 10; i++)
            if (Turn(look) is { } step) return step;
        return null;
    }

    private string Line(string ask = "refreshPegasus") => _session.Snapshot(At(30 + _turns)).Flight!.Asks.Single(a => a.Id == ask).Line;

    [Theory]
    [InlineData("at the gate", true)]
    [InlineData("moving", false)]
    [InlineData("not on the ground", false)]
    [InlineData("MSFS closed", true)]
    [InlineData("in the menu", true)]
    [InlineData("MSFS lost", false)]
    [InlineData("silent", false)]
    public void Before_the_flight_the_window_comes_back_only_at_rest_or_with_MSFS_closed_or_in_its_menu(string what, bool shows)
    {
        Booked();
        var still = Ground() with { OnRunway = false };
        if (what.StartsWith("MSFS", StringComparison.Ordinal))
        {
            _session.Handle(new SimClosed(At(18)));
            _session.ToolsSeen(Support.Programs.All.ToDictionary(t => t, t => (bool?)(what == "MSFS lost" && t == ProgramList.Sim)));
        }
        else _session.Handle(what == "in the menu" ? new SimFlightLoaded(At(18), true, false) : new SimSampled(At(18), what switch
        {
            "moving" => still with { GroundSpeedKt = 1.5 }, "not on the ground" => still with { OnGround = false }, _ => still,
        }));
        if (what == "silent") _turns = 60;
        TrackerStep? expected = shows ? TrackerStep.Refresh : null;
        Assert.Null(Turn(new(WindowReach.TrayOnly)));
        Assert.Equal(expected, _session.TrackerShows());
        if (shows || what == "MSFS lost") return;
        // Nothing else kept it away.
        _session.Handle(new SimSampled(At(21 + _turns), still));
        Assert.Null(Turn(new(WindowReach.TrayOnly)));
        Assert.Equal(TrackerStep.Refresh, _session.TrackerShows());
    }

    [Fact]
    public void Once_an_engine_ran_the_asks_say_the_pilots_own_words()
    {
        Booked();
        _session.Handle(new SimSampled(At(18), Ground(0, engines: true)));
        Assert.False(_session.TrackerWants(At(18), TimeSpan.FromSeconds(1)));
        Assert.Equal("Your booking is ready.", Line());
        Assert.Equal("Press Next, then Start Flight there.", Line("startPegasus"));
    }

    [Fact]
    public void Once_an_engine_ran_after_the_start_the_ask_says_look_first()
    {
        Booked();
        Assert.Equal(TrackerStep.Next, Pressed(Looks.Pilot()));
        TrackerStep? start = null;
        for (var i = 0; i < 10 && start is null; i++)
        {
            // The start needs a sim that is heard.
            _session.Handle(new SimSampled(At(21 + _turns), Ground()));
            start = Turn(Looks.Booking);
        }
        Assert.Equal(TrackerStep.Start, start);
        _session.Handle(new SimSampled(At(50), Ground(0, engines: true)));
        _session.TrackerWants(At(50), TimeSpan.FromSeconds(1000));
        const string line = "wayPoint pressed Start Flight but sees no tracking. Look in Pegasus first.";
        Assert.Equal(line, Line("startPegasus"));
    }

    [Theory]
    [InlineData("again")]
    [InlineData("loadedAgain")]
    [InlineData("switched")]
    [InlineData("restarted")]
    [InlineData("restartedTwice")]
    public void A_step_is_pressed_once_per_flight(string how)
    {
        Booked();
        Assert.Equal(TrackerStep.Refresh, Pressed());
        var id = _session.FlightId;
        switch (how)
        {
            case "loadedAgain":
                _session.Handle(new SimFlightLoaded(At(30), false, false));
                Parked(31);
                break;
            case "switched":
                _setup = _setup with { HandleTracker = false };
                Assert.Null(Turn());
                _setup = _setup with { HandleTracker = true };
                break;
            case "restarted":
            case "restartedTwice":
                for (var i = 0; i < (how == "restarted" ? 1 : 2); i++)
                {
                    _session.Shutdown(At(40));
                    _store.Dispose();
                    _store = FlightStore.Open(_folder.Db);
                    _session = Open();
                    Parked(41);
                }
                break;
        }
        Assert.Equal(id, _session.FlightId);
        for (var i = 0; i < 5; i++) Assert.Null(Turn());
        Assert.Equal("wayPoint needs you: press refresh in Pegasus.", Line());
    }

    /// <summary>A start pressed just before a backup was restored is in no file any more, and the window may not show it yet.</summary>
    [Theory]
    [InlineData(20, "started", 0)]
    [InlineData(20, "not started", 1)]
    [InlineData(20, "unread", 0)]
    [InlineData(-100, "not started", 1)]
    [InlineData(5000, "not started", 1)]
    public void After_a_restored_backup_the_window_is_looked_at_before_the_start_is_pressed(int restored, string comes, int presses)
    {
        FilingStopTests.Backup(_folder.Db);
        _store.Dispose();
        FilingStopTests.Restore(_folder.Db, restored);
        _store = FlightStore.Open(_folder.Db);
        _session = Open();
        if (comes == "unread")
        {
            var unread = System.Reflection.DispatchProxy.Create<IFlightStore, FilingStopTests.Unreadable>();
            (((FilingStopTests.Unreadable)unread).Inner, ((FilingStopTests.Unreadable)unread).What) = (_store, nameof(IFlightStore.LoadSince));
            _session = new(new FlightRecorder(unread), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup, plugins: _plugins) { TrackerPresses = Proven.Steps() };
        }
        Booked();
        Assert.Equal(comes != "unread" && restored < 0 ? 1 : 0, Starts(30, Looks.Booking));
        if (comes == "started") Assert.Equal(0, Starts(5, Looks.Look(complete: ControlState.Enabled, cancels: 1, line: FlightMatch.Same)));
        Assert.Equal(restored < 0 ? 0 : presses, Starts(60, Looks.Booking));

        int Starts(int turns, PegasusLook look)
        {
            var starts = 0;
            for (var i = 0; i < turns; i++)
            {
                _session.Handle(new SimSampled(At(21 + _turns), Ground()));
                if (Turn(look) == TrackerStep.Start) starts++;
            }
            return starts;
        }
    }

    /// <summary>The page stays as it was before the press, so its button could be pressed again.</summary>
    [Theory]
    [InlineData(TrackerStep.Next, "late")]
    [InlineData(TrackerStep.Next, "lost")]
    [InlineData(TrackerStep.Start, "late")]
    [InlineData(TrackerStep.Start, "lost")]
    [InlineData(TrackerStep.Start, "Pegasus restarted")]
    [InlineData(TrackerStep.Start, "cut off")]
    public void Whatever_becomes_of_the_answer_the_start_is_pressed_once(TrackerStep step, string answer)
    {
        Booked();
        var page = step == TrackerStep.Next ? Looks.Pilot() : Looks.Booking;
        (string Id, TrackerStep Step, TrackerLook)? press = null;
        for (var i = 0; i < 10 && press is null; i++)
        {
            _turns++;
            press = _session.TrackerTurn(At(20 + _turns), TimeSpan.FromSeconds(10 * _turns), true, true, page.Told(), _session.TrackerLogNow());
        }
        Assert.Equal(step, press!.Value.Step);
        if (answer == "cut off")
        {
            _session.Shutdown(At(40));
            _store.Dispose();
            _store = FlightStore.Open(_folder.Db);
            _session = Open();
            Parked(41);
        }
        else
        {
            if (answer == "late") _turns += 720;
            _session.TrackerAnswered(press.Value.Id, step, new(answer == "lost" ? PressResult.CantTell : PressResult.Pressed), TimeSpan.FromSeconds(10 * _turns));
        }
        if (answer == "Pegasus restarted") page = page with { Window = "w2" };
        for (var i = 0; i < 40; i++)
        {
            _session.Handle(new SimSampled(At(21 + _turns), Ground()));
            Assert.Null(Turn(page));
        }
        if (step == TrackerStep.Start) Assert.Contains("Look in Pegasus first.", Line("startPegasus"));
    }

    [Fact]
    public void After_the_hand_came_from_another_wayPoint_the_start_waits_until_one_of_its_would_show()
    {
        Booked();
        _session.HandCame(At(20));
        TrackerStep? Next()
        {
            _session.Handle(new SimSampled(At(21 + _turns), Ground()));
            return Turn(Looks.Booking);
        }
        while (_turns < 59) Assert.Null(Next());
        Assert.Contains(TrackerStep.Start, Enumerable.Range(0, 10).Select(_ => Next()));
    }

    /// <summary>What was pressed stands beside the plan: while that can't be read, no page is pressed on.</summary>
    [Fact]
    public void With_a_plan_that_can_t_be_read_now_nothing_is_pressed()
    {
        Booked();
        _session.Shutdown(At(40));
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
        _plugins = Registries.Start([() => new WayPoint.Plugins.Pegasus.PegasusPlugin()], _ => { });
        _session = Open();
        Parked(41);
        Assert.Null(_session.TrackedFlight());
        foreach (var page in new[] { Looks.Empty, Looks.Notice, Looks.Pilot(), Looks.Booking, Looks.Completed, Looks.Summary })
            Assert.Null(Pressed(page));
        // The same page is pressed on once it is read.
        _session.Shutdown(At(60));
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
        _plugins = SimBriefPlugged.QuietWithTracker;
        _session = Open();
        Parked(61);
        Assert.Equal(TrackerStep.Refresh, Pressed());
    }

    [Theory]
    [InlineData(TrackerStep.Continue)]
    [InlineData(TrackerStep.Next)]
    public void A_recorded_continue_or_next_is_never_pressed_again(TrackerStep step)
    {
        Booked();
        var page = step == TrackerStep.Continue ? Looks.Notice : Looks.Pilot();
        Assert.Equal(step, Pressed(page));
        _session.Shutdown(At(40));
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
        _session = Open();
        Parked(41);
        for (var i = 0; i < 12; i++) Assert.Null(Turn(page));
    }

    [Fact]
    public void A_store_that_cannot_save_gives_no_press()
    {
        var breakable = new SessionRestartTests.Breakable(_store);
        _session = new(new FlightRecorder(breakable), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup, plugins: SimBriefPlugged.QuietWithTracker)
        {
            TrackerPresses = Proven.Steps(),
        };
        Booked();
        breakable.SaveFails = true;
        List<string?> whys = [];
        for (var i = 0; i < 10; i++)
        {
            Assert.Null(Turn());
            whys.Add(_session.TrackerWhy());
        }
        Assert.Contains("the flight can't be saved", whys);
        Assert.Equal("wayPoint needs you: press refresh in Pegasus.", Line());
    }

    [Fact]
    public void The_expected_flight_comes_from_the_picked_plan_and_is_null_without_one()
    {
        Assert.Null(_session.TrackedFlight());
        Booked();
        var flight = _session.TrackedFlight();
        Assert.NotNull(flight);
        Assert.True(flight.Complete);
        Assert.Equal(("XAMPLE1", "XEXA", "XEXB"), (flight.Callsign, flight.From, flight.To));
        _setup = _setup with { HandleTracker = false };
        Assert.Null(_session.TrackedFlight());
    }

    /// <summary>A press given and not answered: the step is out until the pilot's answer takes it back.</summary>
    private bool OutAfterAnswering(AskId ask, PegasusLook page)
    {
        Booked();
        TrackerStep? given = null;
        for (var i = 0; i < 10 && given is null; i++)
            given = _session.TrackerTurn(At(30 + i), TimeSpan.FromSeconds(10 * ++_turns), true, true, page.Told(), _session.TrackerLogNow())?.Step;
        Assert.NotNull(given);
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(_session.FlightId!, ask, At(60)));
        return _session.LeaveTracker(_session.FlightId!, 1) == CommandResult.Ok;
    }

    [Theory]
    [InlineData(AskId.TrackerRefresh)]
    [InlineData(AskId.TrackerStart)]
    public void Answering_an_ask_ends_the_steps_it_owns(AskId ask)
    {
        // Continue belongs to the refresh ask and Next to the start ask: answering takes their out press back.
        Assert.False(OutAfterAnswering(ask, ask == AskId.TrackerRefresh ? Looks.Notice : Looks.Pilot()));
    }

    private const string NoTracking = "wayPoint pressed Start Flight but sees no tracking. Look in Pegasus first.";
    private const string MayBeStarted = "The flight may already be started. Look in Pegasus first.";
    private const string OtherFlight = "Pegasus has another flight loaded, not this one. wayPoint presses nothing there.";
    private const string AsksYou = "Pegasus asks you something. Answer it there: wayPoint presses nothing until then.";

    private static readonly PegasusLook Records = Looks.Look(complete: ControlState.Disabled, cancels: 1, line: FlightMatch.Same, view: PegasusView.Other);

    private static PegasusLook Shows(string page) => page switch
    {
        "records" => Records,
        "listed" => Looks.Card(),
        "noBooking" => Looks.Empty,
        "notStarted" => Looks.Booking,
        "other" => Records with { UserLine = FlightMatch.Differs },
        "asks" => Records with { Question = true, Box = true },
        "notRunning" => new(WindowReach.NotRunning),
        "tray" => new(WindowReach.TrayOnly),
        "unread" => new(WindowReach.CantRead),
        "loading" => Looks.Look(view: PegasusView.Other),
        "noStep" => Looks.Look(cancels: 1, steps: 5, line: FlightMatch.Same, view: PegasusView.Pilot),
        "unknownLine" => Records with { UserLine = FlightMatch.Unknown },
        _ => throw new ArgumentOutOfRangeException(nameof(page)),
    };

    /// <summary>The flight was started in the tracker, and wayPoint was closed and opened again.</summary>
    private void Reopened(string where, bool byWayPoint = true, bool seen = true)
    {
        Booked();
        if (byWayPoint)
        {
            Assert.Equal(TrackerStep.Next, Pressed(Looks.Pilot()));
            for (TrackerStep? start = null; start != TrackerStep.Start;)
            {
                Assert.True(_turns < 20);
                _session.Handle(new SimSampled(At(21 + _turns), Ground()));
                start = Turn(Looks.Booking);
            }
        }
        if (seen) _session.TrackerArrived(_session.FlightId!, new(true, [TrackerSign.TrackingStarted]), At(50));
        Assert.Equal(seen ? "seen" : "current", Start().State);
        if (where != "neverMoved") _session.Handle(new SimSampled(At(51), Ground(0, engines: true)));
        if (where == "inFlight")
            for (var t = 52; t < 70; t++) _session.Handle(new SimSampled(At(t), Air(3000 + t * 20, t)));
        Restarted(where);
    }

    private void Restarted(string where, int at = 80)
    {
        var id = _session.FlightId!;
        _session.Shutdown(At(at));
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
        _session = Open();
        _turns = at - 20;
        Parked(at + 2, where);
        if (where != "neverMoved") Assert.Equal(CommandResult.Ok, _session.Resume(id, At(at + 8)));
        Assert.Equal((id, FlightStatus.Open), (_session.FlightId, _session.Snapshot(At(at + 9)).Flight!.Status));
        Tell();
    }

    private void Parked(int from, string where)
    {
        _aboveGround = where == "inFlight" ? 20000 : null;
        _session.Handle(new SimConnected(At(from), "MSFS 2024"));
        _session.Handle(new SimRunning(At(from), true));
        for (var t = from; t < from + 5; t++)
        {
            _session.Handle(new SimSampled(At(t), where == "inFlight" ? Air(5000, t) : Ground(0, engines: where != "neverMoved")));
            _session.Tick(At(t));
        }
    }

    private double? _aboveGround;
    /// <summary>What the log says at each look; null: nothing new.</summary>
    private TrackerSign? _logSays;
    private AskView Start() => _session.Snapshot(At(30 + _turns)).Flight!.Asks.Single(a => a.Id == "startPegasus");
    private string? NotStarted() => _session.Snapshot(At(30 + _turns)).Flight!.OfPlugins?.GetValueOrDefault("pegasusNotStarted") as string;

    private readonly ToastRules _toasts = new();
    private readonly List<string> _told = [];
    /// <summary>What Windows is given to show, at each look.</summary>
    private void Tell() => _told.AddRange(_toasts.Look(_session.Snapshot(At(30 + _turns)), new(), inFront: false)
        .OfType<ToastChange.Show>().Where(s => s.Toast.Kind == ToastKind.NeedsYou && s.Toast.Tag.Contains("startPegasus", StringComparison.Ordinal)).Select(s => s.Toast.Body));

    /// <summary>Looks as the worker takes them, each only when it is due. None of them may give a press.</summary>
    private void Look(string page, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var now = At(31 + _turns);
            _session.Handle(new SimSampled(now, _aboveGround is { } ft ? Air(5000 + ft, _turns, ft) : Ground(0, engines: _session.Snapshot(At(30 + _turns)).Flight!.Active)));
            _session.TrackerArrived(_session.FlightId!, _logSays is { } sign ? new(true, [sign]) : TrackerRead.Nothing, now);
            var at = TimeSpan.FromSeconds(10 * (_turns + 1));
            var look = Shows(page);
            if (_session.TrackerWants(At(31 + _turns), at))
                Assert.Null(_session.TrackerTurn(At(31 + _turns), at, true, look.Reach != WindowReach.NotRunning, look.Told(), _session.TrackerLogNow()));
            _turns++;
            Tell();
        }
    }

    /// <summary>Null: no question. An ask that is told is told once, however often is looked.</summary>
    [Theory]
    [InlineData("records", null)]
    [InlineData("listed", NoTracking)]
    [InlineData("noBooking", NoTracking)]
    [InlineData("notStarted", NoTracking)]
    [InlineData("other", OtherFlight)]
    [InlineData("asks", AsksYou)]
    [InlineData("notRunning", "Waiting for Pegasus to run.")]
    [InlineData("tray", null)]
    [InlineData("unread", null)]
    [InlineData("loading", null)]
    [InlineData("noStep", null)]
    [InlineData("unknownLine", null)]
    public void A_start_of_before_a_restart_is_looked_at_again_and_never_pressed(string page, string? line)
    {
        // A wait for the tracker to run ends in a question, which is not told a second time.
        var last = page == "notRunning" ? "Pegasus is not running." : line;
        foreach (var where in new[] { "atTheGate", "neverMoved", "inFlight" })
        {
            if (where != "atTheGate") Again();
            Reopened(where);
            Assert.Equal(("seen", null), (Start().State, NotStarted()));
            Look(page, 1);
            // One look is not yet told as a fault.
            Assert.Equal(("seen", null), (Start().State, NotStarted()));
            List<string?> said = [];
            for (var i = 0; i < 12; i++)
            {
                Look(page, 1);
                if (Start().State == "current" && said.LastOrDefault() != Start().Line) said.Add(Start().Line);
            }
            Assert.Equal(new[] { line, last }.Where(l => l is not null).Distinct(), said);
            Assert.Equal(line is null ? "seen" : "current", Start().State);
            if (line is not null) Assert.Equal(last, Start().Line);
            Assert.Equal(line is null ? [] : [line], _told);
            Assert.Equal(page switch
            {
                "records" => null, "asks" => AsksYou, "tray" or "unread" or "loading" or "noStep" or "unknownLine" => MayBeStarted, _ => $"Pegasus hasn't started the flight. {last}",
            }, NotStarted());
        }
    }

    [Theory]
    [InlineData(true, MayBeStarted)]
    [InlineData(false, "wayPoint needs you: start the flight in Pegasus.")]
    public void After_a_restart_the_pilot_starts_a_tracker_that_does_not_run_or_the_flight_there(bool byWayPoint, string line)
    {
        Reopened("atTheGate", byWayPoint);
        var id = _session.FlightId!;
        Look("notRunning", 5);
        Assert.Equal(CommandResult.TrackerOver, _session.LeaveTracker(id, 0));
        Look("notRunning", 8);
        Assert.Equal("Pegasus is not running.", Start().Line);
        Assert.True(_session.MayStartTracker(id));
        Assert.False(_session.MayStartTracker(id));
        Look("notRunning", 8);
        Assert.Equal(CommandResult.Ok, _session.LeaveTracker(id, 0));
        // One that wayPoint pressed before the restart may have been made.
        Assert.Equal(line, Start().Line);
        Look("notRunning", 8);
        Assert.Equal(line, Start().Line);
        Assert.Equal(CommandResult.TrackerOver, _session.LeaveTracker(id, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Gone_on_without_the_tracker_it_stays_left_out_over_a_restart(bool trackedLater)
    {
        _setup = _setup with { StartTools = false };
        Booked();
        for (var i = 0; i < 8; i++) Turn(new(WindowReach.NotRunning));
        Assert.Equal("Pegasus is not running.", Line());
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(_session.FlightId!, AskId.TrackerRefresh, At(21 + _turns)));
        if (trackedLater) _session.TrackerArrived(_session.FlightId!, new(true, [TrackerSign.TrackingStarted]), At(22 + _turns));
        var state = trackedLater ? "seen" : "skipped";
        Assert.Equal((state, null), (Start().State, NotStarted()));
        _session.Handle(new SimSampled(At(51), Ground(0, engines: true)));
        Restarted("atTheGate");
        Look("notRunning", 12);
        Assert.Equal((state, null), (Start().State, NotStarted()));
        Assert.Empty(_told);
    }

    [Fact]
    public void While_the_flights_programs_start_the_tracker_it_is_neither_asked_about_nor_started_a_second_time()
    {
        Booked();
        const string waits = "Waiting for Pegasus to run. Then wayPoint refreshes Pegasus.";
        void Away() { for (var i = 0; i < 8; i++) Turn(new(WindowReach.NotRunning)); }
        Away();
        Assert.Equal(waits, Line());
        string? given = null;
        for (var t = 1; t < 60 && given != ProgramId.Pegasus; t++)
        {
            var at = TimeSpan.FromSeconds(t);
            given = _session.StartStep(_session.StartLook(at).ToDictionary(p => p, p => (bool?)(p == ProgramId.Msfs2024)), new HashSet<string>(), at, at, At(20 + t))?.Entry.Tool;
        }
        Assert.Equal(ProgramId.Pegasus, given);
        Assert.False(_session.MayStartTracker(_session.FlightId!));
        Away();
        Assert.Equal(waits, Line());
    }

    /// <summary>What the log says since Pegasus itself last started decides: true, it followed no flight; false, it did; null, not known.</summary>
    [Theory]
    [InlineData("press saved, not made", true, "notStarted", 1)]
    [InlineData("press saved, not made", null, "notStarted", 0)]
    [InlineData("pressed", true, "notStarted", 1)]
    [InlineData("pressed", false, "notStarted", 0)]
    [InlineData("pressed", null, "notStarted", 0)]
    [InlineData("pressed", true, "records", 0)]
    [InlineData("pressed", true, "other", 0)]
    [InlineData("pressed", true, "asks", 0)]
    [InlineData("pressed", true, "tray", 0)]
    [InlineData("tracking", false, "records", 0)]
    [InlineData("tracking", false, "notStarted", 0)]
    [InlineData("tracking", null, "notStarted", 0)]
    [InlineData("tracking", true, "notStarted", 1)]
    [InlineData("unreadable", true, "notStarted", 0)]
    [InlineData("skipped", true, "notStarted", 0)]
    public void Start_Flight_is_pressed_after_a_restart_only_where_the_log_shows_that_nothing_is_tracked(string point, bool? nothing, string page, int presses)
    {
        if (point == "press saved, not made")
        {
            Booked();
            for (TrackerStep? given = null; given != TrackerStep.Start;)
            {
                Assert.True(++_turns < 10);
                _session.Handle(new SimSampled(At(20 + _turns), Ground()));
                given = _session.TrackerTurn(At(20 + _turns), TimeSpan.FromSeconds(10 * _turns), true, true, Looks.Booking.Told(), _session.TrackerLogNow())?.Step;
            }
            Restarted("neverMoved", 30);
        }
        else Reopened("neverMoved", seen: point == "tracking");
        if (point == "skipped") Assert.Equal(CommandResult.Ok, _session.SkipAsk(_session.FlightId!, AskId.TrackerStart, At(90)));
        // The line of a start just pressed may still come.
        var from = _store.LoadEvents(_session.FlightId!).Last(e => e.Kind == EventKind.TrackerPressed).At + TimeSpan.FromSeconds(60);
        Assert.Equal(presses, Starts(150));
        // Another restart begins from what the file and the log say, never from this run.
        Restarted("neverMoved", 400);
        (nothing, from) = (null, default);
        Assert.Equal(0, Starts(30));

        int Starts(int turns)
        {
            var starts = 0;
            for (var i = 0; i < turns; i++)
            {
                var now = At(21 + _turns);
                _session.Handle(new SimSampled(now, Ground()));
                _session.TrackerArrived(_session.FlightId!, new(point != "unreadable", []) { NothingHeld = _session.AsksHeld ? nothing : null }, now);
                if (Turn(Shows(page)) != TrackerStep.Start) continue;
                starts++;
                Assert.True(now >= from, "pressed too soon");
            }
            return starts;
        }
    }

    [Fact]
    public void Nothing_is_pressed_for_a_flight_of_long_ago_before_the_pilot_goes_on()
    {
        Booked();
        Restarted("neverMoved", 3600 * 14);
        Assert.Null(Pressed(Looks.Pilot()));
        Assert.Equal("longAgo", _session.Snapshot(At(3600 * 14 + 20)).Flight!.AtGate);
        Assert.Equal(CommandResult.Ok, _session.GoOnWithOld(_session.FlightId!));
        Assert.Equal(TrackerStep.Next, Pressed(Looks.Pilot()));
    }

    private void Again()
    {
        _session.Shutdown(At(200));
        _store.Dispose();
        File.Delete(_folder.Db);
        _store = FlightStore.Open(_folder.Db);
        (_session, _turns) = (Open(), 0);
        _told.Clear();
    }

    [Fact]
    public void Close_to_the_ground_nothing_is_asked_and_after_it_once()
    {
        Reopened("inFlight");
        _aboveGround = 1000;
        Look("listed", 8);
        Assert.Equal("seen", Start().State);
        Assert.Empty(_told);
        _aboveGround = 20000;
        Look("listed", 8);
        Assert.Equal(("current", NoTracking), (Start().State, Start().Line));
        Assert.Single(_told);
    }

    [Theory]
    [InlineData("window")]
    [InlineData("log")]
    public void What_was_asked_again_goes_by_itself_once_the_flight_is_recorded(string how)
    {
        Reopened("atTheGate");
        Look("listed", 3);
        Assert.Equal("current", Start().State);
        if (how == "log") _session.TrackerArrived(_session.FlightId!, new(true, [TrackerSign.TrackingStarted]), At(31 + _turns));
        else Look("records", 1);
        Assert.Equal(("seen", null), (Start().State, NotStarted()));
        Look("records", 3);
        Assert.False(_session.TrackerWants(At(31 + _turns), TimeSpan.FromHours(1)));
        Assert.Single(_told);
    }

    /// <summary>A page that comes and goes, and one that can't be read between: it is one fault, told once.</summary>
    [Fact]
    public void A_flight_that_is_not_recorded_is_told_once_whatever_shows_between()
    {
        Reopened("atTheGate");
        foreach (var page in new[] { "notRunning", "loading", "asks", "listed", "tray", "listed", "notRunning", "notStarted" }) Look(page, 3);
        Assert.Single(_told);
        Assert.Equal(NoTracking, Start().Line);
    }

    /// <summary>A line of its log names no flight.</summary>
    [Fact]
    public void A_phase_in_the_log_does_not_hide_that_another_flight_is_recorded()
    {
        Reopened("atTheGate");
        Look("other", 3);
        _session.TrackerArrived(_session.FlightId!, new(true, [TrackerSign.OnGround]), At(31 + _turns));
        Look("other", 3);
        Assert.Equal(("current", OtherFlight), (Start().State, Start().Line));
        Assert.Single(_told);
    }

    /// <summary>A page that can't be read between does not make the log's next line this flight's.</summary>
    [Theory]
    [InlineData(TrackerSign.OnGround)]
    [InlineData(TrackerSign.TrackingStarted)]
    public void Another_flight_that_was_seen_holds_until_this_one_shows(TrackerSign line)
    {
        Reopened("atTheGate");
        Look("other", 3);
        Look("tray", 2);
        _logSays = line;
        Look("tray", 3);
        Assert.Equal("current", Start().State);
        Look("other", 3);
        Assert.Equal(("current", OtherFlight), (Start().State, Start().Line));
        Assert.Single(_told);
        Look("records", 1);
        Assert.Equal("seen", Start().State);
    }

    [Theory]
    [InlineData("atTheGate", TrackerSign.OnGround)]
    [InlineData("neverMoved", TrackerSign.OnGround)]
    [InlineData("inFlight", TrackerSign.Flying)]
    public void A_phase_in_the_log_is_not_this_flight_recorded(string where, TrackerSign phase)
    {
        Reopened(where);
        _logSays = phase;
        Look("listed", 4);
        Assert.Equal(("current", NoTracking, $"Pegasus hasn't started the flight. {NoTracking}"), (Start().State, Start().Line, NotStarted()));
        Assert.Single(_told);
    }

    /// <summary>It may well be recorded: nothing is asked, and nothing is said to have failed.</summary>
    [Theory]
    [InlineData("atTheGate", TrackerSign.OnGround, true)]
    [InlineData("neverMoved", TrackerSign.OnGround, true)]
    [InlineData("inFlight", TrackerSign.Flying, true)]
    [InlineData("neverMoved", TrackerSign.OnGround, false)]
    [InlineData("atTheGate", TrackerSign.OnGround, false)]
    [InlineData("inFlight", TrackerSign.Flying, false)]
    public void With_the_window_hidden_a_phase_in_the_log_raises_nothing(string where, TrackerSign phase, bool seen)
    {
        Reopened(where, seen: seen);
        _logSays = phase;
        for (var i = 0; i < 12; i++)
        {
            Look("tray", 1);
            Assert.True(NotStarted() is null or MayBeStarted, NotStarted());
            if (Start().State != "seen") Assert.Equal(MayBeStarted, Start().Line);
        }
        Assert.Empty(_told);
        if (seen || where == "inFlight") Assert.Equal("seen", Start().State);
        Look("listed", 3);
        Assert.Equal(("current", NoTracking), (Start().State, Start().Line));
        Assert.Single(_told);
    }

    [Fact]
    public void A_start_of_the_pilots_own_that_can_t_be_told_any_more_is_looked_at_first()
    {
        Reopened("neverMoved", byWayPoint: false);
        Look("listed", 3);
        Look("tray", 3);
        Assert.Equal(("current", "Look in Pegasus first. It may already be tracking."), (Start().State, Start().Line));
        Assert.Single(_told);
    }

    [Fact]
    public void Each_restart_tells_once()
    {
        Reopened("atTheGate");
        Look("listed", 5);
        Assert.Single(_told);
        Restarted("atTheGate", 120);
        Look("listed", 5);
        Assert.Equal(("current", NoTracking), (Start().State, Start().Line));
        Assert.Equal(2, _told.Count);
    }

    [Theory]
    [InlineData("listed", MayBeStarted, NoTracking)]
    [InlineData("tray", MayBeStarted, MayBeStarted)]
    [InlineData("records", MayBeStarted, null)]
    public void A_start_whose_tracking_was_never_seen_is_not_said_to_have_failed_before_it_is_known(string page, string before, string? after)
    {
        Reopened("neverMoved", seen: false);
        Assert.True(_session.TrackerWants(At(31 + _turns), TimeSpan.FromSeconds(10 * _turns)));
        Assert.Equal((before, null), (Start().Line, NotStarted()));
        Look(page, 8);
        Assert.Equal(after is null ? "seen" : "current", Start().State);
        if (after is not null) Assert.Equal(after, Start().Line);
        Assert.Equal(page == "listed" ? 1 : 0, _told.Count);
    }

    /// <summary>The pilot started it by hand: wayPoint does not make a first press of its own out of that.</summary>
    [Fact]
    public void A_start_of_the_pilots_own_is_asked_for_again_and_not_pressed()
    {
        Reopened("neverMoved", byWayPoint: false);
        Look("notStarted", 20);
        Assert.Equal(("current", "wayPoint needs you: start the flight in Pegasus."), (Start().State, Start().Line));
        Assert.Single(_told);
    }

    [Theory]
    [InlineData("skipped")]
    [InlineData("done")]
    public void The_pilots_answer_ends_the_look(string answer)
    {
        Reopened("atTheGate");
        Look("listed", 3);
        if (answer == "skipped") Assert.Equal(CommandResult.Ok, _session.SkipAsk(_session.FlightId!, AskId.TrackerStart, At(31 + _turns)));
        // A first Done is asked about, the second closes it.
        else for (var i = 0; i < 2; i++) Assert.Equal(CommandResult.Ok, _session.DoneAsk(_session.FlightId!, AskId.TrackerStart, At(31 + _turns)));
        Look("listed", 5);
        Assert.Equal(answer, Start().State);
        Assert.False(_session.TrackerWants(At(31 + _turns), TimeSpan.FromHours(1)));
        Assert.Single(_told);
        if (answer != "skipped") return;
        Restarted("atTheGate", 120);
        Look("listed", 5);
        Assert.Equal("skipped", Start().State);
        Assert.Single(_told);
    }
}
