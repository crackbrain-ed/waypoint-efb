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

        /// <summary>Answers in its place, from the sample.</summary>
        public IGroundHandling? Instead { get; set; }

        public Answer<HandlingStatus> Read(OwnValues own)
        {
            Asked++;
            if (Instead is { } other) return other.Read(own);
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

    private static ServiceRow Row(StandService service, int? from, int? to, bool final = false, int run = 1) =>
        new(ServiceSource.Handling, service, from is { } f ? At(f) : null, to is { } t ? At(t) : null) { Final = final, Run = run };

    private static ServiceRow Phase(string phase, int? from, int? to) =>
        new(ServiceSource.Loading, null, from is { } f ? At(f) : null, to is { } t ? At(t) : null, phase);

    // What is made of the states.

    /// <summary>One state a second from second 0; "." is an empty part, "-" no answer, "_" no look at all.</summary>
    private static IReadOnlyList<ServiceRow> Watch(string states, IReadOnlyList<ServiceRow>? rows = null, ServiceWatch? watch = null, int from = 0, int? asOf = null, StandService of = StandService.Boarding)
    {
        watch ??= new();
        rows ??= [];
        for (var i = 0; i < states.Length; i++)
        {
            if (states[i] == '_') continue;
            HandlingState? state = states[i] switch { 'n' => NotCalled, 'c' => Called, 'r' => Running, 'd' => Done, _ => null };
            rows = watch.Look(rows, states[i] == '-' ? null : of == StandService.Pushback ? new HandlingStatus(null, null) { Pushback = state } : new HandlingStatus(null, state), At(from + i), asOf is { } last ? At(last) : null);
        }
        return rows;
    }

    [Theory]
    // Seen from start to end, and back at its start after it: the end stays (B7.5).
    [InlineData("nccrrrdddnnn", 3, 6)]
    [InlineData("nrrd", 1, 3)]
    // Risk 3: a state that jumps out of running or done and is back within seconds: the same run, and its last end.
    [InlineData("nrrddrrddnn", 1, 7)]
    [InlineData("nrrdnncrrdn", 1, 9)]
    // It ran on after its "done", and when that ended was not seen.
    [InlineData("nrrddrrnnnn", 1, null)]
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
    // Under way when it was first looked at: never a start.
    [InlineData("rrrd", null, 3)]
    [InlineData("rrrdnnrrd", null, 8)]
    [InlineData(".rrd", null, 3)]
    // Done without having run: an end alone.
    [InlineData("nccd", null, 3)]
    public void A_run_has_its_start_and_its_end_where_they_were_seen(string states, int? from, int? to)
    {
        var row = Assert.Single(Watch(states));
        Assert.Equal(Row(StandService.Boarding, from, to), row);
        Assert.Equal(from is { } f && to is { } t ? TimeSpan.FromSeconds(t - f) : null, row.Length);
    }

    [Theory]
    [InlineData("nccrrrnnnn", 3, 6)]
    [InlineData("nrrrddnn", 1, 4)]
    // Back at its start for seconds: the same run, and its last end.
    [InlineData("nrrnncrrnn", 1, 8)]
    [InlineData("nrrnddnn", 1, 3)]
    [InlineData("nrr.nn", 1, 4)]
    [InlineData("rrnn", null, 2)]
    // When it was back at its start was not seen, or it is at no start.
    [InlineData("nrr............nn", 1, null, true)]
    [InlineData("nrr____________nn", 1, null, true)]
    [InlineData("nrrccc", 1, null)]
    [InlineData("nrrccnn", 1, null)]
    [InlineData("nrr....", 1, null)]
    public void A_pushback_back_at_its_start_after_it_ran_has_ended(string states, int? from, int? to, bool final = false) =>
        Assert.Equal([Row(StandService.Pushback, from, to, final)], Watch(states, of: StandService.Pushback));

    [Fact]
    public void A_pushback_whose_end_was_not_seen_does_not_go_on_as_the_one_that_runs_after_a_restart()
    {
        var kept = ServiceWatch.Ended(Watch(For("n1 r60 _20 n5"), of: StandService.Pushback));
        Assert.Equal([Row(StandService.Pushback, 1, null, true), Row(StandService.Pushback, null, 260, run: 2)],
            Watch(For("r60 n5"), kept, from: 200, asOf: 86, of: StandService.Pushback));
    }

    [Fact]
    public void A_pushback_called_off_is_none_and_one_called_again_is_another()
    {
        Assert.Empty(Watch("ncccnnn", of: StandService.Pushback));
        Assert.Equal([Row(StandService.Pushback, 1, 61), Row(StandService.Pushback, 101, 131, run: 2)], Watch(For("n1 r60 n20 c20 r30 n5"), of: StandService.Pushback));
    }

    /// <summary>One state for each number of seconds, from second 0: "n5 r60" is 5 s not called and a minute running.</summary>
    private static string For(string said) => string.Concat(said.Split(' ').Select(s => new string(s[0], int.Parse(s[1..]))));

    [Fact]
    public void Each_run_of_a_service_is_a_row_of_its_own()
    {
        // Boarding for 6 min and, 22 min later, for 3 more. "Done" lasts about 10 s.
        Assert.Equal([Row(StandService.Boarding, 5, 365), Row(StandService.Boarding, 1695, 1875, run: 2)], Watch(For("n5 r360 d10 n1300 c20 r180 d10 n9")));
        // Seconds are a jump, more is a new call: 10 s and 11 s after it left running.
        Assert.Equal([Row(StandService.Boarding, 1, 21)], Watch(For("n1 r5 d10 r5 d1")));
        Assert.Equal([Row(StandService.Boarding, 1, 6), Row(StandService.Boarding, 17, 22, run: 2)], Watch(For("n1 r5 d10 n1 r5 d1")));
        // The empty answers before "done" are no other run, and neither is "done" that jumps.
        Assert.Equal([Row(StandService.Boarding, 1, 36)], Watch(For("n1 r5 .30 d5 n2 d5 n9")));
    }

    [Fact]
    public void A_run_whose_end_was_not_seen_keeps_its_row_beside_the_next()
    {
        // Called off, and called again a minute later.
        Assert.Equal([Row(StandService.Boarding, 1, null, true), Row(StandService.Boarding, 66, 71, run: 2)], Watch(For("n1 r5 n60 r5 d1")));
        // "Done" long after it was called off is of a run that was not seen.
        Assert.Equal([Row(StandService.Boarding, 1, null, true), Row(StandService.Boarding, null, 66, run: 2)], Watch(For("n1 r5 n60 d5")));
        Assert.Equal([Row(StandService.Boarding, 1, 6), Row(StandService.Boarding, null, 76, run: 2)], Watch(For("n1 r5 d10 n40 c20 d5")));
    }

    /// <summary>Empty states, no answer and no look at all.</summary>
    [Theory]
    [InlineData('.')]
    [InlineData('-')]
    [InlineData('_')]
    public void Risk2_a_run_of_which_nothing_was_read_for_over_a_minute_has_no_known_end(char silence)
    {
        ServiceRow open = Row(StandService.Boarding, 1, null, true), one = Row(StandService.Boarding, 1, null);
        // A minute of running, half an hour of silence, and it runs again, or is just done.
        Assert.Equal([open, Row(StandService.Boarding, null, 1871, run: 2)], Watch(For($"n1 r60 {silence}1800 r10 d5")));
        Assert.Equal([open], Watch(For($"n1 r60 {silence}1800 d5 n5")));
        Assert.Equal([open, Row(StandService.Boarding, 1866, 1876, run: 2)], Watch(For($"n1 r60 {silence}1800 n5 r10 d5")));
        // Read a minute ago it is the same run, a second later it is not.
        Assert.Equal([Row(StandService.Boarding, 1, 130)], Watch(For($"n1 r60 {silence}59 r10 d5")));
        Assert.Equal([open, Row(StandService.Boarding, null, 131, run: 2)], Watch(For($"n1 r60 {silence}60 r10 d5")));
        // Also when wayPoint starts again in the silence and it runs a moment later.
        if (silence == '_') return;
        var silent = Watch(For($"n1 r60 {silence}1800"));
        Assert.Equal([open], silent);
        Assert.Equal([open, Row(StandService.Boarding, null, 1880, run: 2)], Watch("rrrrrrrrrrd", ServiceWatch.Ended(silent), from: 1870, asOf: 1860));
        Assert.Equal([one], Watch(For($"n1 r60 {silence}30")));
    }

    [Fact]
    public void Risk3_a_state_that_never_rests_does_not_fill_the_book_and_then_nothing_is_told_of_its_service()
    {
        string Again(int times) => string.Concat(Enumerable.Repeat(For("n15 r5 d1"), times));
        var most = Watch(Again(ServiceWatch.MaxRuns));
        Assert.Equal(Enumerable.Range(1, ServiceWatch.MaxRuns), most.Select(r => r.Run));
        Assert.All(most, r => Assert.Equal(TimeSpan.FromSeconds(5), r.Length));
        IReadOnlyList<ServiceRow> fuel = [Row(StandService.Fuel, 1, 2)], more = Watch(Again(500), fuel);
        var none = Row(StandService.Boarding, null, null, true, ServiceWatch.MaxRuns + 1);
        Assert.Equal([fuel[0], none], more);
        // Also after a restart.
        Assert.Equal([none], Watch(For("n2 r5 d1"), [.. ServiceWatch.Cut(ServiceWatch.Ended(more)).Skip(1)], from: 20_000));
        // Jumping by the second it is one run.
        Assert.Single(Watch(string.Concat(Enumerable.Repeat("rd", 500))));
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

    /// <summary>After a restart: open at 1 and last read at 2, looked at again from 100.</summary>
    [Theory]
    [InlineData("rrrdn", 2, 1, 103, false)]
    // Read too long ago, or not known when: it is another run, and its end alone was seen.
    [InlineData("rrrdn", -201, null, 103, false)]
    [InlineData("rrrdn", null, null, 103, false)]
    // No longer running at the first look: when it ended was not seen, and a later run is not this one.
    [InlineData("ddnn", 2, null, null, true)]
    [InlineData("nnrrd", 2, null, null, true, 102, 104)]
    [InlineData("ccrrd", 2, null, null, true, 102, 104)]
    [InlineData("..ddn", 2, null, null, true)]
    // Not told yet.
    [InlineData("..--", 2, 1, null, false)]
    public void Risk2_an_open_start_outlives_a_restart_only_while_its_service_is_still_seen_running(
        string states, int? asOf, int? from, int? to, bool final, int? next = null, int? end = null)
    {
        var first = Row(StandService.Boarding, from, to, final);
        Assert.Equal(next is null ? [first] : [first, Row(StandService.Boarding, next, end, run: 2)], Watch(states, Watch("nrr"), from: 100, asOf: asOf));
    }

    [Fact]
    public void Risk2_what_had_ended_before_a_sim_or_wayPoint_was_gone_is_never_moved()
    {
        var ended = Watch("nrrd");
        var final = Row(StandService.Boarding, 1, 3, true);
        foreach (var kept in new[] { ServiceWatch.Cut(ended), ServiceWatch.Ended(ended) })
        {
            Assert.Equal([final], kept);
            foreach (var states in new[] { "ddnn", "nncc", "..--" }) Assert.Same(kept, Watch(states, kept, from: 600, asOf: 599));
            // What runs then is the next run, with a start only where that was seen.
            Assert.Equal([final, Row(StandService.Boarding, 601, 603, run: 2)], Watch("nrrd", kept, from: 600));
            Assert.Equal([final, Row(StandService.Boarding, null, 602, run: 2)], Watch("rrd", kept, from: 600));
            Assert.Equal([final, Row(StandService.Boarding, null, 615, run: 2)], Watch("n____________rrd", kept, from: 600));
            Assert.Equal([final, Row(StandService.Boarding, null, 602, run: 2)], Watch("ncd", kept, from: 600));
        }
        var open = Watch("nrr");
        Assert.Same(open, ServiceWatch.Ended(open));
        Assert.Equal([Row(StandService.Boarding, null, null)], ServiceWatch.Cut(open));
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
    public void A_sim_that_is_gone_leaves_the_loading_program_s_phases_alone_and_a_restart_ends_those_that_are_no_longer_said()
    {
        var watch = new ServiceWatch();
        IReadOnlyList<ServiceRow> Say(IReadOnlyList<ServiceRow> rows, ServiceWatch to, int at, string phase, int? asOf = null) =>
            to.Look(rows, new LoadingStatus(phase, null), At(at), asOf is { } a ? At(a) : null);
        var rows = Say(Say([], watch, 0, "Idles"), watch, 5, "Loads");
        Assert.Same(rows, ServiceWatch.Cut(rows));
        watch.Forget();
        Assert.Equal([Phase("Loads", 5, 10), Phase("Waits", 10, null)], Say(rows, watch, 10, "Waits"));

        // A restart: still said a moment later, it goes on; said the next day, or another one said, it has no end.
        ServiceWatch after = new(), late = new(), other = new();
        Assert.Equal([Phase("Loads", 5, 40), Phase("Waits", 40, null)], Say(Say(rows, after, 35, "Loads", 5), after, 40, "Waits"));
        var open = Phase("Loads", 5, null) with { Final = true };
        Assert.Equal([open, Phase("Waits", 86_405, null)], Say(Say(rows, late, 86_400, "Loads", 5), late, 86_405, "Waits"));
        Assert.Equal([open], Say(Say(Say(rows, other, 35, "Waits", 5), other, 40, "Loads"), other, 45, "Waits").Where(r => r.Phase == "Loads"));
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

    private GroundView? Part() => _session.Snapshot(At(_t)).Flight!.Ground;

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

    /// <summary>The states of integrations.md 15.7, with example times, from the first look on, through the plugin that reads them.</summary>
    [Fact]
    public void The_order_seen_in_the_sim_gives_each_service_its_times_and_one_notification()
    {
        static int S(string time) => (int)(TimeSpan.Parse(time) - TimeSpan.Parse("10:01:10")).TotalSeconds;
        (int At, string Part, int State)[] seen =
        [
            (0, "boarding", 5), (0, "refuel", 4), (0, "catering", 1), (0, "pushback", 1),
            (S("10:04:25"), "boarding", 6), (S("10:04:33"), "catering", 4), (S("10:05:01"), "refuel", 5), (S("10:05:05"), "boarding", 1),
            (S("10:05:57"), "catering", 5), (S("10:09:35"), "catering", 6), (S("10:09:45"), "catering", 1),
            (S("10:12:59"), "refuel", 6), (S("10:13:09"), "refuel", 1),
            (S("10:17:12"), "pushback", 4), (S("10:17:12"), "boarding", 3), (S("10:17:12"), "refuel", 3), (S("10:17:12"), "catering", 3),
            (S("10:18:54"), "pushback", 5),
            (S("10:21:36"), "pushback", 1), (S("10:21:36"), "boarding", 1), (S("10:21:36"), "refuel", 1), (S("10:21:36"), "catering", 1),
        ];
        _handler.Instead = new WayPoint.Plugins.Gsx.GsxPlugin();
        Open();
        Connect();
        var id = Start();
        HashSet<string> told = [];
        List<(int, GroundView?)> parts = [];
        for (var end = S("10:22:10"); _t < end;)
        {
            Run(1, t => seen.Where(s => s.At <= t).Aggregate(t < S("10:19:15") ? Ground() : t < S("10:21:36") ? Rolls(t) : Ground(0, true, lon: -24.99),
                (sample, s) => sample.Own($"gsx.{s.Part}", s.State)));
            foreach (var alert in _session.Snapshot(At(_t)).Flight!.Alerts ?? []) told.Add($"{alert.Id}: {alert.Body}");
            if (Part() != parts.LastOrDefault().Item2) parts.Add((_t - 1, Part()));
        }
        Assert.Equal(
            [
                Row(StandService.Boarding, null, S("10:04:25")), Row(StandService.Fuel, S("10:05:01"), S("10:12:59")),
                Row(StandService.Catering, S("10:05:57"), S("10:09:35")), Row(StandService.Pushback, S("10:18:54"), S("10:21:36")),
            ], Kept(id));
        Assert.EndsWith(": Boarding and fuelling are done.", Assert.Single(told));
        // Told from off blocks, 5 s after it, until the handling is back at its start.
        (int, GroundView?)[] pushed = [(S("10:19:20"), new GroundView(GroundPart.Pushback, At(S("10:19:15")), GroundSource.Handling)), (S("10:21:36"), null)];
        Assert.Equal(pushed, parts);
        // Back on the stand, with the handling's pushback running once more before the aircraft moves.
        Run(40, _ => Ground(0, false, lon: -24.99).Own("gsx.pushback", 5));
        Assert.Equal((FlightStage.Prepare, null), (_session.Snapshot(At(_t)).Stage.Id, Part()));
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
        Assert.Equal(new GroundView(GroundPart.Pushback, At(from), GroundSource.Handling), Part());
        // A silent sim tells no part.
        Assert.Null(_session.Snapshot(At(_t + 30)).Flight!.Ground);
        _session.Shutdown(At(_t));
        _t += 5;
        Open();
        Connect();
        Run(5, Rolls);
        // Under the question no part is told.
        Assert.Null(Part());
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        Run(5, Rolls);
        Assert.Equal(new GroundView(GroundPart.Pushback, null, GroundSource.Handling), Part());
        var to = Says(3, s => s with { Pushback = Done }, Rolls);
        Assert.Null(Part());
        Assert.Equal([Row(StandService.Pushback, from, to)], Kept(id));

        // The sim closes with the catering under way and the pushback done.
        Says(5, s => s with { Pushback = NotCalled, Catering = Running }, Rolls);
        _session.Handle(new SimClosed(At(_t)));
        _t += 60;
        Connect();
        Run(5, Rolls);
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        Run(3, Rolls);
        var ended = Says(3, s => s with { Catering = Done }, Rolls);
        // Pushed once more: that is not the end of the first one.
        var anew = Says(5, s => s with { Pushback = Running }, Rolls);
        var end = Says(3, s => s with { Pushback = Done }, Rolls);
        Assert.Equal([Row(StandService.Pushback, from, to, true), Row(StandService.Catering, null, ended), Row(StandService.Pushback, anew, end, run: 2)], Kept(id));
    }

    [Theory]
    // The next day, with the sim closed too: done at the first look, or pushed anew.
    [InlineData(86_400, "d", false, false)]
    [InlineData(86_400, "nrd", false, false)]
    [InlineData(86_400, "rd", false, true)]
    // A minute later, and it was over by then.
    [InlineData(60, "nrd", false, false)]
    // A minute later, still running.
    [InlineData(60, "rd", true, true)]
    public void Risk2_a_pushback_that_was_open_at_a_restart_is_no_day_long(int later, string states, bool start, bool end)
    {
        Open();
        Connect();
        var id = Start();
        Run(5);
        var from = Says(20, s => s with { Pushback = Running }, Rolls);
        _session.Shutdown(At(_t));
        _t += later;
        Open();
        _handler.Says = _handler.Says! with { Pushback = states[0] switch { 'n' => NotCalled, 'r' => Running, _ => Done } };
        Connect();
        Run(3, Rolls);
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        var (to, last) = (0, 0);
        foreach (var state in states) (last, to) = (to, Says(3, s => s with { Pushback = state switch { 'n' => NotCalled, 'r' => Running, _ => Done } }, Rolls));
        var first = Row(StandService.Pushback, start ? from : null, end ? to : null, !end);
        // Pushed anew is a run of its own.
        Assert.Equal(states == "nrd" ? [first, Row(StandService.Pushback, last, to, run: 2)] : [first], Kept(id));
    }

    [Fact]
    public void Risk2_a_second_restart_under_the_question_drops_an_open_start()
    {
        Open();
        Connect();
        var id = Start();
        Run(5);
        Says(20, s => s with { Pushback = Running }, Rolls);
        for (var i = 0; i < 2; i++)
        {
            _session.Shutdown(At(_t));
            Open();
            Connect();
            Run(5, Rolls);
        }
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        Run(3, Rolls);
        var to = Says(3, s => s with { Pushback = Done }, Rolls);
        Assert.Equal([Row(StandService.Pushback, null, to)], Kept(id));
    }

    /// <summary>A flight that is kept over a restart at the stand, as its connect was used.</summary>
    private void Dispatched(params ServiceRow[] services)
    {
        var flight = new StoredFlight
        {
            Id = "a", Source = "real", StartedAt = At(0), Status = FlightStatus.Open, LastSavedAt = At(100), Services = services,
            Start = new(Tools.SimBriefOffline, "XEXA", "XEXB", At(0)), State = new() { Client = new(At(1), null), Detector = new() { LastAt = At(100) } },
        };
        using var store = FlightStore.Open(_folder.Db);
        store.Save(new(flight, [], [], []) { Services = flight.Services });
    }

    [Fact]
    public void A_restart_at_the_stand_keeps_the_finished_times_and_the_next_run_stands_beside_them()
    {
        Dispatched(Row(StandService.Boarding, 10, 50), Row(StandService.Fuel, 20, null), Row(StandService.Catering, 60, null), Phase("Loads", 5, 90));
        Open();
        var kept = new[] { Row(StandService.Boarding, 10, 50, true), Row(StandService.Fuel, 20, null), Row(StandService.Catering, 60, null), Phase("Loads", 5, 90) with { Final = true } };
        Assert.Equal(kept, Kept("a"));
        _t = 130;
        Connect();
        // The catering still runs, the fuel does not.
        Says(5, s => s with { Catering = Running });
        var done = Says(5, s => s with { Catering = Done });
        Assert.Equal([kept[0], Row(StandService.Fuel, null, null, true), Row(StandService.Catering, 60, done), kept[3]], Kept("a"));
        var from = Says(5, s => s with { Boarding = Running });
        var to = Says(5, s => s with { Boarding = Done });
        Assert.Equal([kept[0], Row(StandService.Fuel, null, null, true), Row(StandService.Catering, 60, done), kept[3], Row(StandService.Boarding, from, to, run: 2)], Kept("a"));
        // Another flight loaded clears them all the same.
        Load();
        Says(3, s => s with { Boarding = NotCalled, Catering = NotCalled });
        Assert.Empty(Kept("a"));
    }

    /// <summary>The sim was closed too, and nothing says so: the times of the visit before never stand beside those of this one.</summary>
    [Theory]
    [InlineData(100 + 86_400, false)]
    [InlineData(100 + 301, false)]
    [InlineData(100 + 300, true)]
    public void Risk5_finished_times_of_an_earlier_visit_to_the_sim_go_with_the_first_sample(int back, bool same)
    {
        Dispatched(Row(StandService.Boarding, 10, 50), Row(StandService.Fuel, 20, 90), Phase("Loads", 5, 90));
        Open();
        // Asked before the sim is there: this phase is of today.
        for (_t = back - 10; _t < back; _t += 5) _session.LoaderArrived(_session.Generation, Answer.Of(new LoadingStatus(_t == back - 10 ? "Idles" : "Waits", null)), At(_t));
        Connect();
        Run(5);
        var from = Says(5, s => s with { Boarding = Running });
        var to = Says(5, s => s with { Boarding = Done });
        var waits = Phase("Waits", back - 5, null);
        Assert.Equal(same
            ? [Row(StandService.Boarding, 10, 50, true), Row(StandService.Fuel, 20, 90, true), Phase("Loads", 5, 90) with { Final = true }, waits, Row(StandService.Boarding, from, to, run: 2)]
            : [waits, Row(StandService.Boarding, from, to)], Kept("a"));
    }

    [Fact]
    public void A_restart_whose_rows_are_read_only_later_keeps_the_finished_times_too()
    {
        Dispatched(Row(StandService.Boarding, 10, 50));
        using var file = FlightStore.Open(_folder.Db);
        Open(new FailsOnce(file) { FailPlan = true });
        for (_t = 110; _t < 130; _t++) _session.Tick(At(_t));
        Assert.Equal([Row(StandService.Boarding, 10, 50, true)], Kept("a"));
    }

    /// <summary>The last save can be of a time without the sim: the last sample counts, and here there is none.</summary>
    [Fact]
    public void Risk2_a_second_restart_at_the_stand_without_the_sim_drops_an_open_start()
    {
        Dispatched(Row(StandService.Boarding, 10, null));
        Open();
        _recorder.Touch();
        _session.Shutdown(At(5_000));
        Open();
        _t = 5_010;
        Connect();
        Says(5, s => s with { Boarding = Running });
        var to = Says(5, s => s with { Boarding = Done });
        Assert.Equal([Row(StandService.Boarding, null, to)], Kept("a"));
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
        ServiceRow[] one = [Row(StandService.Pushback, 60, 90), Row(StandService.Boarding, 10, 50, true), Row(StandService.Fuel, 5, 9), Row(StandService.Boarding, 70, null, run: 2)], other = [Phase("Loads", 20, null), Phase("Waits", 30, 40)];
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
        // First a restart that can't read them back keeps what had ended.
        Open(new Unread(FlightStore.Open(_folder.Db)));
        Assert.Equal("a", _session.FlightId);
        Assert.Equal([Row(StandService.Boarding, 1, 2, true)], Kept("a"));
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
