using System.Net;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Pages;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Starting;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>Notes what it was asked to start. Nothing real is ever started.</summary>
internal sealed class NotingStarter : IToolStarter
{
    public List<string> Asked { get; } = [];
    /// <summary>Those of them that were to leave the front to the sim.</summary>
    public List<string> Behind { get; } = [];
    public Func<string, StartResult> Answer { get; set; } = _ => StartResult.Started;
    /// <summary>While set, a start has not returned; the call ignores its token, as a Windows call would.</summary>
    public TaskCompletionSource? Held { get; set; }

    public Task<StartResult> StartBehindAsync(string tool, CancellationToken ct)
    {
        lock (Asked) Behind.Add(tool);
        return StartAsync(tool, ct);
    }

    public async Task<StartResult> StartAsync(string tool, CancellationToken ct)
    {
        lock (Asked) Asked.Add(tool);
        if (Held is { } held) await held.Task;
        return Answer(tool);
    }
}

/// <summary>Nothing runs unless a test says so. A test may step in before a look is answered.</summary>
internal sealed class SteppedWatch : IProgramWatch
{
    private readonly Dictionary<string, bool?> _states = Support.Programs.All.ToDictionary(t => t, _ => (bool?)false);
    /// <summary>Called with the number of the look, before it is answered.</summary>
    public Action<int> Before { get; set; } = _ => { };
    private int _looks;

    public void Set(string tool, bool? running)
    {
        lock (_states) _states[tool] = running;
    }

    public IReadOnlyDictionary<string, bool?> Running(IEnumerable<string> tools)
    {
        Before(Interlocked.Increment(ref _looks));
        lock (_states) return tools.ToDictionary(t => t, t => _states[t]);
    }
}

public sealed class StartingHostTests
{
    private sealed class Starting
    {
        public SteppedWatch Watch { get; } = new();
        public NotingStarter Starter { get; } = new();
        public ManualClock Clock { get; } = new();
        public StartingParts Parts => new(Watch, Starter, Clock);
    }

    private static readonly object JustFly = new { scenario = "justFly", from = "XEXA" };

    private static async Task<Host> Ready(Starting s, params string[] ticked)
    {
        var host = await Host.Start(new QuietSource(), starting: s.Parts);
        await host.Setup("tools", new { ticked = ticked.Length > 0 ? ticked : ["msfs2024", "gsx", "any2gsx", "activeSky"] });
        return host;
    }

    private static async Task<JsonElement> Flight(Host host) => (await host.State()).GetProperty("flight");

    private static async Task<string> States(Host host) => string.Join(" ", (await Flight(host)).GetProperty("starting").GetProperty("tools")
        .EnumerateArray().Select(t => $"{t.GetProperty("id").GetString()}:{t.GetProperty("state").GetString()}"));

    private static async Task Turn(Host host, Starting s, int seconds = 1)
    {
        s.Clock.Advance(TimeSpan.FromSeconds(seconds));
        await host.PollStarting();
        if (s.Starter.Held is null) await host.StartsAnswered();
    }

    private static async Task<string> Id(Host host) => (await Flight(host)).GetProperty("id").GetString()!;

    [Fact]
    public async Task Start_starts_the_flows_programs_in_order_each_once()
    {
        var s = new Starting();
        await using var host = await Ready(s);
        await host.Ok("/api/flights", JustFly);
        for (var i = 0; i < 5; i++)
        {
            await Turn(host, s);
            foreach (var tool in s.Starter.Asked) s.Watch.Set(tool, true);
        }
        Assert.Equal([ProgramId.ActiveSky, ProgramId.Msfs2024], s.Starter.Asked);
        // No press asked for them: they leave the front to the sim.
        Assert.Equal(s.Starter.Asked, s.Starter.Behind);
        Assert.Equal("activeSky:running msfs2024:running", await States(host));
        Assert.Contains(host.Log, l => l == "Starting activeSky: Started.");
        // No path reaches the log or the page.
        Assert.DoesNotContain(host.Log, l => l.Contains('\\'));
        Assert.DoesNotContain("ExampleTools", (await host.State()).ToString());
    }

