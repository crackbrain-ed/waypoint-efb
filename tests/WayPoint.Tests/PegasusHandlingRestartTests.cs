using WayPoint.Core.Pegasus;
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
        Tools = Tools.Programs.ToDictionary(Tools.Id, _ => true), Airline = AirlineSite.Parse("airline.example"), HandlePegasus = true,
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

    private FlightSession Open() => new(new FlightRecorder(_store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup)
    {
        PegasusNames = Proven,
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
        var found = Tools.Programs.ToDictionary(t => t, _ => true);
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
    private PegasusStep? Turn(PegasusLook? look = null)
    {
        var at = TimeSpan.FromSeconds(10 * ++_turns);
        var given = _session.PegasusTurn(At(20 + _turns), at, true, true, look ?? Looks.Empty, _session.PegasusLogNow());
        if (given is not { } press) return null;
        _session.PegasusAnswered(press.FlightId, press.Step, new(PressResult.Pressed), at);
        return press.Step;
    }

    /// <summary>Turns until a press is given: a countdown takes a few.</summary>
    private PegasusStep? Pressed(PegasusLook? look = null)
    {
        for (var i = 0; i < 10; i++)
            if (Turn(look) is { } step) return step;
        return null;
    }

    private string? Note() => _session.Snapshot(At(30 + _turns)).Flight!.Asks.Single(a => a.Id == "refreshPegasus").Note;

    [Fact]
    public void An_engine_that_ran_is_told_on_the_open_ask()
    {
        Booked();
        Assert.Null(Note());
        _session.Handle(new SimSampled(At(18), Ground(0, engines: true)));
        Assert.False(_session.PegasusWants(At(18), TimeSpan.FromSeconds(1)));
        var asks = _session.Snapshot(At(18)).Flight!.Asks;
        Assert.Equal("An engine ran or the aircraft moved, so wayPoint presses nothing more in Pegasus. Start the flight there yourself.", Assert.Single(asks, a => a.Note is not null).Note);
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
        Assert.Equal(PegasusStep.Refresh, Pressed());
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
        Assert.NotNull(Note());
    }

    [Theory]
    [InlineData(PegasusStep.Continue)]
    [InlineData(PegasusStep.Next)]
    public void A_recorded_continue_or_next_is_never_pressed_again(PegasusStep step)
    {
        Booked();
        var page = step == PegasusStep.Continue ? Looks.Notice : Looks.Pilot();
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
        _session = new(new FlightRecorder(breakable), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup)
        {
            PegasusNames = Proven,
        };
        Booked();
        breakable.SaveFails = true;
        Assert.Null(Pressed());
        Assert.Equal("wayPoint can't save the flight, so it pressed nothing.", Note());
    }

    [Fact]
    public void The_expected_flight_comes_from_the_picked_plan_and_is_null_without_one()
    {
        Assert.Null(_session.PegasusFlight());
        Booked();
        var flight = _session.PegasusFlight();
        Assert.NotNull(flight);
        Assert.True(flight.Complete);
        Assert.Equal(("XAMPLE1", "XEXA", "XEXB"), (flight.Callsign, flight.From, flight.To));
        _setup = _setup with { HandlePegasus = false };
        Assert.Null(_session.PegasusFlight());
    }

    /// <summary>A press given and not answered: the step is out until the pilot's answer takes it back.</summary>
    private bool OutAfterAnswering(AskId ask, PegasusLook page)
    {
        Booked();
        PegasusStep? given = null;
        for (var i = 0; i < 10 && given is null; i++)
            given = _session.PegasusTurn(At(30 + i), TimeSpan.FromSeconds(10 * ++_turns), true, true, page, _session.PegasusLogNow())?.Step;
        Assert.NotNull(given);
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(_session.FlightId!, ask, At(60)));
        return _session.LeavePegasus(_session.FlightId!, 1) == CommandResult.Ok;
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
