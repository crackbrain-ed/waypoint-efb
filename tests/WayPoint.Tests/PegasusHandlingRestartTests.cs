using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Tests.Plugins;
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
        Tools = Support.Programs.All.ToDictionary(t => t, _ => true), Airline = AirlineSite.Parse("airline.example"), HandlePegasus = true,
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

    [Fact]
    public void Once_an_engine_ran_the_asks_say_the_pilots_own_words()
    {
        Booked();
        _session.Handle(new SimSampled(At(18), Ground(0, engines: true)));
        Assert.False(_session.TrackerWants(At(18), TimeSpan.FromSeconds(1)));
        Assert.Equal("In Pegasus press refresh, so your booking shows.", Line());
        Assert.Equal("In Pegasus press Next, then Start Flight.", Line("startPegasus"));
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
                _setup = _setup with { HandlePegasus = false };
                Assert.Null(Turn());
                _setup = _setup with { HandlePegasus = true };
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

    /// <summary>What was pressed stands beside the plan: while that can't be read, no page is pressed on.</summary>
    [Fact]
    public void With_a_plan_that_can_t_be_read_now_nothing_is_pressed()
    {
        Booked();
        _session.Shutdown(At(40));
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
        _plugins = WayPoint.Core.Plugins.PluginRegistry.Start([() => new WayPoint.Plugins.Pegasus.PegasusPlugin()], _ => { });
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
        _setup = _setup with { HandlePegasus = false };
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
    [InlineData(AskId.RefreshPegasus)]
    [InlineData(AskId.StartPegasus)]
    public void Answering_an_ask_ends_the_steps_it_owns(AskId ask)
    {
        // Continue belongs to the refresh ask and Next to the start ask: answering takes their out press back.
        Assert.False(OutAfterAnswering(ask, ask == AskId.RefreshPegasus ? Looks.Notice : Looks.Pilot()));
    }
}