    [Fact]
    public async Task A_repeated_Start_is_refused_and_starts_nothing_and_another_flight_gets_a_new_attempt()
    {
        var s = new Starting();
        await using var host = await Ready(s);
        await host.Ok("/api/flights", JustFly);
        await Turn(host, s);
        var (status, answer) = await host.Post("/api/flights", JustFly);
        Assert.Equal((HttpStatusCode.Conflict, "flight-open"), (status, answer.Code()));
        await Turn(host, s);
        Assert.Equal([ProgramId.ActiveSky], s.Starter.Asked);
        await host.Ok($"/api/flights/{await Id(host)}/cancel");
        await host.Ok("/api/flights", JustFly);
        await Turn(host, s);
        Assert.Equal([ProgramId.ActiveSky, ProgramId.ActiveSky], s.Starter.Asked);
    }

    [Fact]
    public async Task A_program_that_appears_between_the_look_and_the_start_is_not_started()
    {
        var s = new Starting();
        await using var host = await Ready(s);
        await host.Ok("/api/flights", JustFly);
        // The first look is the run's, the second the one just before starting.
        var seen = 0;
        s.Watch.Before = _ => { if (++seen == 2) s.Watch.Set(ProgramId.ActiveSky, true); };
        await Turn(host, s);
        Assert.Empty(s.Starter.Asked);
        Assert.StartsWith("activeSky:wasRunning", await States(host));
        Assert.Single(host.Log, l => l == "Starting activeSky: already running.");
    }

    [Fact]
    public async Task A_program_running_before_the_first_look_is_logged_once_and_not_started()
    {
        var s = new Starting();
        await using var host = await Ready(s);
        s.Watch.Set(ProgramId.ActiveSky, true);
        await host.Ok("/api/flights", JustFly);
        await Turn(host, s);
        await Turn(host, s);
        Assert.DoesNotContain(ProgramId.ActiveSky, s.Starter.Asked);
        Assert.Single(host.Log, l => l == "Starting activeSky: already running.");
    }

    [Fact]
    public async Task A_save_that_fails_before_the_start_starts_nothing_and_says_so()
    {
        var s = new Starting();
        using var folder = new TempFolder();
        // FailsOnce leaves its inner store open: it is disposed here, after the host.
        using var inner = WayPoint.Core.Recording.FlightStore.Open(folder.Db);
        var store = new FailsOnce(inner);
        await using var host = await Host.Start(new QuietSource(), starting: s.Parts, folder: folder, store: _ => store);
        await host.Setup("tools", new { ticked = new[] { "msfs2024", "activeSky" } });
        await host.Ok("/api/flights", JustFly);
        store.Fail = true;
        await Turn(host, s);
        Assert.Empty(s.Starter.Asked);
        var activeSky = (await Flight(host)).GetProperty("starting").GetProperty("tools")[0];
        Assert.Equal(("didntStart", "notRecorded"), (activeSky.GetProperty("state").GetString(), activeSky.GetProperty("why").GetString()));
    }

    [Fact]
    public async Task Cancel_before_MSFS_stops_the_rest()
    {
        var s = new Starting();
        await using var host = await Ready(s);
        await host.Ok("/api/flights", JustFly);
        await Turn(host, s);
        await host.Ok($"/api/flights/{await Id(host)}/cancel");
        for (var i = 0; i < 5; i++) await Turn(host, s, 60);
        Assert.Equal([ProgramId.ActiveSky], s.Starter.Asked);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("wait")]
    public async Task A_second_look_that_returns_late_starts_nothing(string what)
    {
        var s = new Starting();
        await using var host = await Ready(s);
        await host.Ok("/api/flights", JustFly);
        var id = await Id(host);
        using var release = new ManualResetEventSlim();
        using var looking = new ManualResetEventSlim();
        var seen = 0;
        s.Watch.Before = _ => { if (++seen == 2) { looking.Set(); release.Wait(Hung); } };
        s.Clock.Advance(TimeSpan.FromSeconds(1));
        await host.PollStarting();
        Assert.True(looking.Wait(Hung));
        if (what == "cancel")
        {
            await host.Cancel(id);
        }
        else
        {
            s.Clock.Advance(TimeSpan.FromSeconds(40));
            await host.PollStarting();
        }
        // The attempt is ended just after the work item that gave it up: one more item, and that has happened.
        await host.Command((_, _) => true);
        release.Set();
        await host.StartsAnswered();
        Assert.DoesNotContain(ProgramId.ActiveSky, s.Starter.Asked);
    }

