using System.Text.Json;
using WayPoint.Core.Insights;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Tests.Plugins;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>A plan kept with a flight that can't be read now is not "no plan": nothing worked out without it is saved.</summary>
public sealed class KeptPlansTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private FlightStore _store;
    private readonly KeepingPlanner _planner = new();
    private readonly ManualClock _clock = new();
    private readonly SetupSettings _setup = Plans.Setup with { Airline = AirlineSite.Parse("airline.example") };
    private readonly PluginRegistry _plugins;

    public KeptPlansTests()
    {
        _store = FlightStore.Open(_folder.Db);
        _plugins = TestPlugin.Started([_planner]).Registry;
    }

    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    private static PluginRegistry Missing => TestPlugin.Started([]).Registry;

    private FlightSession New(PluginRegistry? plugins = null) =>
        new(new FlightRecorder(_store), new StageRules(), new SessionRules(), setup: () => _setup, clock: _clock, plugins: plugins ?? _plugins);

    private FlightSession Reopen(PluginRegistry? plugins = null)
    {
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
        return New(plugins);
    }

    private void Flown(string id, int daysEarlier = 0)
    {
        DebriefSessionTests.Store(_store, id, daysEarlier);
        _store.SavePlan(id, new(id, null, At(-800), At(-750), Plans.Text("matching.json")));
    }

    private static string? Why(DebriefView debrief) => debrief.Metrics["flight.airTimePlan"].Reason;
    private static DebriefView Debrief(FlightSession session, string id) => session.Debrief(id, At(3000)).Debrief!;
    private static string Json(object? value) => JsonSerializer.Serialize(value, Snapshot.Json);

    private static string Book(FlightSession session)
    {
        while (session.FillBook(5).More) { }
        return Json(session.Insights(At(3000), TimeZoneInfo.Utc).View);
    }

    /// <summary>Start, tonight's plan, and the example flight up to <paramref name="until"/>.</summary>
    private static string Fly(FlightSession session, double until = double.MaxValue, Action? picked = null)
    {
        string? id = null;
        foreach (var signal in Example().Signals().TakeWhile(s => until == double.MaxValue || s.At <= At(until)))
        {
            session.Handle(signal);
            if (signal is not SimSampled sampled) continue;
            session.Tick(sampled.At);
            if (id is not null || sampled.At < At(2)) continue;
            Assert.Equal(CommandResult.Ok, session.Start(Plans.Start(Tools.SimBriefOffline), sampled.At));
            var ticket = session.PressedTicket();
            id = ticket.FlightId;
            session.PlanArrived(ticket, Plans.Read("matching.json", SimBriefAddress.StaticId(id)), sampled.At);
            Assert.Equal(CommandResult.Ok, session.SkipAsk(id, AskId.LoadAtOrigin, sampled.At));
            picked?.Invoke();
        }
        return id!;
    }

    [Fact]
    public async Task A_planner_that_failed_three_times_in_the_flight_leaves_its_debrief_the_plans_numbers()
    {
        var session = New();
        var id = Fly(session, picked: () =>
        {
            var live = PluginPlans.Of(_plugins);
            for (var i = 0; i < 3; i++) live.ReadLatestAsync(_setup.SimBrief!, default).GetAwaiter().GetResult();
        });
        var counts = _plugins.All[0].Counts;
        Assert.True(counts["IPlanSource"].Off);
        // The flight's own plan was at hand all along.
        Assert.Equal(0, _planner.Looked);
        Assert.NotNull(_store.LoadMetrics(id).Single(m => m.Key == "flight.airTimePlan").Value);
        Assert.NotNull(Debrief(session, id).Plan);

        // After a restart it is read back by the same planner: that is judged apart.
        Assert.IsType<PlanAnswer.NoAnswer>(await PluginPlans.Of(_plugins).ReadLatestAsync(_setup.SimBrief!, default));
        Assert.NotNull(Debrief(Reopen(), id).Plan);
        Assert.False(_plugins.All[0].Counts["IReadsKeptPlans"].Off);
    }

    [Fact]
    public void A_restart_without_the_planner_changes_nothing_and_the_next_one_with_it_has_the_plan()
    {
        Flown("last", 1);
        var before = New();
        var id = Fly(before, 600);
        before.Shutdown(At(601));
        var record = _store.LoadPlan(id);

        var session = Reopen(Missing);
        // A tick and a look change nothing either.
        for (var t = 602; t < 620; t++) session.Tick(At(t));
        var flight = session.Snapshot(At(620)).Flight!;
        Assert.Equal((id, null), (flight.Id, flight.Plan));
        Assert.Equal(CommandResult.StoreUnavailable, session.PlanRead(id, ReadReason.MadeThePlan).Result);
        Assert.Equal(("planUnread", null), (Why(Debrief(session, "last")), Debrief(session, "last").Plan));
        Assert.Contains("\"planUnread\"", Json(Debrief(session, "last").Metrics));
        Book(session);
        Assert.Empty(_store.LoadMetrics("last"));
        session.Shutdown(At(621));

        session = Reopen();
        flight = session.Snapshot(At(630)).Flight!;
        Assert.Equal((id, "XEXB"), (flight.Id, flight.Plan!.To));
        Assert.Equal(record, _store.LoadPlan(id));
        Assert.Single(_store.LoadEvents(id), e => e.Kind == EventKind.PlanPicked);
        Assert.Single(_store.LoadEvents(id), e => e.Kind == EventKind.AskSkipped);
        Assert.NotNull(Debrief(session, "last").Plan);
        Assert.NotNull(_store.LoadMetrics("last").Single(m => m.Key == "flight.airTimePlan").Value);
    }

    /// <summary>The flight that comes back with an unread plan gets it, with its asks, once the planner answers.</summary>
    [Fact]
    public void A_flight_restored_without_its_plan_has_it_once_the_planner_is_back()
    {
        var before = New();
        var id = Fly(before, 600);
        before.Shutdown(At(601));
        _planner.Down = true;
        var session = Reopen();
        Assert.Null(session.Snapshot(At(602)).Flight!.Plan);
        _planner.Down = false;
        session.Tick(At(603));
        Assert.Null(session.Snapshot(At(603)).Flight!.Plan);
        _clock.Advance(KeptPlans.Rest);
        session.Tick(At(610));
        var flight = session.Snapshot(At(610)).Flight!;
        Assert.Equal((id, "XEXB"), (flight.Id, flight.Plan!.To));
        Assert.Equal("seen", flight.Asks.Single(a => a.Id == "makePlan").State);
        Assert.Single(_store.LoadEvents(id), e => e.Kind == EventKind.PlanPicked);
    }

    [Fact]
    public void Old_flights_are_whole_again_in_the_logbook_without_a_restart()
    {
        for (var i = 1; i <= 7; i++) Flown($"f{i}", i);
        _planner.Down = true;
        var session = New();
        var without = Book(session);
        Assert.All(Enumerable.Range(1, 7), i => Assert.Empty(_store.LoadMetrics($"f{i}")));
        _planner.Down = false;
        Assert.Equal(without, Book(session));
        _clock.Advance(KeptPlans.Rest);
        var whole = Book(session);
        Assert.NotEqual(without, whole);
        Assert.All(Enumerable.Range(1, 7), i => Assert.NotEmpty(_store.LoadMetrics($"f{i}")));
        Assert.Equal(Book(New()), whole);
    }

    [Fact]
    public void A_comparison_that_is_stored_waits_for_the_plan()
    {
        Flown("a");
        Assert.Equal(CommandResult.PlanUnread, New(Missing).CompareFacts("a").Result);
        Assert.Equal(CommandResult.Ok, New().CompareFacts("a").Result);
    }

    [Fact]
    public void Where_the_last_flight_ended_is_told_to_a_waiting_flight_once_its_plan_is_read()
    {
        var plan = Plans.Read("matching.json").Plan;
        Flown("last");
        var last = _store.Load("last")!;
        _store.Save(new(last with { State = last.State with { Detector = new() { Latitude = plan.Destination.Lat, Longitude = plan.Destination.Lon, LastAt = At(-600) } } }, [], [], []));
        _planner.Down = true;
        var session = New();
        Assert.Equal(CommandResult.Ok, session.Start(Plans.Start(Tools.VamsysOffline), At(3000)));
        Assert.DoesNotContain(session.Snapshot(At(3000)).Flight!.Asks, a => a.Id == "jumpseat");
        _planner.Down = false;
        _clock.Advance(KeptPlans.Rest);
        session.Tick(At(3001));
        Assert.Equal("wayPoint last saw you arrive at XEXB. This flight starts at XEXA.",
            session.Snapshot(At(3001)).Flight!.Asks.Single(a => a.Id == "jumpseat").Line);
        Assert.Equal("XEXB", _store.Load(session.FlightId!)!.State.LastArrival);
    }

    [Fact]
    public async Task A_plan_slow_to_read_holds_no_sample_and_the_page_has_it_in_the_end()
    {
        Flown("old", 2);
        Flown("newest", 1);
        var slow = new TaskCompletionSource();
        await using var host = await Host.Start(new PumpedSource(), folder: _folder, store: _ => _store, plugins: _plugins);
        _planner.Until = slow.Task;
        var looked = _planner.Looked;
        var page = host.Http.GetAsync("/api/flights/old/debrief");
        while (_planner.Looked == looked && !page.IsCompleted) await Task.Delay(1);
        // The session's thread is free, for the samples as for this.
        for (var i = 0; i < 20; i++) await host.Command((_, _) => true).WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(page.IsCompleted, page.IsCompleted ? await (await page).Content.ReadAsStringAsync() : "");
        slow.SetResult();
        using var said = await page;
        Assert.Equal(JsonValueKind.Object, JsonDocument.Parse(await said.Content.ReadAsStringAsync()).RootElement.GetProperty("plan").ValueKind);
    }

    private KeptPlans Memory(out string document)
    {
        document = Plans.Text("matching.json");
        return new(PluginPlans.Of(_plugins), _clock);
    }

    [Fact]
    public void A_document_is_read_once_for_its_flight_and_only_the_latest_are_held()
    {
        var kept = Memory(out var plan);
        for (var i = 0; i < 3; i++) Assert.Equal(KeptState.Read, kept.Look("a", plan).State);
        for (var i = 0; i < 3; i++) Assert.Equal(KeptPlan.Broken, kept.Look("b", "{}"));
        Assert.Equal(2, _planner.Looked);
        // Another document of the flight is another plan.
        kept.Look("a", plan + " ");
        Assert.Equal(3, _planner.Looked);
        // The one looked at stays, the oldest goes.
        for (var i = 0; i < KeptPlans.Most; i++)
        {
            kept.Look("a", plan);
            kept.Look($"n{i}", "{}");
        }
        Assert.Equal(3 + KeptPlans.Most, _planner.Looked);
        kept.Look("a", plan);
        Assert.Equal(3 + KeptPlans.Most, _planner.Looked);
        kept.Look("b", "{}");
        Assert.Equal(4 + KeptPlans.Most, _planner.Looked);
    }

    [Fact]
    public void Not_now_is_not_held_and_is_asked_again_only_after_a_rest()
    {
        var kept = Memory(out var plan);
        _planner.Down = true;
        for (var i = 0; i < 5; i++) Assert.Equal(KeptPlan.NotNow, kept.Look("a", plan));
        Assert.Equal(1, _planner.Looked);
        _planner.Down = false;
        Assert.Equal(KeptPlan.NotNow, kept.Look("a", plan));
        _clock.Advance(KeptPlans.Rest);
        Assert.Equal(KeptState.Read, kept.Look("a", plan).State);
        Assert.Equal(KeptPlan.NotNow, new KeptPlans(PluginPlans.Of(null), _clock).Look("a", plan));
    }
}
