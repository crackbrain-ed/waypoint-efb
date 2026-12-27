using WayPoint.Core.Notifications;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Tests.Plugins;
using static WayPoint.Core.Plugins.Contracts.HandlingState;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>Boarding and fuelling are done, told once at the stand.</summary>
public sealed class StandReadyTests : IDisposable
{
    private const string Both = "Boarding and fuelling are done.", Boarded = "Boarding is done.";
    private const int Settled = 10;
    private readonly TempFolder _folder = new();
    private readonly Handler _handler = new();
    private readonly PluginRegistry _plugins;
    private FlightStore? _store;
    private FlightSession _session = null!;
    private int _t;

    /// <summary>One that answers what the test says, under the id of the one in the flow.</summary>
    private sealed class Handler : IPlugin, IGroundHandling
    {
        public PluginManifest Manifest { get; } = TestPlugin.Manifested("gsx");
        /// <summary>Null is no answer.</summary>
        public HandlingStatus? Says { get; set; } = new(NotCalled, NotCalled);

        public Answer<HandlingStatus> Read(OwnValues own) => Says is { } says ? Answer.Of(says) : Answer.CantTell<HandlingStatus>("Busy.");
    }

    public StandReadyTests()
    {
        _plugins = Registries.Start([.. WayPoint.Plugins.BuiltIn.All.Where(p => p().Manifest.Id != "gsx"), () => _handler], _ => { },
            limits: new() { SimLoop = TimeSpan.FromSeconds(30) });
        Open();
    }

    public void Dispose()
    {
        _store?.Dispose();
        _folder.Dispose();
    }