    [Fact]
    public async Task A_start_call_that_never_returns_holds_neither_the_next_program_nor_the_exit()
    {
        var s = new Starting { Starter = { Held = new() } };
        using var folder = new TempFolder();
        var host = await Host.Start(new QuietSource(), starting: s.Parts, folder: folder);
        try
        {
            await host.Setup("tools", new { ticked = new[] { "msfs2024", "activeSky" } });
            await host.Ok("/api/flights", JustFly);
            await Turn(host, s);
            await Turn(host, s, 31);
            await Turn(host, s);
            await WaitUntil(() => { lock (s.Starter.Asked) return s.Starter.Asked.Count == 2; });
            var stopped = host.StopWorker();
            Assert.Same(stopped, await Task.WhenAny(stopped, Task.Delay(TimeSpan.FromSeconds(20))));
        }
        finally
        {
            s.Starter.Held!.SetResult();
            await host.DisposeAsync();
        }
        using (var store = WayPoint.Core.Recording.FlightStore.Open(folder.Db))
            Assert.NotNull(store.LoadUnfinished()!.State.Starts);
    }

    [Fact]
    public async Task A_late_answer_of_a_cancelled_flight_leaves_the_next_one_alone()
    {
        var first = new TaskCompletionSource();
        var s = new Starting { Starter = { Held = first } };
        await using var host = await Ready(s);
        await host.Ok("/api/flights", JustFly);
        await Turn(host, s);
        await WaitUntil(() => { lock (s.Starter.Asked) return s.Starter.Asked.Count == 1; });
        await host.Cancel(await Id(host));
        var second = new TaskCompletionSource();
        s.Starter.Held = second;
        await host.Ok("/api/flights", JustFly);
        await Turn(host, s);
        await WaitUntil(() => { lock (s.Starter.Asked) return s.Starter.Asked.Count == 2; });
        s.Starter.Answer = _ => StartResult.NeedsAdmin;
        first.SetResult();
        await WaitUntil(() => host.Log.ToList().Contains("Starting activeSky: NeedsAdmin."));
        s.Starter.Answer = _ => StartResult.Started;
        second.SetResult();
        await host.StartsAnswered();
        Assert.StartsWith("activeSky:starting", await States(host));
    }

    [Fact]
    public async Task A_late_answer_of_a_given_up_attempt_does_not_answer_for_the_one_of_Start_the_rest()
    {
        var first = new TaskCompletionSource();
        var s = new Starting { Starter = { Held = first } };
        await using var host = await Ready(s, "activeSky");
        await host.Ok("/api/flights", JustFly);
        await Turn(host, s);
        await WaitUntil(() => { lock (s.Starter.Asked) return s.Starter.Asked.Count == 1; });
        await Turn(host, s, 31);
        // The program's own poll may have taken this look.
        await host.Until(state => state.GetProperty("flight").GetProperty("starting").GetProperty("missing").GetArrayLength() == 1);
        Assert.Equal([ProgramId.ActiveSky], s.Starter.Behind);
        var second = new TaskCompletionSource();
        s.Starter.Held = second;
        await host.Ok($"/api/flights/{await Id(host)}/starting/rest");
        await Turn(host, s);
        await WaitUntil(() => { lock (s.Starter.Asked) return s.Starter.Asked.Count == 2; });
        // The press may bring it to the front, the run's own start did not.
        Assert.Equal([ProgramId.ActiveSky], s.Starter.Behind);
        s.Starter.Answer = _ => StartResult.NeedsAdmin;
        first.SetResult();
        await WaitUntil(() => host.Log.ToList().Contains("Starting activeSky: NeedsAdmin."));
        s.Starter.Answer = _ => StartResult.Started;
        second.SetResult();
        await host.StartsAnswered();
        Assert.StartsWith("activeSky:starting", await States(host));
    }

