using WayPoint.Core.Plans;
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

/// <summary>B7: when the services at the stand and the pushback ran, kept with the flight.</summary>
public sealed class ServiceTimesTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly Handler _handler = new();
    private readonly PluginRegistry _plugins;
    private IFlightStore? _store;
    private FlightSession _session = null!;
    private FlightRecorder _recorder = null!;
    private int _t;

    /// <summary>One that answers what the test says, under the id of the one in the flow.</summary>
    private sealed class Handler : IPlugin, IGroundHandling
    {
        public PluginManifest Manifest { get; } = TestPlugin.Manifested("gsx");
        /// <summary>Null is no answer.</summary>
        public HandlingStatus? Says { get; set; } = new(NotCalled, NotCalled) { Catering = NotCalled, Pushback = NotCalled };
        public int Asked { get; private set; }

        public Answer<HandlingStatus> Read(OwnValues own)
        {
            Asked++;
            return Says is { } says ? Answer.Of(says) : Answer.CantTell<HandlingStatus>("Busy.");
        }
    }

    public ServiceTimesTests() => _plugins = Registries.Start(
        [.. WayPoint.Plugins.BuiltIn.All.Where(p => p().Manifest.Id != "gsx"), () => _handler], _ => { }, limits: new() { SimLoop = TimeSpan.FromSeconds(30) });

    public void Dispose()
    {
        _store?.Dispose();
        _folder.Dispose();
    }

    private static ServiceRow Row(StandService service, int? from, int? to) =>
        new(ServiceSource.Handling, service, from is { } f ? At(f) : null, to is { } t ? At(t) : null);

    private static ServiceRow Phase(string phase, int? from, int? to) =>
        new(ServiceSource.Loading, null, from is { } f ? At(f) : null, to is { } t ? At(t) : null, phase);

    // What is made of the states.

    /// <summary>One state a second from second 0; "." is an empty part, "-" no answer, "_" no look at all.</summary>
    private static IReadOnlyList<ServiceRow> Watch(string states, IReadOnlyList<ServiceRow>? rows = null, ServiceWatch? watch = null, int from = 0)
    {
        watch ??= new();
        rows ??= [];
        for (var i = 0; i < states.Length; i++)
        {
            if (states[i] == '_') continue;
            HandlingState? state = states[i] switch { 'n' => NotCalled, 'c' => Called, 'r' => Running, 'd' => Done, _ => null };
            rows = watch.Look(rows, states[i] == '-' ? null : new HandlingStatus(null, state), At(from + i));
        }
        return rows;
    }

    [Theory]
    // Seen from start to end, and back at its start after it: the end stays (B7.5).
    [InlineData("nccrrrdddnnn", 3, 6)]
    [InlineData("nrrd", 1, 3)]
    // Risk 3: called again, and a flicker: the first start and the last end.
    [InlineData("nrrddrrddnn", 1, 7)]
    [InlineData("nrrdnncrrdn", 1, 9)]
    [InlineData("nrrddrrnnnn", 1, 3)]
    [InlineData("nr.r-rd.d-dn", 1, 6)]
    // An empty part between running and done hides nothing, however long it is.
    [InlineData("nrr...............dn", 1, 18)]
    // Risk 2: no "done" was seen, so there is no end: back at the start, empty, or nothing more.
    [InlineData("nrrrrnnnn", 1, null)]
    [InlineData("nrrrr....", 1, null)]
    [InlineData("nrrrr...nnnn", 1, null)]
    [InlineData("nrrrr", 1, null)]
    // Not looked at for longer than a turn can be told: that moment stays empty.
    [InlineData("nrr____________dd", 1, null)]
    [InlineData("nrr-------------dd", 1, null)]
    [InlineData("n____________rrd", null, 15)]
    [InlineData("n............rrd", null, 15)]
    // Under way when it was first looked at: never a start, also not when it is called again.
    [InlineData("rrrd", null, 3)]
    [InlineData("rrrdnnrrd", null, 8)]
    [InlineData(".rrd", null, 3)]
    // Done without having run: an end alone.
    [InlineData("nccd", null, 3)]
    public void A_service_has_its_first_start_and_its_last_end_where_they_were_seen(string states, int? from, int? to)
    {
        var row = Assert.Single(Watch(states));
        Assert.Equal(Row(StandService.Boarding, from, to), row);
        Assert.Equal(from is { } f && to is { } t ? TimeSpan.FromSeconds(t - f) : null, row.Length);
    }

    /// <summary>B7.3: "done" alone is what the flight before left.</summary>
    [Theory]
    [InlineData("nnnncccnnn")]
    [InlineData("..........")]
    [InlineData("----------")]
    [InlineData("dddnnnn")]
    public void Without_a_service_that_ran_nothing_is_kept(string states) => Assert.Empty(Watch(states));

    [Fact]
    public void Each_service_has_its_own_row_and_an_empty_one_has_none()
    {
        var watch = new ServiceWatch();
        IReadOnlyList<ServiceRow> rows = [];
        void Look(int t, HandlingState? refuel, HandlingState? boarding, HandlingState? catering) =>
            rows = watch.Look(rows, new HandlingStatus(refuel, boarding) { Catering = catering }, At(t));
        Look(0, NotCalled, NotCalled, NotCalled);
        Look(1, Running, NotCalled, NotCalled);
        Look(2, Running, Running, Running);
        Look(3, Done, Running, Running);
        Look(4, NotCalled, Done, Running);
        Look(5, NotCalled, NotCalled, Done);
        Assert.Equal([Row(StandService.Fuel, 1, 3), Row(StandService.Boarding, 2, 4), Row(StandService.Catering, 2, 5)], rows);
    }

    [Fact]
    public void The_same_list_comes_back_when_nothing_changed()
    {
        var watch = new ServiceWatch();
        var rows = Watch("nrr", null, watch);
        Assert.Same(rows, Watch("rrr", rows, watch, 3));
        Assert.Same(rows, watch.Look(rows, (LoadingStatus?)null, At(9)));
    }

    /// <summary>After a restart of wayPoint the start in the file counts on; after one of the sim it does not.</summary>
    [Fact]
    public void A_start_from_the_file_goes_on_and_one_of_a_sim_that_is_gone_does_not()
    {
        var kept = Watch("nrr");
        Assert.Equal([Row(StandService.Boarding, 1, 103)], Watch("rrrdn", kept, from: 100));
        // Done when it is first looked at again: when it ended was not seen.
        Assert.Equal(kept, Watch("ddnn", kept, from: 100));
        Assert.Equal([Row(StandService.Boarding, null, 103)], Watch("nrrd", ServiceWatch.Cut(kept), from: 100));
        var ended = Watch("nrd");
        Assert.Same(ended, ServiceWatch.Cut(ended));
    }

    // The loading program.

    private static IReadOnlyList<ServiceRow> Phases(params (int At, string? Phase)[] said)
    {
        var watch = new ServiceWatch();
        return said.Aggregate((IReadOnlyList<ServiceRow>)[], (rows, s) => watch.Look(rows, s.Phase is { } p ? new LoadingStatus(p, null) : null, At(s.At)));
    }

    [Fact]
    public void The_loading_program_s_phases_are_kept_beside_it_and_marked()
    {
        // The one it was in when first asked has no start, and may be of the flight before: no row.
        Assert.Equal([Phase("Loads", 10, 25), Phase("Waits", 25, null)],
            Phases((0, "Idles"), (5, "Idles"), (10, "Loads"), (15, null), (20, "Loads"), (25, "Waits"), (30, "Waits")));
        // First start and last end.
        Assert.Equal([Phase("Loads", 5, 15), Phase("Idles", 10, null)], Phases((0, "Idles"), (5, "Loads"), (10, "Idles"), (12, "Loads"), (15, "Idles")).Select(r => r.Phase == "Idles" ? r with { To = null } : r));
        // Silent for long: when it turned was not seen.
        Assert.Empty(Phases((0, "Idles"), (60, "Loads")));
        Assert.Empty(Phases((0, ""), (5, "Loads"), (10, "")));
    }

    [Fact]
    public void A_long_word_is_cut_and_a_program_that_never_repeats_one_does_not_fill_the_book()
    {
        var rows = Phases([.. Enumerable.Range(0, 100).Select(i => (i, (string?)(i + new string('x', 10_000))))]);
        Assert.Equal(ServiceWatch.MaxPhases, rows.Count);
        Assert.All(rows, r => Assert.Equal(ServiceWatch.PhaseLength, r.Phase!.Length));
    }

    // In a flight.

    private void Open(IFlightStore? store = null)
    {
        _store?.Dispose();
        _store = store ?? FlightStore.Open(_folder.Db);
        _recorder = new FlightRecorder(_store);
        _session = new FlightSession(_recorder, new StageRules(), new SessionRules(), SimSourceKind.Real, () => Plans.Setup, plugins: _plugins);
    }

    private void Connect()
    {
        _session.Handle(new SimConnected(At(_t), "MSFS 2024"));
        _session.Handle(new SimFlightLoaded(At(_t), false, true));
        _session.Handle(new SimRunning(At(_t), true));
    }

    /// <summary>Another flight is loaded in the sim.</summary>
    private void Load() => _session.Handle(new SimFlightLoaded(At(_t), false, false));

    private string Start()
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.SimBriefOffline), At(_t)));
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

    /// <returns>The second it was first said.</returns>
    private int Says(int seconds, Func<HandlingStatus, HandlingStatus> now, Func<int, SimSample>? sample = null)
    {
        _handler.Says = now(_handler.Says!);
        var from = _t;
        Run(seconds, sample);
        return from;
    }

    private static SimSample Rolls(int t) => Ground(10, true, lon: -25 + t * 1e-5);

    private IReadOnlyList<ServiceRow> Kept(string id)
    {
        _session.Shutdown(At(_t));
        Assert.False(_recorder.Failed);
        return _store!.Load(id)!.Services;
    }

    [Fact]
    public void B7_6_the_pushback_is_read_after_the_loading_has_ended_and_nothing_after_the_take_off()
    {
        Open();
        Connect();
        var id = Start();
        Run(5);
        var boarding = Says(20, s => s with { Boarding = Running });
        var catering = Says(20, s => s with { Catering = Running });
        var boarded = Says(5, s => s with { Boarding = Done });
        var catered = Says(5, s => s with { Catering = Done, Boarding = NotCalled });
        // An engine runs: the loading has ended for the flow.
        Says(5, s => s with { Catering = NotCalled }, _ => Ground(0, true));
        var pushed = Says(30, s => s with { Pushback = Running }, Rolls);
        var away = Says(5, s => s with { Pushback = Done }, Rolls);
        Says(20, s => s with { Pushback = NotCalled }, Rolls);
        IReadOnlyList<ServiceRow> all = [Row(StandService.Boarding, boarding, boarded), Row(StandService.Catering, catering, catered), Row(StandService.Pushback, pushed, away)];
        Assert.Equal(all, Kept(id));

        Run(60, t => Air(500 + (t - 100) * 35, t));
        // At the other stand: catering, and one that was not there before.
        var asked = _handler.Asked;
        Says(10, s => s with { Catering = Running, Refuel = Running, Pushback = Running }, _ => Ground(10, true, lon: -24.9));
        Says(10, s => s with { Catering = Done, Refuel = Done, Pushback = Done }, _ => Ground(10, true, lon: -24.9));
        Assert.Equal(asked + 20, _handler.Asked);
        Assert.Equal(id, _session.FlightId);
        Assert.Equal(all, Kept(id));
    }

    [Fact]
    public void Risk2_a_service_without_an_end_stays_open_in_the_file_also_when_the_flight_is_over()
    {
        Open();
        Connect();
        var id = Start();
        Run(5);
        var from = Says(20, s => s with { Boarding = Running });
        Says(5, s => s with { Boarding = null });
        Says(20, s => s with { Boarding = NotCalled }, Rolls);
        Run(60, t => Air(500 + (t - 50) * 35, t));
        Run(10, _ => Ground(30, true, lon: -24.9));
        Run(60, _ => Ground(0, false, lon: -24.9));
        Assert.Equal(FlightStatus.Completed, _session.Snapshot(At(_t)).Flight!.Status);
        var row = Assert.Single(Kept(id));
        Assert.Equal((Row(StandService.Boarding, from, null), (TimeSpan?)null), (row, row.Length));
    }

    [Fact]
    public void Risk5_the_second_flight_of_a_session_has_only_its_own_rows()
    {
        Open();
        Connect();
        var first = Start();
        Run(5);
        var a = Says(20, s => s with { Boarding = Running });
        var b = Says(5, s => s with { Boarding = Done });
        Says(20, s => s with { Boarding = NotCalled }, Rolls);
        Run(60, t => Air(500 + (t - 50) * 35, t));
        Run(10, _ => Ground(30, true, lon: -24.9));
        SimSample Stands(int t) => Ground(0, false, lon: -24.9);
        // The first flight's catering at this stand, still "done" when the next one is dispatched.
        Says(60, s => s with { Catering = Done, Refuel = Running }, Stands);
        Assert.Equal(CommandResult.Ok, _session.Done(first, At(_t)));
        var second = Start();
        Assert.NotEqual(first, second);
        Run(5, Stands);
        // The fuel ran before this flight was: it has no start here.
        var fuelled = Says(5, s => s with { Catering = NotCalled, Refuel = Done }, Stands);
        var c = Says(20, s => s with { Boarding = Running }, Stands);
        var d = Says(5, s => s with { Boarding = Done }, Stands);
        Assert.Equal([Row(StandService.Fuel, null, fuelled), Row(StandService.Boarding, c, d)], Kept(second));
        Assert.Equal([Row(StandService.Boarding, a, b)], Kept(first));
    }

    [Fact]
    public void A_flight_loaded_anew_before_it_moved_begins_its_services_anew_and_a_cancelled_one_leaves_none()
    {
        Open();
        Connect();
        var id = Start();
        Run(5);
        Says(20, s => s with { Boarding = Running });
        Says(5, s => s with { Boarding = Done, Catering = Running });
        Assert.Equal(2, Kept(id).Count);
        _handler.Says = _handler.Says! with { Boarding = NotCalled, Catering = NotCalled };
        Load();
        Run(5);
        Assert.Empty(Kept(id));
        var from = Says(5, s => s with { Boarding = Running });
        Assert.Equal([Row(StandService.Boarding, from, null)], Kept(id));
        // Running at the first look into the next sim flight: what was seen in the one before is no start.
        Says(3, s => s with { Boarding = Called });
        Load();
        Says(3, s => s with { Boarding = Running });
        Assert.Equal([Row(StandService.Boarding, null, null)], Kept(id));
        Assert.Equal(CommandResult.Ok, _session.Cancel(id, At(_t)));
        using var rig = new Rig(_folder);
        Assert.Equal(0, rig.Count("service_times"));
    }

    [Fact]
    public void A_restart_during_the_pushback_keeps_its_start_and_a_sim_that_closed_does_not()
    {
        Open();
        Connect();
        var id = Start();
        Run(5);
        var from = Says(20, s => s with { Pushback = Running }, Rolls);
        _session.Shutdown(At(_t));
        _t += 5;
        Open();
        Connect();
        Run(5, Rolls);
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        Run(5, Rolls);
        var to = Says(3, s => s with { Pushback = Done }, Rolls);
        Assert.Equal([Row(StandService.Pushback, from, to)], Kept(id));

        // Towed once more, and the sim closes under it.
        Says(5, s => s with { Pushback = NotCalled, Catering = Running }, Rolls);
        _session.Handle(new SimClosed(At(_t)));
        _t += 60;
        Connect();
        Run(5, Rolls);
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        Run(3, Rolls);
        var ended = Says(3, s => s with { Catering = Done }, Rolls);
        Assert.Equal([Row(StandService.Pushback, from, to), Row(StandService.Catering, null, ended)], Kept(id));
    }

    [Fact]
    public void The_loading_program_s_answers_reach_the_file_marked()
    {
        Open();
        Connect();
        var id = Start();
        void Loader(string phase)
        {
            _session.LoaderArrived(_session.Generation, Answer.Of(new LoadingStatus(phase, null)), At(_t));
            Run(5);
        }
        Run(5);
        Loader("Idles");
        var from = _t;
        Loader("Loads<b>");
        var to = _t;
        Loader("Waits");
        Assert.Equal([Phase("Loads<b>", from, to), Phase("Waits", to, null)], Kept(id));
        // One that comes after the flight it was asked for changes nothing.
        _session.LoaderArrived(_session.Generation - 1, Answer.Of(new LoadingStatus("Idles", null)), At(_t));
        Assert.Equal(2, Kept(id).Count);
    }

    // Risk 4: the file.

    private static StoredFlight Flight(params ServiceRow[] services) => new()
    {
        Id = "a", Source = "real", StartedAt = At(0), EndedAt = At(1000), Status = FlightStatus.Completed, Services = services,
    };

    [Fact]
    public void A_damaged_row_costs_nothing_and_rows_that_are_not_named_stay()
    {
        using var store = FlightStore.Open(_folder.Db);
        var flight = Flight(Row(StandService.Boarding, 1, 2), Row(StandService.Fuel, null, 3), Phase("Loads", 4, null));
        store.Save(new(flight, [], [], []) { Services = flight.Services });
        store.Save(new(flight, [], [], []));
        Assert.Equal(flight.Services, store.Load("a")!.Services);
        using (var rig = new Rig(_folder)) rig.Query("UPDATE service_times SET service = '<b>' WHERE seq = 0");
        Assert.Equal([.. flight.Services.Skip(1)], store.Load("a")!.Services);
    }

    [Fact]
    public void A_list_of_flights_gives_each_its_own_services_in_their_order()
    {
        using var store = FlightStore.Open(_folder.Db);
        void Save(string id, params ServiceRow[] services) => store.Save(new(Flight() with { Id = id }, [], [], []) { Services = services });
        ServiceRow[] one = [Row(StandService.Pushback, 60, 90), Row(StandService.Boarding, 10, 50)], other = [Phase("Loads", 20, null)];
        Save("a", one);
        Save("none");
        Save("b", other);
        var read = store.LoadNewest("real", 10).ToDictionary(f => f.Id, f => f.Services);
        Assert.Equal(one, read["a"]);
        Assert.Empty(read["none"]);
        Assert.Equal(other, read["b"]);
    }

    public static TheoryData<int> Older => [.. Enumerable.Range(1, FlightStore.NewestVersion - 1)];

    /// <summary>The row counts of every table of an older book are held by <see cref="GapsTests"/>, up to the newest version.</summary>
    [Theory]
    [MemberData(nameof(Older))]
    public void Risk4_a_book_of_each_older_version_opens_twice_and_keeps_service_times_from_then_on(int version)
    {
        using (var store = FlightStore.Open(_folder.Db)) store.Save(new(Flight(), [], [], []));
        using (var rig = new Rig(_folder)) rig.Query(OldBooks.Back(version));
        var flight = Flight(Row(StandService.Boarding, 1, 2));
        using (var store = FlightStore.Open(_folder.Db))
        {
            Assert.Empty(store.Load("a")!.Services);
            store.Save(new(flight, [], [], []) { Services = flight.Services });
        }
        using var again = FlightStore.Open(_folder.Db);
        Assert.Equal(flight.Services, again.Load("a")!.Services);
    }

    /// <summary>Every place that uses the table: the save, the read at a restart, the renewed and the cancelled flight.</summary>
    [Fact]
    public void Risk4_a_file_left_at_version_11_works_without_the_table()
    {
        using (FlightStore.Open(_folder.Db)) { }
        using (var made = new Rig(_folder)) made.Query(OldBooks.Back(11));
        // A folder in the copy's place: it can't be written, so the file stays as it is.
        Directory.CreateDirectory(FlightStore.CopyOf(_folder.Db, 11) + ".part");
        void Works()
        {
            Assert.False(_recorder.Failed);
            using var db = StoreCopy.OpenReadOnly(_folder.Db);
            using var command = db.CreateCommand();
            command.CommandText = "SELECT (SELECT user_version FROM pragma_user_version) * 10 + (SELECT count(*) FROM sqlite_master WHERE name = 'service_times')";
            Assert.Equal(110L, command.ExecuteScalar());
        }

        Open();
        Connect();
        var id = Start();
        Run(5);
        Says(10, s => s with { Boarding = Running });
        Assert.Single(InMemory());
        Works();
        // Held anew, then moved, then a restart and Resume.
        Load();
        Run(5);
        Says(10, s => s with { Pushback = Running }, Rolls);
        Works();
        Assert.Empty(Kept(id));
        Open();
        Connect();
        Run(5, Rolls);
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        Says(5, s => s with { Pushback = Done }, Rolls);
        Works();
        Assert.Empty(Kept(id));
        _store!.Discard(id);
        Assert.Null(_store.Load(id));

        // The next start tries again.
        Directory.Delete(FlightStore.CopyOf(_folder.Db, 11) + ".part");
        _store.Dispose();
        using var again = FlightStore.Open(_folder.Db);
        var flight = Flight(Row(StandService.Boarding, 1, 2));
        again.Save(new(flight, [], [], []) { Services = flight.Services });
        Assert.Single(again.Load("a")!.Services);

        IReadOnlyList<ServiceRow> InMemory() => ((StoredFlight)typeof(FlightSession).GetField("_flight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(_session)!).Services;
    }

    /// <summary>A flight held anew while its rows can't be read keeps them all; the services of the sim that is gone go all the same.</summary>
    [Fact]
    public void Services_of_a_sim_that_is_gone_are_cleared_also_when_the_rows_can_t_be_read_back()
    {
        var flight = new StoredFlight
        {
            Id = "a", Source = "real", StartedAt = At(0), Status = FlightStatus.Open, LastSavedAt = At(1), Services = [Row(StandService.Boarding, 1, 2)],
            Start = new(Tools.SimBriefOffline, "XEXA", "XEXB", At(0)), State = new() { Client = new(At(1), null) },
        };
        using (var store = FlightStore.Open(_folder.Db)) store.Save(new(flight, [], [], []) { Services = flight.Services });
        Open(new Unread(FlightStore.Open(_folder.Db)));
        Assert.Equal("a", _session.FlightId);
        Assert.Single(_store!.Load("a")!.Services);
        _t = 10;
        Connect();
        _session.Handle(new SimClosed(At(_t)));
        Assert.Empty(Kept("a"));
    }

    private sealed class Unread(IFlightStore inner) : Wrapped(inner)
    {
        public override PlanRecord? LoadPlan(string flightId) => throw new StoreException("store-unavailable", "no");
    }
}
