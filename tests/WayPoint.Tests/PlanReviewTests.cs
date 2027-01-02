using WayPoint.Tests.Plugins;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Replay;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>What a replaced flight, a late press and a corrected plan must not carry over.</summary>
public sealed class PlanReplacedTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly FlightStore _store;
    private readonly FlightSession _session;
    private static readonly StartRequest Offline = Plans.Start(Tools.SimBriefOffline);

    public PlanReplacedTests()
    {
        _store = FlightStore.Open(_folder.Db);
        _session = new(new FlightRecorder(_store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => Plans.Setup, plugins: BuiltIns());
    }

    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    private FlightView Flight => _session.Snapshot(At(500)).Flight!;
    private CheckView Origin => Flight.Checks.Single(c => c.Id == "atOrigin");
    private string Ask(string id) => Flight.Asks.Single(a => a.Id == id).State;

    private void Connect(int t)
    {
        _session.Handle(new SimConnected(At(t), "MSFS 2024"));
        _session.Handle(new SimRunning(At(t), true));
    }

    private void Run(int from, int seconds, Func<int, SimSample> sample)
    {
        for (var t = from; t < from + seconds; t++)
        {
            _session.Handle(new SimSampled(At(t), sample(t)));
            _session.Tick(At(t));
        }
    }

    /// <param name="landsAt">The longitude of the plan's destination, where the flight is to land there.</param>
    private string Picked(int t = 0, string file = "matching.json", double? landsAt = null)
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Offline, At(t)));
        var ticket = _session.PressedTicket();
        var read = Plans.Read(file, SimBriefAddress.StaticId(ticket.FlightId));
        var to = read.Plan.Destination;
        _session.PlanArrived(ticket, read with { Plan = read.Plan with { Destination = to with { Lon = landsAt ?? to.Lon } } }, At(t + 1));
        return ticket.FlightId;
    }

    [Fact]
    public void A_read_after_the_sim_closed_is_not_judged_on_the_old_position()
    {
        Connect(0);
        _session.Start(Offline, At(0));
        _session.TakeWantedRead();
        Run(1, 5, _ => Ground());
        _session.Handle(new SimClosed(At(6)));
        var (_, ticket) = _session.PlanRead(Flight.Id, ReadReason.MadeThePlan);
        _session.PlanArrived(ticket!, Plans.Read("matching.json", SimBriefAddress.StaticId(ticket!.FlightId)), At(8));
        Assert.Equal("current", Ask("loadAtOrigin"));
        Assert.Equal("waiting", Origin.State);
    }

    [Fact]
    public void Boarding_done_in_GSX_does_not_survive_a_flight_load()
    {
        Connect(0);
        Picked();
        Run(2, 3, _ => Ground().Own("gsx.boarding", 6).Own("gsx.refuel", 6));
        Assert.Equal("done", Flight.Loading!.Boarding.State);
        _session.Handle(new SimFlightLoaded(At(6), false, false));
        Assert.NotEqual("done", Flight.Loading!.Boarding.State);
        Assert.NotEqual("done", Flight.Loading!.Refuel.State);
    }

    [Fact]
    public void A_reload_at_another_airport_is_not_at_the_origin()
    {
        Connect(0);
        Picked();
        Run(2, 3, _ => Ground());
        Assert.Equal("matches", Origin.State);
        _session.Handle(new SimFlightLoaded(At(6), false, false));
        Run(7, 3, _ => Ground(lon: -22));
        Assert.Equal("differs", Origin.State);
    }

    [Fact]
    public void Asks_and_airports_change_only_while_the_flight_is_open()
    {
        Connect(0);
        var id = Picked(file: "differs.json");
        Run(2, 5, _ => Ground());
        Run(7, 10, t => Ground(10, true, lon: -25 + t * 1e-5));
        Assert.Equal(CommandResult.QuestionChanged, _session.UsePlanAirports(id, new("900000003", "XEXA", "XEXB"), At(18)));
        _session.Handle(new SimClosed(At(20)));
        Assert.Equal(FlightStatus.Interrupted, Flight.Status);
        var events = _store.LoadEvents(id).Count;
        Assert.Equal(CommandResult.AskClosed, _session.SkipAsk(id, AskId.MakePlan, At(21)));
        Assert.Equal(CommandResult.AskClosed, _session.DoneAsk(id, AskId.LoadAtOrigin, At(21)));
        Assert.Equal(CommandResult.QuestionChanged, _session.UsePlanAirports(id, new("900000003", "XEXA", "XEXB"), At(21)));
        _session.Shutdown(At(22));
        Assert.Equal(events, _store.LoadEvents(id).Count);
        Assert.Equal("XEXB", _store.Load(id)!.Start!.To);
    }

    [Fact]
    public void Nothing_is_asked_or_changed_after_on_stand()
    {
        Connect(0);
        var id = Picked(file: "differs.json", landsAt: -24.9);
        Run(2, 5, _ => Ground());
        Run(7, 10, t => Ground(10, true, lon: -25 + t * 1e-5));
        Run(17, 60, t => Air(500 + (t - 17) * 35, t));
        Run(77, 10, _ => Ground(30, true, lon: -24.9));
        Run(87, 10, _ => Ground(0, false, lon: -24.9));
        Assert.Equal(FlightStatus.Completed, Flight.Status);
        Assert.Equal(CommandResult.AskClosed, _session.SkipAsk(id, AskId.MakePlan, At(98)));
        Assert.Equal(CommandResult.QuestionChanged, _session.UsePlanAirports(id, new("900000003", "XEXA", "XEXB"), At(98)));
        Assert.Equal("XEXB", _store.Load(id)!.Start!.To);
    }

    [Fact]
    public void A_corrected_plan_replaces_one_with_other_airports_and_survives_a_restore()
    {
        var flow = new PlanFlow("0123456789abcdef0123", new(Tools.SimBriefOffline, "XEXA", "XEXB", At(0)), [ProgramId.Any2Gsx], plugins: BuiltIns());
        flow.Read(Plans.Read("differs.json", flow.StaticId), At(1));
        flow.Skip(AskId.LoadAtOrigin, At(2));
        flow.Read(Plans.Read("matching.json", flow.StaticId), At(4));
        Assert.Equal("900000002", flow.Plan!.RequestId);
        Assert.Equal("matches", flow.Checks().Single(c => c.Id == "tonights").State);
        string[] Asks(PlanFlow f) => f.Asks().Select(a => $"{a.Id}:{a.State}").ToArray();
        Assert.Equal(["makePlan:seen", "loadAtOrigin:skipped"], Asks(flow));

        var restored = new PlanFlow("0123456789abcdef0123", flow.Start, [ProgramId.Any2Gsx], plugins: BuiltIns());
        restored.Restore(flow.Record, flow.Rewrite().Select((e, i) => new EventRow(i, e.At, e.Kind, e.Detail, 0)).ToList());
        Assert.Equal(Asks(flow), Asks(restored));
    }
}