    [Fact]
    public async Task What_could_be_let_go_while_wayPoint_closes_stays_held_for_the_next_start()
    {
        var hangs = new TaskCompletionSource();
        var s = new Starting { Starter = { Held = hangs } };
        using var folder = new TempFolder();
        await using (var host = await Host.Start(new QuietSource(), starting: s.Parts, folder: folder))
        {
            await host.Setup("tools", new { ticked = new[] { "msfs2024", "activeSky" } });
            await host.Ok("/api/flights", JustFly);
            await Turn(host, s);
            await WaitUntil(() => { lock (s.Starter.Asked) return s.Starter.Asked.Count == 1; });
            await host.Cancel(await Id(host));
            // The call that hangs keeps wayPoint waiting, with its last save still to come.
            var stopped = host.StopWorker();
            Assert.False(stopped.IsCompleted);
            await host.Ok("/api/flights", JustFly);
            Assert.True((await Flight(host)).GetProperty("starting").GetProperty("held").GetBoolean());
            hangs.SetResult();
            await stopped;
        }
        using var store = WayPoint.Core.Recording.FlightStore.Open(folder.Db);
        Assert.True(store.LoadUnfinished()!.State.Starts!.Held);
    }

    [Fact]
    public async Task A_program_closing_when_the_look_was_taken_is_not_taken_for_already_running()
    {
        var s = new Starting();
        var tools = new Tooling();
        tools.Closer.Held = new();
        await using var host = await Host.Start(new QuietSource(), closing: tools.Parts, starting: s.Parts);
        await ClosingHostTests.On(host);
        await ClosingHostTests.Gone(host, tools);
        await ClosingHostTests.Countdown(host, tools);
        // Asked to close and still there.
        s.Watch.Set(ProgramId.ActiveSky, true);
        await host.Ok("/api/flights", JustFly);
        using var release = new ManualResetEventSlim();
        using var looking = new ManualResetEventSlim();
        var seen = 0;
        s.Watch.Before = _ => { if (++seen == 1) { looking.Set(); release.Wait(Hung); } };
        s.Clock.Advance(TimeSpan.FromSeconds(1));
        var poll = host.PollStarting();
        Assert.True(looking.Wait(Hung));
        tools.Closer.Held.SetResult();
        await host.ClosingAnswered();
        release.Set();
        await poll;
        Assert.StartsWith("activeSky:waiting", await States(host));
        s.Watch.Set(ProgramId.ActiveSky, false);
        await Turn(host, s);
        Assert.Equal([ProgramId.ActiveSky], s.Starter.Asked);
    }