    private void Open()
    {
        _store?.Dispose();
        _store = FlightStore.Open(_folder.Db);
        _session = new FlightSession(new FlightRecorder(_store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => Plans.Setup, plugins: _plugins);
        Connect();
    }

    private void Connect()
    {
        _session.Handle(new SimConnected(At(_t), "MSFS 2024"));
        _session.Handle(new SimFlightLoaded(At(_t), false, true));
        _session.Handle(new SimRunning(At(_t), true));
    }

    private string Start(int seconds = 5)
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.SimBriefOffline), At(_t)));
        Run(seconds);
        return _session.FlightId!;
    }

    private void Run(int seconds, Func<int, SimSample>? sample = null)
    {
        for (var i = 0; i < seconds; i++, _t++)
        {
            _session.Handle(new SimSampled(At(_t), sample?.Invoke(_t) ?? Ground()));
            _session.Tick(At(_t));
        }
    }

    private void Says(int seconds, HandlingState? refuel, HandlingState? boarding, Func<int, SimSample>? sample = null)
    {
        _handler.Says = new(refuel, boarding);
        Run(seconds, sample);
    }

    private FlightAlert? Alert => (_session.Snapshot(At(_t)).Flight?.Alerts ?? []).SingleOrDefault(a => a.Kind == ToastKind.StandReady);

    private static SimSample Rolls(int t) => Ground(10, true, lon: -25 + t * 1e-5);

    [Fact]
    public void Both_done_is_told_once_a_little_after_the_second_and_only_with_its_switch()
    {
        Start();
        List<Toast> on = [], off = [];
        var (rules, without) = (new ToastRules(), new ToastRules());
        void Go(int seconds, HandlingState? refuel, HandlingState? boarding)
        {
            for (var i = 0; i < seconds; i++)
            {
                Says(1, refuel, boarding);
                var now = _session.Snapshot(At(_t));
                on.AddRange(rules.Look(now, new(), inFront: false).OfType<ToastChange.Show>().Select(c => c.Toast));
                off.AddRange(without.Look(now, new() { StandReady = false }, inFront: false).OfType<ToastChange.Show>().Select(c => c.Toast));
            }
        }
        Go(5, Called, Called);
        Go(20, Running, Running);
        Go(10, Running, Done);
        Go(20, Running, NotCalled);
        Go(Settled, Done, NotCalled);
        Assert.Null(Alert);
        Go(1, NotCalled, NotCalled);
        var alert = Alert!;
        Assert.Equal(($"stand:{At(_t - 1).ToUnixTimeMilliseconds()}", "Ready at the stand", Both, false), (alert.Id, alert.Title, alert.Body, alert.Loud));
        Go(60, NotCalled, NotCalled);
        Assert.Equal(alert, Alert);
        // Fuel is called once more: it no longer holds, and it is not told a second time.
        Go(20, Running, NotCalled);
        Assert.Null(Alert);
        Go(10, Done, NotCalled);
        Go(30, NotCalled, NotCalled);
        Assert.Null(Alert);
        Assert.Equal((ToastKind.StandReady, "Ready at the stand", Both), Assert.Single(on.Select(t => (t.Kind, t.Title, t.Body))));
        Assert.Empty(off);
    }

    [Theory]
    [InlineData(NotCalled)]
    [InlineData(NotAvailable)]
    [InlineData(Bypassed)]
    public void Without_a_fuelling_that_was_called_only_the_boarding_is_told(HandlingState refuel)
    {
        Start();
        Says(20, refuel, Running);
        Says(Settled, refuel, Done);
        Assert.Null(Alert);
        Says(1, refuel, NotCalled);
        Assert.Equal(Boarded, Alert?.Body);
    }

    [Fact]
    public void A_fuelling_after_the_boarding_was_told_is_told_once_too()
    {
        Start();
        List<string> told = [];
        var rules = new ToastRules();
        void Go(int seconds, HandlingState? refuel, HandlingState? boarding)
        {
            for (var i = 0; i < seconds; i++)
            {
                Says(1, refuel, boarding);
                told.AddRange(rules.Look(_session.Snapshot(At(_t)), new(), inFront: false).OfType<ToastChange.Show>()
                    .Where(c => c.Toast.Kind == ToastKind.StandReady).Select(c => c.Toast.Body));
            }
        }
        Go(20, NotCalled, Running);
        Go(10, NotCalled, Done);
        Go(20, NotCalled, NotCalled);
        Assert.Equal([Boarded], told);
        Go(5, Called, NotCalled);
        Assert.Null(Alert);
        Go(20, Running, NotCalled);
        Go(10, Done, NotCalled);
        Go(20, NotCalled, NotCalled);
        Assert.Equal([Boarded, Both], told);
        Assert.Equal(Both, Alert?.Body);
        Go(20, NotCalled, Running);
        Assert.Null(Alert);
        Go(10, NotCalled, Done);
        Go(30, NotCalled, NotCalled);
        Assert.Null(Alert);
        Assert.Equal([Boarded, Both], told);
    }

    [Theory]
    [InlineData(NotAvailable)]
    [InlineData(Bypassed)]
    public void A_fuelling_that_was_called_and_then_passed_over_leaves_the_boarding_to_be_told(HandlingState refuel)
    {
        Start();
        Says(5, Called, Running);
        Says(10, refuel, Done);
        Says(1, refuel, NotCalled);
        Assert.Equal(Boarded, Alert?.Body);
    }

    [Fact]
    public void Nothing_is_told_while_the_fuelling_is_called_or_runs_or_without_a_boarding()
    {
        Start();
        Says(20, Running, NotCalled);
        Says(10, Done, NotCalled);
        Says(30, NotCalled, NotCalled);
        Assert.Null(Alert);
        Says(20, Called, Running);
        Says(10, Called, Done);
        Says(30, Called, NotCalled);
        Assert.Null(Alert);
        Says(30, Running, NotCalled);
        Assert.Null(Alert);
        Says(10, Done, NotCalled);
        Says(1, NotCalled, NotCalled);
        Assert.Equal(Both, Alert?.Body);
    }

    [Fact]
    public void A_done_that_jumps_back_and_a_second_run_wait_for_their_own_end()
    {
        Start();
        Says(20, Running, Running);
        Says(10, Done, Running);
        Says(3, NotCalled, Done);
        Says(4, NotCalled, Running);
        Says(Settled, NotCalled, Done);
        Assert.Null(Alert);
        // The fuel runs again before it could be told.
        Says(20, Running, NotCalled);
        Assert.Null(Alert);
        Says(Settled, Done, NotCalled);
        Assert.Null(Alert);
        Says(1, NotCalled, NotCalled);
        Assert.Equal(Both, Alert?.Body);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void After_off_blocks_it_is_gone_and_none_is_told(bool told)
    {
        Start();
        Says(20, Running, Running);
        Says(5, Done, Done);
        if (told) Says(10, NotCalled, NotCalled);
        Assert.Equal(told, Alert is not null);
        Says(1, NotCalled, NotCalled, Rolls);
        Assert.Null(Alert);
        Says(20, NotCalled, NotCalled, Rolls);
        // It stands again, on the way to the runway.
        Says(20, NotCalled, NotCalled, _ => Ground(0, true));
        Assert.Null(Alert);
    }

    [Fact]
    public void A_pushback_that_runs_ends_it()
    {
        Start();
        Says(20, Running, Running);
        Says(5, Done, Done);
        _handler.Says = new(NotCalled, NotCalled) { Pushback = Running };
        Run(20);
        Assert.Null(Alert);
    }

    [Fact]
    public void Risk_1_the_ground_handling_is_only_read()
    {
        Assert.Equal(["Read"], typeof(IGroundHandling).GetMethods().Select(m => m.Name));
        Assert.Equal([Capability.SimRead, Capability.InstallRead, Capability.ProgramClose],
            WayPoint.Plugins.BuiltIn.All.Select(p => p()).Single(p => p is IGroundHandling).Manifest.Capabilities);
    }

    [Fact]
    public void Risk_2_an_empty_fuelling_is_neither_done_nor_not_called()
    {
        Start();
        Says(20, null, Running);
        Says(10, null, Done);
        Says(30, null, NotCalled);
        Assert.Null(Alert);
        // Read again, it says that none was called.
        Says(1, NotCalled, NotCalled);
        Assert.Equal(Boarded, Alert?.Body);
    }

    [Fact]
    public void Risk_2_an_empty_boarding_or_no_answer_tells_nothing_and_takes_nothing_away()
    {
        Start();
        Says(20, Running, null);
        Says(10, Done, null);
        Says(30, NotCalled, null);
        Assert.Null(Alert);
        Says(20, NotCalled, Running);
        Says(5, NotCalled, Done);
        _handler.Says = null;
        Run(20);
        Assert.Null(Alert);
        Says(1, NotCalled, NotCalled);
        Assert.Equal(Both, Alert?.Body);
        _handler.Says = null;
        Run(20);
        Assert.Equal(Both, Alert?.Body);
    }

    [Theory]
    // The end of the one or the other was missed: it stopped, and how is not known.
    [InlineData(NotCalled, Done)]
    [InlineData(Done, NotCalled)]
    public void Risk_2_a_service_whose_end_was_not_seen_is_not_told_as_done(HandlingState refuel, HandlingState boarding)
    {
        Start();
        Says(20, Running, Running);
        Says(10, refuel, boarding);
        Says(60, NotCalled, NotCalled);
        Assert.Null(Alert);
    }

    [Fact]
    public void Risk_2_a_fuelling_that_was_called_and_not_seen_to_run_is_not_told_as_never_called()
    {
        Start();
        Says(5, Called, Running);
        Says(10, NotCalled, Done);
        Says(60, NotCalled, NotCalled);
        Assert.Null(Alert);
    }

    [Fact]
    public void Risk_3_what_is_done_at_the_first_look_is_not_told()
    {
        _handler.Says = new(Done, Done);
        Start();
        Run(20);
        Says(60, NotCalled, NotCalled);
        Assert.Null(Alert);
    }

    [Fact]
    public void Risk_3_a_fuelling_that_is_done_at_the_first_look_is_not_told_as_none()
    {
        _handler.Says = new(Done, NotCalled);
        Start();
        Says(20, Done, Running);
        Says(30, Done, Done);
        Assert.Null(Alert);
    }

    [Fact]
    public void Risk_3_the_next_flight_of_a_session_tells_only_its_own()
    {
        var first = Start();
        Says(20, Running, Running);
        Says(10, Done, Done);
        Says(5, NotCalled, NotCalled);
        var told = Alert!.Id;
        Assert.Equal(CommandResult.Ok, _session.Cancel(first, At(_t)));
        var second = Start(60);
        Assert.NotEqual(first, second);
        Assert.Null(Alert);
        Says(20, Running, Running);
        Says(10, Done, Done);
        Says(1, NotCalled, NotCalled);
        Assert.Equal(Both, Alert?.Body);
        Assert.NotEqual(told, Alert?.Id);
    }

    [Fact]
    public void Risk_3_what_was_done_before_a_restart_is_not_told_and_a_new_run_is()
    {
        // Kept over the restart, as its connect was used. The fuelling still runs.
        var flight = new StoredFlight
        {
            Id = "a", Source = "real", StartedAt = At(0), Status = FlightStatus.Open, LastSavedAt = At(100),
            Services = [new(ServiceSource.Handling, StandService.Boarding, At(10), At(50)), new(ServiceSource.Handling, StandService.Fuel, At(20), null)],
            Start = new(Tools.SimBriefOffline, "XEXA", "XEXB", At(0)), State = new() { Client = new(At(1), null), Detector = new() { LastAt = At(100) } },
        };
        _store!.Save(new(flight, [], [], []) { Services = flight.Services });
        _t = 105;
        Open();
        Says(20, Running, NotCalled);
        Says(10, Done, NotCalled);
        Says(60, NotCalled, NotCalled);
        Assert.Equal("a", _session.FlightId);
        Assert.Null(Alert);
        Says(20, NotCalled, Running);
        Says(10, NotCalled, Done);
        Says(1, NotCalled, NotCalled);
        Assert.Equal(Both, Alert?.Body);
    }

    [Fact]
    public void Risk_3_what_was_done_before_the_sim_closed_is_not_told()
    {
        var id = Start();
        Says(20, Running, Running);
        Says(10, Running, Done);
        _session.Handle(new SimClosed(At(_t)));
        _t += 5;
        _handler.Says = new(Running, NotCalled);
        Connect();
        Run(20);
        Says(10, Done, NotCalled);
        Says(60, NotCalled, NotCalled);
        Assert.Equal(id, _session.FlightId);
        Assert.Null(Alert);
    }
}
