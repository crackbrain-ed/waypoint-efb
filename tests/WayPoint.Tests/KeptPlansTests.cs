using System.Text.Json;
using WayPoint.Core.Insights;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.RealWorld;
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
        _plugins = TestPlugin.Started([_planner], clock: _clock).Registry;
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
        session.WorkOutBook();
        return Json(session.Insights(At(3000), TimeZoneInfo.Utc).View);
    }

    /// <summary>Start, tonight's plan, and the example flight up to <paramref name="until"/>.</summary>
    private static string Fly(FlightSession session, double until = double.MaxValue, Action? picked = null, bool pounds = false)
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
            var raw = Plans.Text("matching.json", SimBriefAddress.StaticId(id));
            if (pounds) raw = InPounds(raw);
            session.PlanArrived(ticket, new PlanAnswer.Got(SimBriefPlugged.Plan(raw), raw), sampled.At);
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
            for (var i = 0; i < 3; i++) live.ReadLatestAsync(_setup.Planner!, default).GetAwaiter().GetResult();
        });
        var counts = _plugins.All[0].Counts;
        Assert.True(counts["IPlanSource"].Off);
        // The flight's own plan was at hand all along.
        Assert.Equal(0, _planner.Looked);
        Assert.NotNull(_store.LoadMetrics(id).Single(m => m.Key == "flight.airTimePlan").Value);
        Assert.NotNull(Debrief(session, id).Plan);

        // After a restart it is read back by the same planner: that is judged apart.
        Assert.IsType<PlanAnswer.NoAnswer>(await PluginPlans.Of(_plugins).ReadLatestAsync(_setup.Planner!, default));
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

    private static string InPounds(string plan) => plan.Replace("\"units\": \"kgs\"", "\"units\": \"lbs\"");

    [Fact]
    public void A_flight_keeps_the_unit_of_its_own_plan_through_a_restart_and_in_its_debrief()
    {
        Flown("kilograms", 2);
        DebriefSessionTests.Store(_store, "pounds", 1);
        _store.SavePlan("pounds", new("pounds", null, At(-800), At(-750), InPounds(Plans.Text("matching.json"))));
        var before = New();
        Fly(before, 600, pounds: true);
        before.Shutdown(At(601));

        var session = Reopen();
        var plan = session.Snapshot(At(630)).Flight!.Plan!;
        Assert.Equal((true, "6,500 lb"), (plan.Converted, Weight.Text(plan.BlockFuelKg!.Value, plan.Converted)));
        string Burned(string id) => Debrief(session, id).Plan!.Fuel is var fuel ? Weight.Text(fuel.BurnKg!.Value, fuel.Converted) : "";
        Assert.Equal(("2,900 lb", "2,900 kg"), (Burned("pounds"), Burned("kilograms")));
    }

    [Fact]
    public void The_trip_fuel_of_a_flight_is_the_one_its_plan_states_and_none_is_worked_out()
    {
        foreach (var (id, trip) in new[] { ("states", "2750"), ("silent", "") })
        {
            DebriefSessionTests.Store(_store, id, 1);
            _store.SavePlan(id, new(id, null, At(-800), At(-750), Plans.Text("matching.json").Replace("\"enroute_burn\": \"2900\"", $"\"enroute_burn\": \"{trip}\"")));
        }
        var session = New();
        var (states, silent) = (Debrief(session, "states").Plan!.Fuel, Debrief(session, "silent").Plan!.Fuel);
        Assert.Equal((6500d, 2750d, 3400d), (states.BlockKg, states.BurnKg, states.LandingKg));
        Assert.Equal((6500d, null, 3400d), (silent.BlockKg, silent.BurnKg, silent.LandingKg));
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

    /// <summary>The summary made while the plan could not be read is not the one that stays.</summary>
    [Fact]
    public void The_summary_of_a_flight_that_ended_without_its_plan_is_made_again_with_it()
    {
        var before = New();
        var id = Fly(before, 600);
        before.Shutdown(At(601));
        _planner.Down = true;
        var session = Reopen();
        var last = At(601);
        foreach (var signal in Example().Signals().Where(s => s.At > At(601)))
        {
            session.Handle(signal);
            if (signal is not SimSampled) continue;
            session.Tick(last = signal.At);
            if (_store.Load(id)!.Status == FlightStatus.Interrupted) Assert.Equal(CommandResult.Ok, session.Resume(id, last));
        }
        FlightView Shown() => session.Snapshot(last).Flight!;
        Assert.Equal((id, FlightStatus.Completed), (Shown().Id, _store.Load(id)!.Status));
        Assert.DoesNotContain("plan", Shown().Brief!.Foot);
        _planner.Down = false;
        _clock.Advance(KeptPlans.Rest);
        session.Tick(last = last.AddSeconds(10));
        Assert.Contains("plan", Shown().Brief!.Foot);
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
    public void An_old_runway_line_says_nothing_of_a_plan_that_cant_be_read()
    {
        Flown("a");
        ComparisonLine[] kept = [new("runway", "wayPoint doesn't record which runway you used; plan 16, 34 (plan). The real flight's runways show in its summary while it is kept.")];
        _store.SaveTwin("a", new(At(0), "fr24", "found", null, null, null, null, "XEXA-XEXB", false, false, true, 1, new(kept, At(0))));
        string Line(FlightSession session) => Assert.Single(Debrief(session, "a").Real!.Lines).Words;
        Assert.Equal("wayPoint doesn't know which runway you landed on. The real flight's runways show in its summary while it is kept.", Line(New(Missing)));
        Assert.StartsWith("wayPoint doesn't know which runway you landed on; the plan names 16 and 34 (plan).", Line(New()));
    }

    /// <summary>The last flight stands where its plan's destination is. Only its judged end says that it is another airport.</summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData(EndKind.Arrived, true)]
    [InlineData(EndKind.Returned, false)]
    [InlineData(EndKind.Diverted, false)]
    [InlineData(EndKind.AwayFromAirport, false)]
    [InlineData(EndKind.StoppedAfterLanding, false)]
    public void Where_the_last_flight_ended_is_told_to_a_waiting_flight_once_its_plan_is_read(EndKind? ended, bool arrived)
    {
        var plan = Plans.Read("matching.json").Plan;
        Flown("last");
        var last = _store.Load("last")!;
        _store.Save(new(last with { State = last.State with { Detector = new() { Latitude = plan.Destination.Lat, Longitude = plan.Destination.Lon, LastAt = At(-600) },
            End = ended is { } kind ? new(kind, true, null, SaidBy.WayPoint, SaidBy.WayPoint, null, null) : null } }, [], [], []));
        _planner.Down = true;
        var session = New();
        Assert.Equal(CommandResult.Ok, session.Start(Plans.Start(Tools.VamsysOffline), At(3000)));
        Assert.DoesNotContain(session.Snapshot(At(3000)).Flight!.Asks, a => a.Id == "jumpseat");
        _planner.Down = false;
        _clock.Advance(KeptPlans.Rest);
        session.Tick(At(3001));
        if (!arrived)
        {
            Assert.DoesNotContain(session.Snapshot(At(3001)).Flight!.Asks, a => a.Id == "jumpseat");
            Assert.Null(_store.Load(session.FlightId!)!.State.LastArrival);
            return;
        }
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
        // Its time is the test's: on the PC's own clock a busy PC uses it up.
        Assert.True(SpinWait.SpinUntil(() => _clock.TimersCreated > 0, Hung));
        // The session's thread is free, for the samples as for this.
        for (var i = 0; i < 20; i++) await host.Command((_, _) => true).WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(page.IsCompleted, page.IsCompleted ? await (await page).Content.ReadAsStringAsync() : "");
        slow.SetResult();
        using var said = await page;
        Assert.Equal(JsonValueKind.Object, JsonDocument.Parse(await said.Content.ReadAsStringAsync()).RootElement.GetProperty("plan").ValueKind);
    }

    /// <summary>The look says "not now", and the reading is over before anyone asks for it.</summary>
    [Fact]
    public async Task A_plan_read_at_once_is_in_the_answer_and_the_comparison_is_made()
    {
        Flown("old", 2);
        Flown("newest", 1);
        await using var host = await Host.Start(new PumpedSource(), folder: _folder, store: _ => _store, plugins: _plugins);
        var looks = 0;
        var said = await host.WithPlans((s, _) =>
        {
            var (result, _) = s.CompareFacts("old");
            Assert.True(SpinWait.SpinUntil(() => s.KeptPlans.Reading is null, Hung));
            looks++;
            return result;
        });
        Assert.Equal((CommandResult.Ok, 2), (said, looks));
        // Nothing to wait for: one look.
        await host.WithPlans((s, _) => { looks++; return s.CompareFacts("old").Result; });
        Assert.Equal(3, looks);
    }

    [Fact]
    public void Fly_lists_the_routes_of_flights_whose_plan_was_read_late()
    {
        // No airports were typed: only the plan has them. The newest flight has none, so the suggested From stays as it is.
        Flown("a", 1);
        DebriefSessionTests.Store(_store, "newest", 0);
        _planner.Down = true;
        var session = New();
        while (session.FillBook(5).More) { }
        Assert.Empty(session.Snapshot(At(3000)).Offer!.Flown);
        _planner.Down = false;
        _clock.Advance(KeptPlans.Rest);
        while (session.FillBook(5).More) { }
        Assert.Equal(("XEXA", "XEXB"), session.Snapshot(At(3000)).Offer!.Flown.Select(r => (r.From, r.To)).Single());
    }

    [Fact]
    public void A_planner_that_is_off_is_not_asked_where_the_last_flight_ended()
    {
        Flown("last");
        _planner.Down = true;
        var session = New();
        Assert.Equal(CommandResult.Ok, session.Start(Plans.Start(Tools.VamsysOffline), At(3000)));
        void Later(int times)
        {
            for (var i = 0; i < times; i++)
            {
                _clock.Advance(KeptPlans.Rest);
                session.Tick(At(3001 + i));
            }
        }
        Later(5);
        Assert.True(_plugins.All[0].Counts["IReadsKeptPlans"].Off);
        Assert.Equal(3, _planner.Looked);
        // However long it is: nobody looks again.
        _clock.Advance(10 * KeptPlans.Rest);
        Assert.True(session.KeptPlans.RestingFor("simbrief"));
        Later(5);
        Assert.Equal(3, _planner.Looked);
        Assert.DoesNotContain(session.Snapshot(At(3100)).Flight!.Asks, a => a.Id == "jumpseat");
    }

    /// <summary>The planner's own way to compare: the same key twice, which throws in the core's hands.</summary>
    private sealed class Throws : IEqualityComparer<string>
    {
        public bool Equals(string? x, string? y) => false;
        public int GetHashCode(string key) => 1;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_plan_that_throws_in_the_cores_hands_is_not_now_and_the_next_one_is_read(bool behind)
    {
        var kept = Memory(out var plan);
        var over = new System.Collections.Concurrent.ConcurrentQueue<int>();
        if (behind) kept.Behind(() => over.Enqueue(1));
        void Done(int times) => Assert.True(!behind || SpinWait.SpinUntil(() => over.Count == times && kept.Reading is null, Hung));
        _planner.Gives = p => p with { FilingLinks = System.Collections.Immutable.ImmutableDictionary.Create<string, string>(new Throws()).Add("x", "y").Add("x", "z") };
        Assert.Equal(KeptPlan.NotNow, kept.Look("a", plan));
        Done(1);
        Assert.True(kept.RestingFor("simbrief"));
        _planner.Gives = p => p;
        _clock.Advance(KeptPlans.Rest);
        kept.Look("a", plan);
        Done(2);
        kept.Look("b", plan);
        Done(3);
        Assert.Equal((KeptState.Read, KeptState.Read), (kept.Look("a", plan).State, kept.Look("b", plan).State));
    }

    /// <summary>One planner's failure is its own: another's plan is read at once, and its answer ends nobody else's rest.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_planner_that_failed_holds_no_other_planners_plans_back(bool behind)
    {
        var other = new KeepingPlanner("other");
        var kept = new KeptPlans(PluginPlans.Of(TestPlugin.Started([_planner, other], clock: _clock).Registry), _clock);
        if (behind) kept.Behind(() => { });
        var plan = Plans.Text("matching.json");
        KeptPlan Look(string flight, string by)
        {
            var said = kept.Look(flight, plan, by);
            if (!behind) return said;
            Assert.True(SpinWait.SpinUntil(() => kept.Reading is null, Hung));
            return kept.Look(flight, plan, by);
        }
        _planner.Down = true;
        Assert.Equal(KeptPlan.NotNow, Look("a", "simbrief"));
        Assert.Equal((true, false), (kept.RestingFor("simbrief"), kept.RestingFor("other")));
        Assert.Equal(KeptState.Read, Look("b", "other").State);
        // Its own rest goes on.
        _planner.Down = false;
        Assert.Equal((true, KeptPlan.NotNow, 1), (kept.RestingFor("simbrief"), Look("a", "simbrief"), _planner.Looked));
        _clock.Advance(KeptPlans.Rest);
        Assert.Equal(KeptState.Read, Look("a", "simbrief").State);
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