    private static async Task WaitUntil(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++) await Task.Delay(10);
        Assert.True(done());
    }

    [Fact]
    public async Task With_the_switch_off_nothing_is_started_or_asked_for_and_the_page_asks_for_the_sim()
    {
        var s = new Starting();
        await using var host = await Ready(s);
        await host.Setup("starting", new { on = false });
        await host.Ok("/api/flights", JustFly);
        await Turn(host, s);
        var flight = await Flight(host);
        Assert.Empty(s.Starter.Asked);
        Assert.False(flight.GetProperty("starting").GetProperty("live").GetBoolean());
        Assert.Equal(("none", "none", "none"), (flight.Ask("startRest"), flight.Ask("startActiveSky"), flight.Ask("startMsfs")));
        Assert.Equal((0, 2, false), (flight.GetProperty("starting").GetProperty("of").GetInt32(), flight.GetProperty("starting").GetProperty("leftOut").GetInt32(),
            flight.GetProperty("starting").GetProperty("coversSim").GetBoolean()));
    }

    [Fact]
    public async Task A_switch_turned_off_while_starting_stops_what_has_not_started()
    {
        var s = new Starting();
        await using var host = await Ready(s);
        await host.Ok("/api/flights", JustFly);
        await Turn(host, s);
        await host.Setup("starting", new { on = false });
        await Turn(host, s, 31);
        await Turn(host, s);
        Assert.Equal([ProgramId.ActiveSky], s.Starter.Asked);
        Assert.EndsWith("msfs2024:left", await States(host));
    }

    [Fact]
    public async Task One_unticked_program_is_left_out_and_the_rest_is_done()
    {
        var s = new Starting();
        await using var host = await Ready(s);
        await host.Setup("starting/tool", new { id = "activeSky", start = false });
        await host.Ok("/api/flights", JustFly);
        await Turn(host, s);
        s.Watch.Set(ProgramId.Msfs2024, true);
        await Turn(host, s);
        var flight = await Flight(host);
        Assert.Equal([ProgramId.Msfs2024], s.Starter.Asked);
        Assert.Equal(("none", "none"), (flight.Ask("startActiveSky"), flight.Ask("startRest")));
        var starting = flight.GetProperty("starting");
        Assert.Equal((1, 1, 1), (starting.GetProperty("up").GetInt32(), starting.GetProperty("of").GetInt32(), starting.GetProperty("leftOut").GetInt32()));
    }

    [Fact]
    public async Task An_ask_is_answered_over_the_route_and_only_once()
    {
        var s = new Starting();
        await using var host = await Ready(s);
        s.Starter.Answer = _ => StartResult.Refused;
        await host.Ok("/api/flights", JustFly);
        for (var i = 0; i < 3; i++) await Turn(host, s, 31);
        Assert.Equal("current", (await Flight(host)).Ask("startRest"));
        var id = await Id(host);
        Assert.Equal("skipped", (await host.Ok($"/api/flights/{id}/asks/startActiveSky/skip")).GetProperty("flight").Ask("startActiveSky"));
        Assert.Equal("done", (await host.Ok($"/api/flights/{id}/asks/startMsfs/done")).GetProperty("flight").Ask("startMsfs"));
        var (status, answer) = await host.Post($"/api/flights/{id}/asks/startMsfs/done");
        Assert.Equal((HttpStatusCode.Conflict, "ask-closed"), (status, answer.Code()));
        (status, answer) = await host.Post($"/api/flights/{id}/asks/startVpilot/skip");
        Assert.Equal((HttpStatusCode.NotFound, "no-ask"), (status, answer.Code()));
    }

    private static async Task<(Host Host, ScriptedPages Pages)> Windowed(Starting s)
    {
        var pages = new ScriptedPages();
        var host = await Host.Start(new QuietSource(), pages: pages, starting: s.Parts, booksForMe: true);
        await host.SetUp();
        await host.Setup("airline", new { value = "airline.example" });
        await host.Setup("airline/window", new { on = true });
        await pages.ForgetChecks(host);
        return (host, pages);
    }

    private static object Planned(string scenario) => new
    {
        scenario, from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", callsign = "XMP123", departureTime = "11:00",
    };

    [Fact]
    public async Task Programs_wait_while_the_window_books_and_a_start_that_hangs_does_not_hold_the_window()
    {
        var s = new Starting();
        var (host, pages) = await Windowed(s);
        await using var _ = host;
        s.Starter.Held = new();
        await host.Dispatched(Planned("vamsysOffline"));
        await WaitUntil(() => pages.Windows.Count == 1);
        await Turn(host, s);
        Assert.Empty(s.Starter.Asked);
        pages.Window.Ended(PageEnd.Crashed);
        await host.Until(state => state.GetProperty("flight").GetProperty("asks").EnumerateArray()
            .Any(a => a.GetProperty("id").GetString() == "makePlan" && a.GetProperty("line").GetString()!.Contains("page is closed")));
        await host.Ok($"/api/flights/{await Id(host)}/asks/makePlan/skip");
        await host.Ok($"/api/flights/{await Id(host)}/starting/anyway");
        await Turn(host, s);
        await WaitUntil(() => s.Starter.Asked.Count == 1);
        s.Starter.Held.SetResult();
    }

    [Theory]
    [InlineData("vamsysOffline", "/phoenix/flight-center/routes")]
    public async Task With_both_switches_on_a_flight_opens_only_its_own_window(string scenario, string path)
    {
        var s = new Starting();
        var (host, pages) = await Windowed(s);
        await using var _ = host;
        var id = (await host.Dispatched(Planned(scenario))).GetProperty("flight").GetProperty("id").GetString()!;
        await WaitUntil(() => pages.Windows.Count == 1);
        await Turn(host, s);
        await host.PlanMade(id);
        Assert.Equal(path, Assert.Single(pages.Windows).Request.Start.AbsolutePath);
        // Nothing starts while the booking or the plan is missing.
        Assert.Empty(s.Starter.Asked);
    }
}