public sealed class PlanRouteEndsTests
{
    private static readonly PlanSummary Plan = Plans.Read("matching.json").Plan;

    private static RoutePlace Place(PlanSummary plan, double lat, double lon) =>
        Assert.IsType<RoutePlace>(PlanRoute.Place(plan, lat, lon, 420, At(0)));

    [Fact]
    public void The_first_waypoint_is_next_until_it_is_passed()
    {
        var place = Place(Plan, -35, -25);
        Assert.Equal("XAAAA", place.Next!.Ident);
        Assert.InRange(place.Next!.DistanceNm, 1, 2);
        Assert.InRange(place.ToGoNm, 196, 200);
    }

    [Fact]
    public void To_go_runs_to_the_airport_past_the_last_fix()
    {
        var place = Place(Plan, -35, -21.05);
        Assert.Equal("XEXB", place.Next!.Ident);
        Assert.InRange(place.ToGoNm, 3, 6);
    }

    [Fact]
    public void Without_airport_positions_the_ends_are_cant_tell()
    {
        var bare = Plan with { Origin = new("XEXA", null, null), Destination = new("XEXB", null, null) };
        Assert.IsType<CantTellPlace>(PlanRoute.Place(bare, -35, -25.2, 420, At(0)));
        Assert.IsType<CantTellPlace>(PlanRoute.Place(bare, -35, -20.8, 420, At(0)));
    }

    [Theory]
    [InlineData(179, "DATE", 42)]
    [InlineData(-179, "EAST", 42)]
    public void A_route_crosses_the_180th_meridian(double lon, string next, double toNext)
    {
        var plan = Plan with
        {
            Origin = new("XEXA", null, null), Destination = new("XEXB", null, null),
            Fixes = [new("WEST", 45, 178, null, null, null), new("DATE", 45, -179.999, null, null, null), new("EAST", 45, -178, null, null, null)],
        };
        var place = Place(plan, 45, lon);

        Assert.Equal(next, place.Next!.Ident);
        Assert.InRange(place.Next!.DistanceNm, toNext - 5, toNext + 5);
        Assert.IsType<CantTellPlace>(PlanRoute.Place(plan, 45, 145, 420, At(0)));
    }
}

