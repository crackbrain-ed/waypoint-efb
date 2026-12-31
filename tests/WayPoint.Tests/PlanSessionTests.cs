using WayPoint.Tests.Plugins;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>A session on a file of its own, and what flies it. Each file adds what its tests need.</summary>
public abstract partial class PlanSessionSetUp : IDisposable
{
    private protected readonly TempFolder _folder = new();
    protected FlightStore _store;
    protected FlightSession _session;
    protected SetupSettings _setup = Plans.Setup;
    protected static readonly StartRequest Offline = Plans.Start(Tools.SimBriefOffline);

    protected PlanSessionSetUp()
    {
        _store = QuickStore.Open(_folder.Db);
        _session = New(_store);
    }

    private bool _asTheProgram;

    /// <summary>First in every test that opens the file again: what is found then has to be written as the program writes it.</summary>
    protected void OnTheProgramsFile()
    {
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
        _session = New(_store);
        _asTheProgram = true;
    }

    /// <summary>The file is opened again; the session stays as it is.</summary>
    protected void ReopenFile()
    {
        Assert.True(_asTheProgram, $"A test that opens the file again starts with {nameof(OnTheProgramsFile)}.");
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
    }

    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    // A plugin takes only so many calls at once, so classes that run side by side share none.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, WayPoint.Core.Plugins.PluginRegistry> ByClass = new();
    private WayPoint.Core.Plugins.PluginRegistry BuiltIn => ByClass.GetOrAdd(GetType(), _ => BuiltIns());

    protected WayPoint.Core.Airports.AirportDirectory? _directory;
    protected WayPoint.Core.Airports.RunwayDirectory _runways = WayPoint.Core.Airports.RunwayDirectory.Empty;
    protected WayPoint.Core.Airports.LocalTimes? _localTimes;

    protected FlightSession New(IFlightStore store, Action<string>? log = null, WayPoint.Core.Plugins.PluginRegistry? plugins = null) =>
        new(new FlightRecorder(store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup, log, plugins: plugins ?? BuiltIn) { Directory = _directory, Runways = _runways, LocalTimes = _localTimes };

    protected void Reopen()
    {
        ReopenFile();
        _session = New(_store);
    }

    protected Snapshot At_(int t) => _session.Snapshot(At(t));
    protected FlightView Flight(int t = 100) => At_(t).Flight!;

    protected void Connect(int t)
    {
        _session.Handle(new SimConnected(At(t), "MSFS 2024"));
        _session.Handle(new SimRunning(At(t), true));
    }

    protected void Run(int from, int seconds, Func<int, SimSample> sample)
    {
        for (var t = from; t < from + seconds; t++)
        {
            _session.Handle(new SimSampled(At(t), sample(t)));
            _session.Tick(At(t));
        }
    }

    /// <summary>Start, then the read that picks tonight's plan up.</summary>
    protected string Picked(int t = 0)
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Offline, At(t)));
        var ticket = _session.PressedTicket();
        var read = Plans.Read("matching.json", SimBriefAddress.StaticId(ticket.FlightId));
        _session.PlanArrived(ticket, read with { Plan = _change(read.Plan) }, At(t + 1));
        return ticket.FlightId;
    }
}

public sealed partial class PlanSessionTests : PlanSessionSetUp
{
    /// <summary>The page has no value to draw either way, as in 1.0.12.</summary>
    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void The_page_is_given_no_empty_alternate(string? none)
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Offline, At(0)));
        var ticket = _session.PressedTicket();
        var read = Plans.Read("matching.json", SimBriefAddress.StaticId(ticket.FlightId));
        _session.PlanArrived(ticket, read with { Plan = read.Plan with { Alternate = none } }, At(1));
        Assert.NotNull(Flight().Plan);
        Assert.Null(Flight().Plan!.Alternate);
    }

    [Fact]
    public void Start_offline_needs_To_and_an_identifier_and_a_refusal_changes_nothing()
    {
        Assert.Equal(CommandResult.BadCode, _session.Start(Offline with { To = "" }, At(0)));
        _setup = _setup with { Planner = null };
        Assert.Equal(CommandResult.SetupNeeded, _session.Start(Offline, At(0)));
        Assert.Null(At_(0).Flight);
        Assert.Null(_session.TakeWantedRead());
        Assert.Equal(CommandResult.Ok, _session.Start(Offline with { Scenario = Tools.JustFly }, At(0)));
        Assert.Null(_session.TakeWantedRead());
    }

    [Fact]
    public void Alerts_are_gone_with_the_flight_and_after_a_restart()
    {
        OnTheProgramsFile();
        void Raise() => _session.Alerts.Raise(new("off", WayPoint.Core.Notifications.ToastKind.OffNetwork, "Title", "Body", At(0)));
        _session.Start(Offline, At(0));
        Assert.Null(Flight().Alerts);
        Raise();
        Assert.Equal("off", Assert.Single(Flight().Alerts!).Id);
        Assert.Equal(CommandResult.Ok, _session.Cancel(_session.FlightId!, At(1)));
        Assert.Null(_session.Alerts.View(false));
        Raise();
        _session.Start(Offline, At(2));
        Assert.Null(Flight().Alerts);
        Raise();
        Reopen();
        Assert.Null(_session.Alerts.View(false));
    }

    [Fact]
    public void Start_reads_only_for_a_plan_chosen_on_Fly()
    {
        _session.Start(Offline, At(0));
        Assert.Null(_session.TakeWantedRead());
        Assert.Equal(CommandResult.Ok, _session.Cancel(_session.FlightId!, At(1)));
        _session.Start(Offline with { PlanId = "900000002" }, At(2));
        Assert.Equal(ReadReason.Start, _session.TakeWantedRead()!.Reason);
        Assert.Null(_session.TakeWantedRead());
    }

    private void AssertKept(string id)
    {
        ReopenFile();
        Assert.Equal("900000002", _store.LoadPlan(id)!.RequestId);
        var kinds = _store.LoadEvents(id).Select(e => e.Kind).ToList();
        Assert.Contains(EventKind.PlanPicked, kinds);
        Assert.Contains(EventKind.AskSeen, kinds);
    }

    [Fact]
    public void The_plan_and_asks_survive_a_flight_load_before_moving()
    {
        OnTheProgramsFile();
        Connect(0);
        var id = Picked();
        _session.Handle(new SimFlightLoaded(At(5), false, false));
        var flight = Flight();
        Assert.Equal((id, "900000002"), (flight.Id, flight.Plan!.RequestId));
        Assert.Equal("seen", flight.Asks.Single(a => a.Id == "makePlan").State);
        Run(6, 5, _ => Ground());
        Assert.Equal("seen", Flight().Asks.Single(a => a.Id == "loadAtOrigin").State);
        AssertKept(id);
    }

    [Fact]
    public void The_plan_survives_a_sim_close_before_moving()
    {
        Connect(0);
        var id = Picked();
        _session.Handle(new SimClosed(At(5)));
        Assert.Equal("900000002", Flight().Plan!.RequestId);
        _session.Shutdown(At(6));
        Assert.Equal("900000002", _store.LoadPlan(id)!.RequestId);
    }

    [Fact]
    public void A_failed_write_after_the_load_keeps_the_plan_for_the_next_one()
    {
        OnTheProgramsFile();
        var store = new FailsOnce(_store);
        _session = New(store);
        Connect(0);
        var id = Picked();
        store.Fail = true;
        _session.Handle(new SimFlightLoaded(At(5), false, false));
        _session.Tick(At(20));
        AssertKept(id);
    }

    [Fact]
    public void An_unmoved_flight_keeps_its_plan_and_its_asks_on_restart()
    {
        OnTheProgramsFile();
        var id = Picked();
        var asks = Flight(10).Asks.Select(a => (a.Id, a.State)).ToList();
        _session.Shutdown(At(10));
        Reopen();
        var flight = Flight(11);
        Assert.Equal((id, "900000002", FlightStatus.Open), (flight.Id, flight.Plan!.RequestId, flight.Status));
        Assert.Equal(asks, flight.Asks.Select(a => (a.Id, a.State)));
    }

    [Fact]
    public void A_moved_flight_reloads_its_plan_and_asks_on_restart()
    {
        OnTheProgramsFile();
        Connect(0);
        var id = Picked();
        Run(2, 5, _ => Ground());
        Run(7, 10, t => Ground(10, true, lon: -25 + t * 1e-5));
        _session.Shutdown(At(20));
        Reopen();
        var flight = Flight();
        Assert.Equal((id, "900000002", FlightStatus.Interrupted), (flight.Id, flight.Plan!.RequestId, flight.Status));
        Assert.Equal(["seen", "seen"], flight.Asks.Select(a => a.State));
    }

    [Fact]
    public void A_late_read_for_an_ended_flight_is_dropped()
    {
        Connect(0);
        _session.Start(Offline, At(0));
        var ticket = _session.PressedTicket();
        _session.Handle(new SimClosed(At(1)));
        _session.PlanArrived(ticket, Plans.Read("matching.json", SimBriefAddress.StaticId(ticket.FlightId)), At(2));
        Assert.Null(Flight().Plan);
        Assert.Equal("idle", Flight().PlanRead!.State);
    }

    [Fact]
    public void Use_airports_changes_the_typed_pair_in_the_file()
    {
        _session.Start(Offline, At(0));
        var ticket = _session.PressedTicket();
        _session.PlanArrived(ticket, Plans.Read("differs.json", SimBriefAddress.StaticId(ticket.FlightId)), At(1));
        Assert.Equal(CommandResult.QuestionChanged, _session.UsePlanAirports(ticket.FlightId, new("x", "XEXA", "XEXB"), At(2)));
        Assert.Equal(CommandResult.Ok, _session.UsePlanAirports(ticket.FlightId, new("900000003", "XEXA", "XEXB"), At(2)));
        Assert.Equal("XEXD", _store.Load(ticket.FlightId)!.Start!.To);
        Assert.Contains(_store.LoadEvents(ticket.FlightId), e => e.Kind == EventKind.AirportsChanged);
    }

    [Fact]
    public void A_flight_without_a_plan_refuses_plan_commands()
    {
        _session.Start(Offline with { Scenario = Tools.JustFly }, At(0));
        var id = Flight().Id;
        Assert.Equal(CommandResult.NotPlanFlight, _session.PlanRead(id, ReadReason.MadeThePlan).Result);
        Assert.Equal(CommandResult.NotPlanFlight, _session.OpenPlanPage(id).Result);
        Assert.Equal(CommandResult.NoAsk, _session.SkipAsk(id, AskId.MakePlan, At(1)));
    }
}