public sealed class PlanBoundsTests
{
    [Fact]
    public void Absurd_numbers_and_times_are_null_and_the_snapshot_still_works()
    {
        var node = JsonNode.Parse(Plans.Text("matching.json"))!;
        node["navlog"]![2]!["time_total"] = "1e300";
        node["times"]!["est_time_enroute"] = "1e300";
        node["times"]!["est_off"] = "9999-12-31T23:59:00Z";
        node["fuel"]!["plan_ramp"] = "1e308";
        node["origin"]!["pos_lat"] = "1e300";
        node["origin"]!["elevation"] = "1e300";
        node["destination"]!["elevation"] = "5340";
        foreach (var fix in node["navlog"]!.AsArray()) fix!["pos_lat"] = "1e300";
        var raw = node.ToJsonString();
        Assert.Equal(("1e300", "1e300"),
            ((string?)JsonNode.Parse(raw)!["times"]!["est_time_enroute"], (string?)JsonNode.Parse(raw)!["navlog"]![2]!["time_total"]));
        var plan = SimBriefPlugged.Plan(raw);
        Assert.Null(plan.Times.EstOff);
        Assert.Null(plan.Times.EnrouteSeconds);
        Assert.Null(plan.Fuel.RampKg);
        Assert.Null(plan.Origin.Lat);
        Assert.Equal((null, 5340), (plan.Origin.ElevationFt, plan.Destination.ElevationFt));
        Assert.Empty(plan.Fixes);

        var flow = new PlanFlow("0123456789abcdef0123", new(Tools.SimBriefOffline, "XEXA", "XEXB", At(0)), [], plugins: SimBriefPlugged.Quiet);
        flow.Read(new PlanAnswer.Got(plan, raw), At(40));
        JsonSerializer.Serialize(flow.Plan, Snapshot.Json);
    }
}