public abstract partial class PlanSessionSetUp
{
    protected ReadTicket Pressed(string id, ReadReason reason = ReadReason.MadeThePlan)
    {
        var (result, ticket) = _session.PlanRead(id, reason);
        Assert.Equal(CommandResult.Ok, result);
        return ticket!;
    }
}

public sealed partial class PlanSessionTests
{
    private static readonly ReadReason[] FlightReasons =
        [ReadReason.Start, ReadReason.MadeThePlan];

    [Fact]
    public void Before_Open_SimBrief_a_read_carries_no_id()
    {
        _session.Start(Offline, At(0));
        var start = _session.PressedTicket();
        Assert.Null(start.StaticId);
        Assert.All(FlightReasons, reason => Assert.Null(Pressed(start.FlightId, reason).StaticId));
        Assert.All(FlightReasons, reason => Assert.Null(_session.HeldRead(reason)!.StaticId));
    }

    [Fact]
    public void After_Open_SimBrief_every_read_carries_the_id_of_the_address()
    {
        Connect(0);
        _session.Start(Offline, At(0));
        var id = _session.PressedTicket().FlightId;
        var address = _session.OpenPlanPage(id).Address!;
        var asked = Uri.UnescapeDataString(address.Query.Split("static_id=")[1].Split('&')[0]);
        Assert.All(FlightReasons, reason => Assert.Equal(asked, Pressed(id, reason).StaticId));
        Assert.All(FlightReasons, reason => Assert.Equal(asked, _session.HeldRead(reason)!.StaticId));
        _session.Handle(new SimFlightLoaded(At(5), false, false));
        Assert.Equal(asked, Pressed(id).StaticId);
    }