/// <summary>Held reads, proof reads and refused settings writes.</summary>
public sealed class PlanRaceTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private sealed class Gated : IPlanReads
    {
        public string Planner => "SimBrief";

        public Task<PlanAnswer> ReadByIdAsync(PlannerId id, string staticId, CancellationToken ct) => ReadLatestAsync(id, ct);

        public List<(PlannerId Id, TaskCompletionSource<PlanAnswer> Answer)> Asked { get; } = [];

        public Task<PlanAnswer> ReadLatestAsync(PlannerId id, CancellationToken ct)
        {
            var answer = new TaskCompletionSource<PlanAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (Asked) Asked.Add((id, answer));
            return answer.Task.WaitAsync(ct);
        }

        public int Count { get { lock (Asked) return Asked.Count; } }
    }

    private sealed class Memory : ISettingsStore
    {
        public SetupSettings? Held = SetupSettings.Empty;
        public int Saves = int.MaxValue;
        public SetupSettings? Load() => Held;

        public bool Save(SetupSettings settings)
        {
            if (Saves-- <= 0) return false;
            Held = settings;
            return true;
        }
    }

    /// <summary>Keeps the job it is handed, so the test can play the window.</summary>
    private sealed class Held : IPlanHandOver
    {
        public PlanJob? Job;
        public int Makes, Stops;
        public void Make(PlanJob job) => (Job, Makes) = (job, Makes + 1);
        public void Stop() => Stops++;
    }

    private sealed class HeldBooking : WayPoint.Core.Booking.IBookingHandOver
    {
        public WayPoint.Core.Booking.BookingJob? Job;
        public int Stops;
        public bool Busy => Job is not null;
        public bool WaitsForSite { get; set; }
        public void Book(WayPoint.Core.Booking.BookingJob job) => Job = job;
        public void Stop() => Stops++;
    }

    [Fact]
    public async Task A_job_that_waits_for_its_site_stops_no_reading_goes_on_for_half_an_hour_and_only_looks_after_a_press()
    {
        var (sim, booking, seen) = (new PumpedSource(), new HeldBooking(), false);
        await using var w = Wire(sim, booking: booking);
        w.Worker.ScreenSeen = () => seen;
        await w.Worker.StartFlightAsync(Plans.Start(Tools.VamsysOffline));
        var (told, stops) = (booking.Job!.Told, booking.Stops);
        Assert.Equal(CommandResult.BookingBusy, await w.Worker.AtWorkAsync());
        booking.WaitsForSite = true;
        Assert.Equal((CommandResult.Ok, null), (await w.Worker.AtWorkAsync(), told.GoesOn));
        seen = true;
        Assert.True(told.GoesOn);
        sim.Hand.Advance(TimeSpan.FromMinutes(30));
        Assert.False(told.GoesOn);
        Assert.NotNull(await told.MayPressAsync(booking.Job.Values));
        told.Step(new(WayPoint.Core.Booking.BookingAt.CantTell) { Again = sim.Hand.GetUtcNow() });
        // The switch that lets wayPoint book ends a job that may press, and no look.
        await w.Setup.SwitchAsync(w.Setup.Programs.Declared(w.Session.AirlineId!), WayPoint.Core.Plugins.Contracts.SettingUse.Book, false, w.Setup.View().Version);
        Assert.Equal((true, stops), (await w.Worker.Command((s, _) => s.BookingLooks), booking.Stops));
    }

    [Fact]
    public async Task The_read_after_a_cancelled_booking_leaves_the_next_flights_briefing_read_alone()
    {
        var (held, booking) = (new Held(), new HeldBooking());
        // Long enough for the cancel, the Start and the briefing to come first.
        var wait = TimeSpan.FromSeconds(2);
        await using var w = Wire(handOver: held, booking: booking, bookedWait: wait);
        async Task NoAnswer(int read)
        {
            await Until(() => w.Source.Count == read);
            w.Source.Asked[read - 1].Answer.SetResult(new PlanAnswer.NoAnswer("x"));
            await Until(() => w.Reader.WhenFree().IsCompleted);
        }
        var (_, booked) = await w.Worker.StartFlightAsync(Plans.Start(Tools.VamsysOffline));
        booking.Job!.Told.Booked("AB12");
        Assert.Equal(CommandResult.Ok, (await w.Worker.CancelAsync(booked.Flight!.Id)).Result);
        await w.Worker.StartFlightAsync(Offline);
        held.Job!.Told.BriefingSeen();
        await Until(() => w.Source.Count == 1);

        // The cancelled flight's wait is over while the next flight's read is under way.
        await Task.Delay(wait + TimeSpan.FromSeconds(1));
        await NoAnswer(1);
        await Until(() => MakeAsk(w).GetAwaiter().GetResult().Line.StartsWith("SimBrief showed a plan, but"));
    }

    [Fact]
    public async Task A_late_briefing_of_a_cancelled_flight_leaves_the_next_flights_read_alone()
    {
        var held = new Held();
        await using var w = Wire(handOver: held);
        var (_, first) = await w.Worker.StartFlightAsync(Offline);
        var cancelled = held.Job!;
        Assert.Equal(CommandResult.Ok, (await w.Worker.CancelAsync(first.Flight!.Id)).Result);
        await w.Worker.StartFlightAsync(Offline);
        held.Job!.Told.BriefingSeen();
        await Until(() => w.Source.Count == 1);

        cancelled.Told.BriefingSeen();
        w.Source.Asked[0].Answer.SetResult(new PlanAnswer.NoAnswer("x"));
        await Until(() => MakeAsk(w).GetAwaiter().GetResult().Line.StartsWith("SimBrief showed a plan, but"));
    }

    private static async Task<FlightView> Now(Wired w) => (await w.Worker.Command((s, now) => s.Snapshot(now))).Flight!;
    private static async Task<AskView> MakeAsk(Wired w) => (await Now(w)).Asks.Single(a => a.Id == "makePlan");

    [Fact]
    public async Task The_briefing_read_waits_for_the_one_under_way_and_is_made_itself()
    {
        var held = new Held();
        await using var w = Wire(handOver: held);
        var (_, started) = await w.Worker.StartFlightAsync(Offline);
        Assert.Equal(1, held.Makes);
        await w.Worker.PlanReadAsync(started.Flight!.Id, ReadReason.MadeThePlan);
        await Until(() => w.Source.Count == 1);

        held.Job!.Told.BriefingSeen();
        Assert.Equal("SimBrief has generated it.", (await MakeAsk(w)).Line);
        w.Source.Asked[0].Answer.SetResult(new PlanAnswer.NoAnswer("x"));
        await Until(() => w.Source.Count == 2);
        // The earlier read's answer says nothing about the plan just made.
        Assert.Equal("SimBrief has generated it.", (await MakeAsk(w)).Line);

        w.Source.Asked[1].Answer.SetResult(new PlanAnswer.NoAnswer("x"));
        await Until(() => MakeAsk(w).GetAwaiter().GetResult().Line.StartsWith("SimBrief showed a plan, but"));
        await w.Worker.Command((_, _) => true);
        Assert.Equal(2, w.Source.Count);
    }

    [Fact]
    public async Task An_aircraft_loaded_while_reading_asks_for_the_briefing_read_again()
    {
        var held = new Held();
        var sim = new PumpedSource();
        await using var w = Wire(sim, held);
        var sink = await sim.Sink;
        await w.Worker.StartFlightAsync(Offline);

        held.Job!.Told.BriefingSeen();
        await Until(() => w.Source.Count == 1);
        sink.TryWrite(new SimConnected(sim.Hand.GetUtcNow(), "MSFS 2024"));
        sink.TryWrite(new SimFlightLoaded(sim.Hand.GetUtcNow(), false, false));
        await Until(() => w.Source.Count == 2);
        Assert.Equal((0, "SimBrief has generated it."), (held.Stops, (await MakeAsk(w)).Line));
    }

    [Fact]
    public async Task A_late_briefing_read_says_nothing_over_a_window_opened_since()
    {
        var held = new Held();
        await using var w = Wire(handOver: held);
        var (_, started) = await w.Worker.StartFlightAsync(Offline);
        held.Job!.Told.BriefingSeen();
        await Until(() => w.Source.Count == 1);

        await w.Worker.OpenPlanPageAsync(started.Flight!.Id);
        Assert.Equal(2, held.Makes);
        w.Source.Asked[0].Answer.SetResult(new PlanAnswer.NoAnswer("x"));
        await Until(() => w.Reader.WhenFree().IsCompleted);
        await Task.Delay(200);
        Assert.StartsWith("wayPoint fills in SimBrief's form", (await MakeAsk(w)).Line);
    }

    [Fact]
    public async Task No_window_opens_the_browser_once_and_a_skip_stops_the_job()
    {
        var held = new Held();
        var opener = new RecordingUrlOpener(_ => { });
        await using var w = Wire(handOver: held, opener: opener);
        var (_, started) = await w.Worker.StartFlightAsync(Offline);
        Assert.Empty(opener.Opened);

        held.Job!.Told.NoWindow();
        Assert.StartsWith("wayPoint can't open its own window on this PC. SimBrief is open in your browser", (await MakeAsk(w)).Line);
        Assert.Equal(held.Job.Address, Assert.Single(opener.Opened));

        await w.Worker.SkipAskAsync(started.Flight!.Id, AskId.MakePlan);
        Assert.Equal(1, held.Stops);
        Assert.False(await held.Job.Told.MayPressAsync());
        held.Job.Told.NoWindow();
        await w.Worker.Command((_, _) => true);
        Assert.Single(opener.Opened);
    }

    [Fact]
    public async Task A_page_without_a_window_opens_in_the_browser_and_after_the_press_only_when_the_pilot_asks()
    {
        var held = new Held();
        var opener = new RecordingUrlOpener(_ => { });
        await using var w = Wire(handOver: held, opener: opener);
        var (_, started) = await w.Worker.StartFlightAsync(Offline);
        held.Job!.Told.NoPage();
        // The PC's browser is not blamed for it.
        Assert.StartsWith("SimBrief is open in your browser", (await MakeAsk(w)).Line);
        Assert.Single(opener.Opened);

        Assert.True(await held.Job.Told.MayPressAsync());
        held.Job.Told.NoPage();
        Assert.StartsWith("The plan may already be in SimBrief", (await MakeAsk(w)).Line);
        held.Job.Told.NoWindow();
        Assert.StartsWith("The plan may already be in SimBrief", (await MakeAsk(w)).Line);
        Assert.Single(opener.Opened);

        await w.Worker.OpenPlanPageAsync(started.Flight!.Id);
        held.Job.Told.NoPage();
        await w.Worker.Command((_, _) => true);
        Assert.Equal(2, opener.Opened.Count);
    }

    [Fact]
    public async Task Without_the_window_Start_opens_SimBrief_in_the_browser_and_Open_SimBrief_again_does_too()
    {
        var opener = new RecordingUrlOpener(_ => { });
        await using var w = Wire(opener: opener, clock: new ManualClock());
        var (_, started) = await w.Worker.StartFlightAsync(Offline);
        await Until(() => opener.Opened.Count == 1);
        Assert.EndsWith("Press Generate Flight there. wayPoint reads the plan once you say it is generated.", (await MakeAsk(w)).Line);
        Assert.Equal(0, w.Source.Count);
        await w.Worker.OpenPlanPageAsync(started.Flight!.Id);
        await Until(() => opener.Opened.Count == 2);
    }

    private static async Task Until(Func<bool> done)
    {
        var until = DateTime.UtcNow + Hung;
        while (!done())
        {
            Assert.True(DateTime.UtcNow < until, "timed out");
            await Task.Delay(10);
        }
    }

    private sealed class Wired : IAsyncDisposable
    {
        public required Gated Source { get; init; }
        public required PlanReader Reader { get; init; }
        public required SetupService Setup { get; init; }
        public required FlightSession Session { get; init; }
        public required SessionWorker Worker { get; init; }
        public required FlightStore Store { get; init; }
        public List<string> Log { get; } = [];

        public async ValueTask DisposeAsync()
        {
            await Worker.DisposeAsync();
            Store.Dispose();
        }
    }

    private Wired Wire(ISimSource? sim = null, IPlanHandOver? handOver = null, IUrlOpener? opener = null,
        WayPoint.Core.Booking.IBookingHandOver? booking = null, TimeSpan bookedWait = default, TimeProvider? clock = null, bool simBriefWindow = true)
    {
        var source = new Gated();
        var reader = new PlanReader(source);
        var held = Plans.Setup with { MakePlan = handOver is not null, PlanInBrowser = !simBriefWindow };
        if (booking is not null) held = held with { Airline = AirlineSite.Parse("airline.example"), BookForMe = true };
        var settings = new Memory { Held = held };
        var setup = new SetupService(settings, reader, new FixedProgramDetector(Support.Programs));
        var store = FlightStore.Open(_folder.Db);
        sim ??= new QuietSource();
        var loopback = new WayPoint.Core.Plugins.FixtureLoopback(Path.Combine(AppContext.BaseDirectory, "fixtures"), () => TimeSpan.Zero);
        // These cover the SimBrief window, which the program itself no longer opens.
        var session = new FlightSession(new FlightRecorder(store), new StageRules(), new SessionRules(), sim.Kind, () => setup.Settings, plugins: BuiltIns(loopback));
        var worker = new SessionWorker(session, sim, new SnapshotHub(), null, new WorkerPlans(
            reader, loopback,
            new FixedProgramWatch(), opener ?? new RecordingUrlOpener(_ => { }), setup)
            { HandOver = handOver, Booking = booking, BookedWait = bookedWait, Clock = clock ?? TimeProvider.System });
        worker.Start();
        return new() { Source = source, Reader = reader, Setup = setup, Session = session, Worker = worker, Store = store };
    }

    private static readonly StartRequest Offline = Plans.Start(Tools.SimBriefOffline);

    [Fact]
    public async Task A_SimBrief_answer_held_over_a_cancel_reaches_no_later_flight()
    {
        await using var w = Wire();
        var (_, started) = await w.Worker.StartFlightAsync(Offline);
        await w.Worker.PlanReadAsync(started.Flight!.Id, ReadReason.MadeThePlan);
        await Until(() => w.Source.Count == 1);
        Assert.Equal(CommandResult.Ok, (await w.Worker.CancelAsync(started.Flight!.Id)).Result);
        w.Source.Asked[0].Answer.TrySetResult(Plans.Read("matching.json", SimBriefAddress.StaticId(started.Flight.Id)));
        var (_, again) = await w.Worker.StartFlightAsync(Offline);
        await w.Worker.Command((_, _) => true);
        var now = await w.Worker.Command((s, at) => s.Snapshot(at));
        Assert.NotEqual(started.Flight.Id, again.Flight!.Id);
        Assert.Null(now.Flight!.Plan);
    }

    [Fact]
    public async Task A_press_that_meets_a_setup_read_is_read_after_it()
    {
        // The pilot chose their own browser for SimBrief, so the ask speaks of the read and not of wayPoint's window.
        await using var w = Wire(simBriefWindow: false);
        var (_, started) = await w.Worker.StartFlightAsync(Offline);
        var saving = w.Setup.SimBriefAsync("example-pilot", w.Setup.View().Version, ReadReason.ConnectionsSave, default);
        var (result, answer) = await w.Worker.PlanReadAsync(started.Flight!.Id, ReadReason.MadeThePlan);
        Assert.Equal((CommandResult.Ok, "checking"), (result, answer.Flight!.PlanRead!.State));
        // The wait names what it waits for and who acts next (1.0.11, N3.4).
        var ask = answer.Flight.Asks.Single(x => x.Id == "makePlan");
        Assert.Equal(("Reading your plan", "Waiting for SimBrief."), (ask.Title, ask.Line));
        w.Source.Asked[0].Answer.SetResult(new PlanAnswer.NoAnswer("x"));
        await saving;
        await Until(() => w.Source.Count == 2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_latest_saved_identifier_gets_its_proof_after_a_busy_gate(bool firstKnown)
    {
        var source = new Gated();
        var setup = new SetupService(new Memory(), new PlanReader(source), new FixedProgramDetector(Support.Programs));
        var first = setup.SimBriefAsync("first-pilot", setup.View().Version, ReadReason.ConnectionsSave, default);
        var second = setup.SimBriefAsync("second-pilot", setup.View().Version, ReadReason.ConnectionsSave, default);
        Assert.Equal("Waiting for SimBrief.", setup.View().ProofProblem);
        source.Asked[0].Answer.SetResult(firstKnown ? Plans.Read("matching.json") : new PlanAnswer.UnknownPilot());
        await first;
        await Until(() => source.Count == 2);
        Assert.Equal(("Waiting for SimBrief.", null), (setup.View().ProofProblem, setup.View().Proof));
        Assert.Equal("second-pilot", source.Asked[1].Id.Value);
        source.Asked[1].Answer.SetResult(Plans.Read("differs.json"));
        Assert.Equal(SetupResult.Ok, await second);
        Assert.Null(setup.View().ProofProblem);
        Assert.Equal("XEXD", setup.View().Proof!.To);
    }

    [Fact]
    public async Task A_proof_that_cannot_be_stored_is_not_a_refusal()
    {
        var store = new Memory { Saves = 1 };
        var source = new Gated();
        var setup = new SetupService(store, new PlanReader(source), new FixedProgramDetector(Support.Programs));
        var saving = setup.SimBriefAsync("example-pilot", setup.View().Version, ReadReason.ConnectionsSave, default);
        source.Asked[0].Answer.SetResult(Plans.Read("matching.json"));
        Assert.Equal(SetupResult.Ok, await saving);
        Assert.Equal("example-pilot", setup.View().Identifier);
        Assert.NotNull(setup.View().ProofProblem);
    }

    [Theory]
    [InlineData("/api/setup/scenarios", """{"scenarios":["justFly"]}""")]
    [InlineData("/api/setup/tools", """{"ticked":[]}""")]
    [InlineData("/api/setup/simbrief", """{"value":"example-pilot","from":"connections"}""")]
    [InlineData("/api/setup/simbrief/skip", "{}")]
    [InlineData("/api/setup/done", """{"later":false}""")]
    public async Task A_setup_write_that_fails_is_a_503_and_changes_nothing(string path, string body)
    {
        await using var host = await Host.Start(new QuietSource(), folder: _folder);
        // A folder where the temporary file should go makes every write fail.
        Directory.CreateDirectory(Path.Combine(_folder.Path, "replay", "settings.json.tmp"));
        async Task<string> Now() => (await host.Http.GetStringAsync("/api/setup"));
        var before = await Now();
        var versioned = JsonNode.Parse(body)!;
        versioned["version"] = JsonNode.Parse(before)!["version"]!.GetValue<string>();
        using var response = await host.Http.PostAsync(path, new StringContent(versioned.ToJsonString(), System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(503, (int)response.StatusCode);
        Assert.Equal(before, await Now());
        Assert.Equal(0, host.SimBrief.Reads);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"later":"yes"}""")]
    public async Task Done_needs_to_say_whether_it_is_later(string body)
    {
        await using var host = await Host.Start(new QuietSource());
        using var response = await host.Http.PostAsync("/api/setup/done", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(400, (int)response.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_page_that_saw_no_settings_writes_nothing_until_it_has_looked_again(bool reloadedFirst)
    {
        var file = Path.Combine(_folder.Path, "settings.json");
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        Assert.True(store.Save(Plans.Setup));
        var written = File.ReadAllText(file);
        SetupService setup;
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
            setup = new SetupService(store, new PlanReader(new Gated()), new FixedProgramDetector(Support.Programs));
        var changes = 0;
        setup.Changed = () => changes++;
        var shown = setup.View().Version;
        if (reloadedFirst) setup.Reload();

        Assert.Equal(SetupResult.SetupChanged, await setup.DoneAsync(true, shown));
        Assert.Equal(SetupResult.SetupChanged, await setup.ScenariosAsync([], shown));
        Assert.Equal(written, File.ReadAllText(file));
        Assert.True(changes > 0);

        var looked = setup.Look().Version;
        Assert.Equal(SetupResult.Ok, await setup.DoneAsync(true, looked));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task One_page_looking_again_does_not_let_another_write_what_it_never_saw(bool stored)
    {
        var store = new Memory { Held = null };
        var setup = new SetupService(store, new PlanReader(new Gated()), new FixedProgramDetector(Support.Programs));
        var a = setup.View().Version;
        var b = setup.View().Version;
        string[] picks = [Tools.SimBriefOffline, Tools.JustFly];
        store.Held = Plans.Setup with { Scenarios = picks, Stored = stored };
        setup.Reload();

        Assert.Equal(SetupResult.SetupChanged, await setup.ScenariosAsync(picks, a));
        Assert.Equal(SetupResult.Ok, await setup.ScenariosAsync(picks, setup.Look().Version));
        Assert.Equal(SetupResult.SetupChanged, await setup.ScenariosAsync([], b));
        Assert.Equal(picks, setup.Settings.Scenarios);
        Assert.Equal(SetupResult.Ok, await setup.UsedAsync(Tools.JustFly));
        Assert.Equal(SetupResult.Ok, await setup.ScenariosAsync([], setup.Look().Version));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_view_from_before_a_restart_is_refused(bool firstCouldRead)
    {
        var store = new Memory { Held = firstCouldRead ? Plans.Setup : null };
        var shown = new SetupService(store, new PlanReader(new Gated()), new FixedProgramDetector(Support.Programs)).View().Version;
        var stored = store.Held = Plans.Setup;
        var restarted = new SetupService(store, new PlanReader(new Gated()), new FixedProgramDetector(Support.Programs));
        Assert.Equal(SetupResult.SetupChanged, await restarted.DoneAsync(true, shown));
        Assert.Same(stored, store.Held);
    }

    [Fact]
    public async Task The_settings_version_is_new_per_save_and_per_process()
    {
        var store = new Memory { Saves = 2 };
        SetupService Start() => new(store, new PlanReader(new Gated()), new FixedProgramDetector(Support.Programs));
        var setup = Start();
        var seen = new List<string> { setup.View().Version };
        Assert.Equal(seen[0], setup.Look().Version);
        Assert.Equal(SetupResult.Ok, await setup.DoneAsync(true, seen[0]));
        seen.Add(setup.View().Version);
        Assert.Equal(SetupResult.Ok, await setup.UsedAsync(Tools.JustFly));
        seen.Add(setup.View().Version);
        Assert.Equal(SetupResult.Unavailable, await setup.DoneAsync(true, seen[2]));
        Assert.Equal(seen[2], setup.View().Version);
        seen.Add(Start().View().Version);
        Assert.Equal(seen.Count, seen.Distinct().Count());
    }

    [Fact]
    public async Task Unticking_every_tool_is_not_the_same_as_never_choosing()
    {
        var setup = new SetupService(new Memory(), new PlanReader(new Gated()), new FixedProgramDetector(Support.Programs));
        Assert.False(setup.View().ToolsChosen);
        Assert.Equal(SetupResult.Ok, await setup.ToolsAsync([], setup.View().Version));
        Assert.True(setup.View().ToolsChosen);
        Assert.DoesNotContain(setup.View().Tools, t => t.Ticked);
    }

    [Theory]
    [InlineData("/api/setup/scenarios", """{"scenarios":["justFly"]}""")]
    [InlineData("/api/setup/tools", """{"ticked":[]}""")]
    [InlineData("/api/setup/simbrief", """{"value":"example-pilot","from":"connections"}""")]
    [InlineData("/api/setup/simbrief/skip", "{}")]
    [InlineData("/api/setup/done", """{"later":false}""")]
    public async Task A_setup_post_from_an_older_view_is_refused(string path, string body)
    {
        await using var host = await Host.Start(new QuietSource(), folder: _folder);
        async Task<string> Now() => await host.Http.GetStringAsync("/api/setup");
        var old = JsonNode.Parse(await Now())!["version"]!.GetValue<string>();
        await host.Ok("/api/setup/scenarios", new { scenarios = new[] { "justFly" }, version = old });
        var before = await Now();
        var older = JsonNode.Parse(body)!;
        older["version"] = old;
        // A body without a version is refused the same way; skip also takes no body at all.
        string?[] sent = path.EndsWith("skip", StringComparison.Ordinal) ? [older.ToJsonString(), body, null] : [older.ToJsonString(), body];
        foreach (var json in sent)
        {
            using var response = await host.Http.PostAsync(path,
                json is null ? null : new StringContent(json, System.Text.Encoding.UTF8, "application/json"));
            var answer = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal((409, "setup-changed"), ((int)response.StatusCode, answer.Code()));
        }
        Assert.Equal(before, await Now());
        Assert.Equal(0, host.SimBrief.Reads);
    }

    [Fact]
    public async Task A_settings_file_that_cannot_be_read_yet_is_not_overwritten()
    {
        var file = Path.Combine(_folder.Path, "settings.json");
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        Assert.True(store.Save(Plans.Setup));
        var written = File.ReadAllText(file);
        SetupService setup;
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Null(store.Load());
            setup = new SetupService(store, new PlanReader(new Gated()), new FixedProgramDetector(Support.Programs));
            Assert.Equal(SetupResult.Unavailable, await setup.DoneAsync(true, setup.View().Version));
        }
        Assert.Equal(written, File.ReadAllText(file));
        setup.Reload();
        Assert.True(setup.Settings.Stored);
        Assert.Equal("example-pilot", setup.Settings.Planner!.Value);
    }

    [Fact]
    public async Task Finish_later_keeps_what_was_found()
    {
        var setup = new SetupService(new Memory(), new PlanReader(new Gated()), new FixedProgramDetector(Support.Programs));
        await setup.DoneAsync(true, setup.View().Version);
        Assert.Contains(ProgramId.Gsx, Tools.Flow(Tools.SimBriefOffline, setup.Settings));
    }

    [Fact]
    public async Task A_slow_proof_read_does_not_hold_the_samples()
    {
        var replay = new ReplaySimSource(Example(), 30, TimeSpan.Zero);
        await using var w = Wire(replay);
        var saving = w.Setup.SimBriefAsync("example-pilot", w.Setup.View().Version, ReadReason.ConnectionsSave, default);
        async Task<DateTimeOffset?> Sample() => (await w.Worker.Command((s, now) => s.Snapshot(now))).Sim.LastSampleAt;
        DateTimeOffset? first = null;
        await Until(() => (first = Sample().Result) is not null);
        await Until(() => Sample().Result > first);
        Assert.False(saving.IsCompleted);
        w.Source.Asked[0].Answer.SetResult(new PlanAnswer.NoAnswer("x"));
        await saving;
    }
}