    [Fact]
    public void After_a_restart_a_SimBrief_flight_asks_by_id()
    {
        OnTheProgramsFile();
        Connect(0);
        var id = Picked();
        Run(2, 5, _ => Ground());
        Run(7, 10, t => Ground(10, true, lon: -25 + t * 1e-5));
        _session.Shutdown(At(20));
        Reopen();
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(30)));
        Connect(31);
        Run(32, 5, _ => Ground(10, true, lon: -25 + 16e-5));
        Assert.Equal((id, FlightStatus.Open), (Flight().Id, Flight().Status));
        Assert.Equal(SimBriefAddress.StaticId(id), Pressed(id).StaticId);

        _session.Shutdown(At(40));
        Reopen();
        Assert.Equal(CommandResult.Ok, _session.EndAsIncomplete(id, At(50)));
        Assert.Equal(CommandResult.Ok, _session.Start(Offline, At(60)));
        var next = _session.PressedTicket();
        Assert.NotEqual(id, next.FlightId);
        Assert.Null(next.StaticId);
    }

    private sealed class SimBriefSite(Func<string?, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var query = request.RequestUri!.Query;
            var id = query.Contains("static_id=") ? Uri.UnescapeDataString(query.Split("static_id=")[1].Split('&')[0]) : null;
            return Task.FromResult(answer(id));
        }
    }

    private static HttpResponseMessage Reply(string body, System.Net.HttpStatusCode status = System.Net.HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body) };

    /// <summary>Start, the planning page, then "I've made the plan" read over the real client.</summary>
    private async Task<FlightView> MadeThePlan(Func<string?, HttpResponseMessage> site)
    {
        _session.Start(Offline, At(0));
        var id = _session.PressedTicket().FlightId;
        _session.OpenPlanPage(id);
        var ticket = Pressed(id);
        var reader = new PlanReader(SimBriefPlugged.Over(new HttpClient(new SimBriefSite(site))));
        _session.PlanArrived(ticket, await reader.ReadAsync(ticket.Reason, ticket.Identity, ticket.Owner, default, ticket.StaticId), At(30));
        return Flight();
    }

    [Fact]
    public async Task Tonights_plan_is_taken_though_a_newer_plan_exists()
    {
        var newer = Plans.Text("matching.json", "example-newer").Replace("900000002", "900000007");
        var flight = await MadeThePlan(id => Reply(id is null ? newer : Plans.Text("matching.json", id)));
        Assert.Equal("900000002", flight.Plan!.RequestId);
        Assert.Equal("seen", flight.Asks.Single(a => a.Id == "makePlan").State);
    }

    [Theory]
    [InlineData("older.json", "notTonights", false)]
    [InlineData("matching.json", "tonights", true)]
    [InlineData("differs.json", "differs", true)]
    public async Task Not_found_by_id_leaves_the_latest_judged_as_before(string latest, string verdict, bool picked)
    {
        var flight = await MadeThePlan(id => id is null
            ? Reply(Plans.Text(latest, "example-other"))
            : Reply("""{"fetch":{"status":"Error: no flight plan has that id"}}""", System.Net.HttpStatusCode.BadRequest));
        Assert.Equal(verdict, flight.PlanRead!.Latest!.Verdict);
        Assert.Equal(picked, flight.Plan is not null);
    }
}
