using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Apps;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>
/// Dispatch to the last app, on the fakes: nothing starts before the booking, the plan and the filing are seen, and
/// nothing starts after a cancel.
/// </summary>
public sealed class DispatchGateTests
{
    /// <summary>The host, an invented PC with two apps of the pilot's, and a sim the test starts by hand.</summary>
    private sealed class Evening : IAsyncDisposable
    {
        public required Host Host;
        public PumpedSource Source { get; } = new();
        public SteppedWatch Watch { get; } = new();
        public NotingStarter Starter { get; } = new();
        public ManualClock Clock => Pc.Clock;
        public InventedPc Pc { get; } = new();
        /// <summary>wayPoint's window, which does nothing by itself.</summary>
        public ScriptedPages Pages { get; } = new();
        public required ScriptedVatsim Vatsim;
        public string Id = "";

        public const string Before = InventedPc.Volanta, After = @"C:\ExampleApps\Little Navmap\LittleNavmap.exe";

        public static async Task<Evening> Ready(TempFolder? folder = null, bool setUp = true)
        {
            var e = new Evening { Host = null!, Vatsim = null! };
            e.Vatsim = new(e.Source.Hand);
            e.Host = await Host.Start(e.Source, folder: folder, vatsim: e.Vatsim, pages: e.Pages, starting: new(e.Watch, e.Starter, e.Clock), apps: e.Pc.Parts);
            if (!setUp) return e;
            await VatsimRouteTests.SetUp(e.Host);
            await e.Host.Setup("tools", new { ticked = new[] { "msfs2024", "gsx", "any2gsx", "activeSky", "vpilot", "pegasus" } });
            await e.Host.Setup("airline", new { value = "airline.example" });
            await e.Host.Setup("apps/scan", new { });
            await e.Host.Setup("apps/app", new { id = "volanta", on = true, moment = "beforeSim" });
            await e.Host.Setup("apps/app", new { id = "little-navmap", on = true, moment = "simRuns" });
            return e;
        }

        public async Task<string> Dispatch(string scenario)
        {
            object request = scenario == "justFly" ? Calls.Free : new
            {
                scenario, from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", callsign = "XMP123", departureTime = "11:00",
            };
            return Id = (await Host.Dispatched(request)).GetProperty("flight").GetProperty("id").GetString()!;
        }

        /// <summary>The seconds pass; a program that was started is then seen running.</summary>
        public async Task Turns(int turns = 12, int seconds = 1, bool comes = true)
        {
            for (var i = 0; i < turns; i++)
            {
                Clock.Advance(TimeSpan.FromSeconds(seconds));
                await Host.PollStarting();
                await Host.StartsAnswered();
                await Host.PollApps();
                await Host.AppsAnswered();
                if (comes) foreach (var tool in Asked) SimRuns(tool, true);
            }
        }

        public void SimRuns(string tool, bool runs)
        {
            Watch.Set(tool, runs);
            Pc.Programs.Set(tool, runs);
        }

        /// <summary>SimConnect accepts wayPoint.</summary>
        public async Task Linked()
        {
            (await Source.Sink).TryWrite(new SimConnected(Source.Hand.GetUtcNow(), "Example sim"));
            await Host.Until(s => s.GetProperty("sim").GetProperty("state").GetString() != "off");
        }

        /// <summary>MSFS lets wayPoint in and loads its flight.</summary>
        public async Task Loads()
        {
            var sink = await Source.Sink;
            foreach (var signal in MsfsLoads(Source.Hand.GetUtcNow(), Ground()).ToList())
            {
                Source.Hand.Advance(signal.At - Source.Hand.GetUtcNow());
                sink.TryWrite(signal);
                if (signal is SimSampled)
                    await Host.Until(s => s.GetProperty("sim").GetProperty("lastSampleAt") is { ValueKind: JsonValueKind.String } at
                        && at.GetDateTimeOffset() >= signal.At);
            }
        }

        public List<string> Asked { get { lock (Starter.Asked) return [.. Starter.Asked]; } }

        /// <summary>Every program and app that was started, the tools first.</summary>
        public string Started => string.Join(" ", [.. Asked, .. Pc.Pc.Started.Select(p => p == Before ? "before" : p == After ? "after" : p)]);

        public async Task<JsonElement> Starting() => (await Host.State()).GetProperty("flight").GetProperty("starting");

        /// <summary>The plan is there, for an airline's flight made with the booking; the pilot's press reads it.</summary>
        public async Task Planned(bool airline)
        {
            // Made after the Dispatch press: an older plan never counts.
            Source.Hand.Advance(TimeSpan.FromMinutes(1));
            if (airline) Host.Opener.BookingMade("778899", Source.Hand.GetUtcNow());
            else await Host.PlanMade(Id);
            await Host.Post($"/api/flights/{Id}/plan/read", new { reason = "made" });
            await Host.Until(s => s.GetProperty("flight").Ask("makePlan") == "seen");
        }

        /// <summary>VATSIM shows the filing.</summary>
        public async Task Filed()
        {
            Vatsim.Filed = ScriptedVatsim.Plan(Source.Hand.GetUtcNow().AddMinutes(1));
            for (var i = 0; i < 20 && (await Host.State()).GetProperty("flight").Ask("submitFiling") != "seen"; i++)
            {
                Source.Hand.Advance(TimeSpan.FromMinutes(2));
                await Host.PollNetwork();
            }
            Assert.Equal("seen", (await Host.State()).GetProperty("flight").Ask("submitFiling"));
        }

        public async Task Cancel() => Assert.Equal(CommandResult.Ok, (await Host.Cancel(Id)).Result);

        public async ValueTask DisposeAsync() => await Host.DisposeAsync();
    }

    // The three causes of apps starting after a cancel.

    [Theory]
    [InlineData("simbriefOffline")]
    [InlineData("simbriefVatsim")]
    [InlineData("vamsysOffline")]
    [InlineData("vamsysVatsim")]
    public async Task Cause_1_a_plan_left_out_with_Not_this_time_starts_nothing(string scenario)
    {
        await using var e = await Evening.Ready();
        await e.Dispatch(scenario);
        await e.Host.Ok($"/api/flights/{e.Id}/asks/makePlan/skip");
        await e.Turns();
        Assert.Equal("", e.Started);
    }

    [Fact]
    public async Task Cause_2_the_pilots_own_apps_hear_of_a_cancel()
    {
        await using var e = await Evening.Ready();
        // In one piece of work, so no turn of the program itself comes between.
        await e.Host.Command((s, now) => s.Cancel("none", now));
        await e.Dispatch("justFly");
        await e.Cancel();
        await e.Turns();
        Assert.Equal("", e.Started);
    }

    [Fact]
    public async Task Cause_3_a_sim_that_comes_up_after_the_cancel_starts_no_app()
    {
        await using var e = await Evening.Ready();
        await e.Dispatch("justFly");
        for (var i = 0; i < 12 && !e.Asked.Contains(ProgramId.Msfs2024); i++) await e.Turns(1, 10, comes: false);
        Assert.Contains(ProgramId.Msfs2024, e.Asked);
        await e.Cancel();
        e.SimRuns(ProgramId.Msfs2024, true);
        await e.Linked();
        await e.Turns();
        Assert.DoesNotContain("after", e.Started);
    }

    [Fact]
    public async Task Once_the_sim_runs_starts_nothing_without_a_flight()
    {
        await using var e = await Evening.Ready();
        e.SimRuns(ProgramId.Msfs2024, true);
        await e.Linked();
        await e.Turns();
        Assert.Equal("", e.Started);
    }

    // The gate.

    private static async Task Held(Evening e, string step, bool skipped = false)
    {
        await e.Turns(4, 60);
        Assert.Equal("", e.Started);
        var starting = await e.Starting();
        Assert.Equal((true, step, skipped), (starting.GetProperty("held").GetBoolean(), starting.GetProperty("heldFor").GetString(),
            starting.GetProperty("skipped").GetBoolean()));
    }

    private static async Task Ran(Evening e, string expected)
    {
        await e.Turns(4);
        await e.Linked();
        await e.Turns();
        Assert.Equal(expected, e.Started);
    }

    /// <summary>Brings the flight to the step, one after the other, with nothing started on the way.</summary>
    private static async Task To(Evening e, string scenario, string step)
    {
        var airline = scenario.StartsWith("vamsys", StringComparison.Ordinal);
        await e.Dispatch(scenario);
        if (step != "filing") return;
        await Held(e, airline ? "booking" : "plan");
        await e.Planned(airline);
    }

    [Theory]
    [InlineData("simbriefOffline", "activeSky msfs2024 before after")]
    [InlineData("simbriefVatsim", "activeSky msfs2024 vpilot before after")]
    [InlineData("vamsysOffline", "activeSky msfs2024 pegasus before after")]
    [InlineData("vamsysVatsim", "activeSky msfs2024 vpilot pegasus before after")]
    public async Task Nothing_starts_before_the_booking_the_plan_and_the_filing_and_all_of_it_after(string scenario, string started)
    {
        await using var e = await Evening.Ready();
        await To(e, scenario, "filing");
        if (scenario.EndsWith("Vatsim", StringComparison.Ordinal))
        {
            await Held(e, "filing");
            await e.Filed();
        }
        await Ran(e, started);
    }

    [Fact]
    public async Task A_free_flight_waits_for_nothing()
    {
        await using var e = await Evening.Ready();
        await e.Dispatch("justFly");
        await Ran(e, "activeSky msfs2024 before after");
    }

    [Fact]
    public async Task The_flight_stands_and_the_apps_start_through_the_way_MSFS_loads()
    {
        await using var e = await Evening.Ready();
        await e.Dispatch("justFly");
        await e.Turns(4);
        await e.Loads();
        await e.Turns();
        Assert.Equal("activeSky msfs2024 before after", e.Started);
        var flight = (await e.Host.State()).GetProperty("flight");
        Assert.Equal((e.Id, "open", false), (flight.GetProperty("id").GetString(), flight.GetProperty("status").GetString(),
            flight.GetProperty("active").GetBoolean()));
    }

    [Theory]
    [InlineData("vamsysVatsim", "booking", "makePlan")]
    [InlineData("vamsysOffline", "booking", "makePlan")]
    [InlineData("simbriefOffline", "plan", "makePlan")]
    [InlineData("simbriefVatsim", "filing", "submitFiling")]
    public async Task A_step_left_out_keeps_the_hold_until_Start_the_apps_anyway(string scenario, string step, string ask)
    {
        await using var e = await Evening.Ready();
        await To(e, scenario, step);
        await e.Host.Ok($"/api/flights/{e.Id}/asks/{ask}/skip");
        await Held(e, step, skipped: true);
        await e.Host.Ok($"/api/flights/{e.Id}/starting/anyway");
        await e.Turns();
        Assert.StartsWith("activeSky msfs2024", e.Started);
        // What waited for MSFS has no press behind it any more.
        Assert.DoesNotContain(ProgramId.ActiveSky, e.Starter.Behind);
        var (status, answer) = await e.Host.Post($"/api/flights/{e.Id}/starting/anyway");
        Assert.Equal((System.Net.HttpStatusCode.Conflict, "nothing-held"), (status, answer.Code()));
    }

    // Cancel, at each step.

    [Theory]
    [InlineData("vamsysVatsim", "booking")]
    [InlineData("vamsysVatsim", "filing")]
    [InlineData("simbriefVatsim", "plan")]
    [InlineData("simbriefVatsim", "filing")]
    [InlineData("simbriefOffline", "plan")]
    public async Task Cancelled_before_a_step_is_seen_nothing_starts_also_when_it_is_seen_later(string scenario, string step)
    {
        await using var e = await Evening.Ready();
        await To(e, scenario, step);
        await e.Turns(2);
        await e.Cancel();
        // What the polling finds afterwards releases nothing.
        e.Host.Opener.BookingMade("778899", e.Source.Hand.GetUtcNow());
        await e.Host.PollNetwork();
        e.SimRuns(ProgramId.Msfs2024, true);
        await e.Linked();
        await e.Turns(6, 60);
        Assert.Equal("", e.Started);
    }

    [Fact]
    public async Task Cancelled_after_a_step_was_left_out_nothing_starts()
    {
        await using var e = await Evening.Ready();
        await e.Dispatch("simbriefOffline");
        await e.Host.Ok($"/api/flights/{e.Id}/asks/makePlan/skip");
        await e.Cancel();
        var (status, _) = await e.Host.Post($"/api/flights/{e.Id}/starting/anyway");
        Assert.Equal(System.Net.HttpStatusCode.Conflict, status);
        await e.Turns(6, 60);
        Assert.Equal("", e.Started);
    }

    [Fact]
    public async Task Cancelled_while_MSFS_comes_up_nothing_after_it_starts()
    {
        await using var e = await Evening.Ready();
        await e.Dispatch("justFly");
        await e.Turns(6);
        Assert.Equal("activeSky msfs2024 before", e.Started);
        var starting = await e.Starting();
        Assert.Equal(("waiting", "Little Navmap"), (starting.GetProperty("sim").GetString(), starting.GetProperty("next").GetString()));
        await e.Cancel();
        await e.Linked();
        await e.Turns(6, 60);
        Assert.Equal("activeSky msfs2024 before", e.Started);
    }

    [Fact]
    public async Task Cancelled_between_two_apps_the_second_is_not_started()
    {
        await using var e = await Evening.Ready();
        await e.Host.Setup("apps/app", new { id = "discord", on = true, moment = "beforeSim" });
        await e.Dispatch("justFly");
        for (var i = 0; i < 10 && !e.Started.Contains("before"); i++) await e.Turns(1);
        Assert.Equal("activeSky before", e.Started);
        await e.Cancel();
        await e.Turns(6, 60);
        Assert.Equal("activeSky before", e.Started);
    }

    [Fact]
    public async Task An_app_whose_check_is_still_going_on_at_the_cancel_is_not_started()
    {
        await using var e = await Evening.Ready();
        using var release = new ManualResetEventSlim();
        using var looking = new ManualResetEventSlim();
        e.Pc.Pc.BeforeOpen = () => { looking.Set(); release.Wait(Hung); };
        await e.Dispatch("justFly");
        for (var i = 0; i < 100 && !looking.IsSet; i++)
        {
            e.Clock.Advance(TimeSpan.FromSeconds(1));
            await e.Host.PollStarting();
            foreach (var tool in e.Asked) e.SimRuns(tool, true);
            await Task.Delay(10);
        }
        Assert.True(looking.IsSet);
        await e.Cancel();
        await e.Host.Command((_, _) => true);
        release.Set();
        await e.Host.StartsAnswered();
        Assert.DoesNotContain("before", e.Started);
    }

    [Fact]
    public async Task A_question_about_an_app_goes_with_the_cancelled_flight()
    {
        await using var e = await Evening.Ready();
        e.Pc.Pc.Put(Evening.Before, "updated");
        await e.Dispatch("justFly");
        await e.Turns(4);
        var notice = Assert.Single((await e.Host.State()).GetProperty("appNotices").EnumerateArray()).GetProperty("key").GetString();
        await e.Cancel();
        var (status, _) = await e.Host.Post($"/api/apps/notices/{notice}", new { start = true });
        Assert.Equal(System.Net.HttpStatusCode.Conflict, status);
        await e.Turns(3);
        Assert.DoesNotContain("before", e.Started);
    }

    [Fact]
    public async Task An_app_answered_Start_takes_its_place_in_the_run()
    {
        await using var e = await Evening.Ready();
        e.Pc.Pc.Put(Evening.Before, "updated");
        await e.Dispatch("justFly");
        await e.Turns(4);
        var notice = Assert.Single((await e.Host.State()).GetProperty("appNotices").EnumerateArray()).GetProperty("key").GetString();
        await e.Host.Ok($"/api/apps/notices/{notice}", new { start = true });
        await e.Host.AppsAnswered();
        await e.Host.Command((_, _) => true);
        Assert.Contains("before", e.Started);
        Assert.Contains((await e.Starting()).GetProperty("tools").EnumerateArray(),
            t => t.GetProperty("id").GetString() == "volanta" && t.GetProperty("state").GetString() == "running");
    }

    [Fact]
    public async Task An_app_whose_prompt_was_not_accepted_is_tried_again_in_the_run_and_not_after_a_cancel()
    {
        await using var e = await Evening.Ready();
        e.Pc.Pc.Answer = WayPoint.Core.Apps.AppStartResult.NeedsAdmin;
        await e.Dispatch("justFly");
        await e.Turns(4);
        async Task<string> Notice() => (await e.Host.State()).GetProperty("appNotices").EnumerateArray().Single(n => n.GetProperty("id").GetString() == "volanta").GetProperty("key").GetString()!;
        int Tries() => e.Pc.Pc.Started.Count(p => p == Evening.Before);
        Assert.Equal(1, Tries());
        // Not accepted once more, then accepted.
        await e.Host.Ok($"/api/apps/notices/{await Notice()}", new { start = true });
        await e.Host.AppsAnswered();
        Assert.Equal((2, "didntStart"), (Tries(), await AppState(e)));
        e.Pc.Pc.Answer = WayPoint.Core.Apps.AppStartResult.Started;
        await e.Host.Ok($"/api/apps/notices/{await Notice()}", new { start = true });
        await e.Host.AppsAnswered();
        await e.Turns(4);
        Assert.Equal((3, "running"), (Tries(), await AppState(e)));

        await using var off = await Evening.Ready();
        off.Pc.Pc.Answer = WayPoint.Core.Apps.AppStartResult.NeedsAdmin;
        await off.Dispatch("justFly");
        await off.Turns(4);
        var key = (await off.Host.State()).GetProperty("appNotices").EnumerateArray().First().GetProperty("key").GetString();
        var before = off.Pc.Pc.Started.Count;
        await off.Cancel();
        Assert.Equal(System.Net.HttpStatusCode.Conflict, (await off.Host.Post($"/api/apps/notices/{key}", new { start = true })).Item1);
        await off.Turns(3);
        Assert.Equal(before, off.Pc.Pc.Started.Count);
    }

    // Restart.

    [Theory]
    [InlineData("justFly")]
    [InlineData("simbriefOffline")]
    public async Task After_a_restart_a_flight_of_which_nothing_was_started_goes_on_by_itself(string scenario)
    {
        using var folder = new TempFolder();
        await using (var first = await Evening.Ready(folder)) await first.Dispatch(scenario);
        await using var e = await Evening.Ready(folder, setUp: false);
        e.Id = (await e.Host.State()).GetProperty("flight").GetProperty("id").GetString()!;
        if (scenario != "justFly")
        {
            await e.Host.PlanMade(e.Id);
            await e.Host.Ok($"/api/flights/{e.Id}/plan/read", new { reason = "made" });
            await e.Host.Until(s => s.GetProperty("flight").Ask("makePlan") == "seen");
        }
        // MSFS runs already: it is not started again.
        e.SimRuns(ProgramId.Msfs2024, true);
        await e.Linked();
        await e.Turns(6);
        Assert.Equal("activeSky before after", e.Started);
    }

    [Fact]
    public async Task Held_for_the_filing_over_a_restart_all_start_in_order_once_it_is_seen()
    {
        using var folder = new TempFolder();
        await using (var first = await Evening.Ready(folder))
        {
            await To(first, "vamsysVatsim", "filing");
            await Held(first, "filing");
        }
        await using var e = await Evening.Ready(folder, setUp: false);
        e.Id = (await e.Host.State()).GetProperty("flight").GetProperty("id").GetString()!;
        // The clock of a new wayPoint starts over; the filing is made after the flight all the same.
        e.Source.Hand.Advance(TimeSpan.FromMinutes(10));
        await Held(e, "filing");
        await e.Filed();
        await Ran(e, "activeSky msfs2024 vpilot pegasus before after");
        await e.Turns(10, 60);
        Assert.Equal("activeSky msfs2024 vpilot pegasus before after", e.Started);
        Assert.DoesNotContain((await e.Host.State()).GetProperty("flight").GetProperty("asks").EnumerateArray(),
            a => a.GetProperty("id").GetString() is "startRest" or "startMsfs" or "startActiveSky" or "startVpilot" or "startPegasusApp");
    }

    [Fact]
    public async Task After_a_restart_while_starting_one_press_starts_the_rest_once()
    {
        using var folder = new TempFolder();
        await using (var first = await Evening.Ready(folder))
        {
            await first.Dispatch("justFly");
            await first.Turns(6);
            Assert.Equal("activeSky msfs2024 before", first.Started);
        }
        await using var e = await Evening.Ready(folder, setUp: false);
        e.Id = (await e.Host.State()).GetProperty("flight").GetProperty("id").GetString()!;
        await e.Turns(6);
        Assert.Equal("", e.Started);
        // The app ran before: it was looked for by its path, and is gone as the tools are.
        Assert.Equal(["activeSky", "volanta", "msfs2024", "little-navmap"],
            (await e.Starting()).GetProperty("missing").EnumerateArray().Select(t => t.GetString()));
        Assert.Equal("current", (await e.Host.State()).GetProperty("flight").Ask("startRest"));
        await Task.WhenAll(e.Host.Ok($"/api/flights/{e.Id}/starting/rest"), e.Host.Ok($"/api/flights/{e.Id}/starting/rest"));
        await e.Turns(6);
        await e.Linked();
        await e.Turns(6);
        Assert.Equal("activeSky msfs2024 before after", e.Started);
        Assert.Equal(2, e.Asked.Count);
        var starting = await e.Starting();
        Assert.Equal((4, 4), (starting.GetProperty("up").GetInt32(), starting.GetProperty("of").GetInt32()));
        Assert.Equal("none", (await e.Host.State()).GetProperty("flight").Ask("startRest"));
    }

    [Fact]
    public async Task An_app_that_cant_be_told_is_not_started_and_not_taken_for_running()
    {
        await using var e = await Evening.Ready();
        e.Pc.Pc.CantTell = true;
        await e.Dispatch("justFly");
        await e.Turns(4);
        Assert.Equal("cantTell", await AppState(e));
        Assert.DoesNotContain("before", e.Started);
        // Opened by the pilot and seen: the notice about it goes as well.
        e.Pc.Pc.CantTell = false;
        e.Pc.Pc.Run(Evening.Before);
        Assert.Contains((await e.Host.State()).GetProperty("appNotices").EnumerateArray(), n => n.GetProperty("id").GetString() == "volanta");
        await e.Turns(2, 5);
        Assert.Equal("running", await AppState(e));
        Assert.False((await e.Host.State()).TryGetProperty("appNotices", out var left)
            && left.ValueKind == JsonValueKind.Array && left.EnumerateArray().Any(n => n.GetProperty("id").GetString() == "volanta"));
        Assert.DoesNotContain("before", e.Started);
    }

    private static async Task<string> AppState(Evening e) =>
        (await e.Starting()).GetProperty("tools").EnumerateArray().Single(t => t.GetProperty("id").GetString() == "volanta").GetProperty("state").GetString()!;

    [Fact]
    public async Task An_app_not_found_is_started_by_the_press_once_its_file_is_there()
    {
        await using var e = await Evening.Ready();
        e.Pc.Pc.Remove(Evening.Before);
        await e.Linked();
        await e.Dispatch("justFly");
        await e.Turns(10);
        Assert.False((await e.Starting()).GetProperty("canRest").GetBoolean());
        e.Pc.Pc.Put(Evening.Before, "Volanta");
        await e.Turns(2, 5);
        Assert.True((await e.Starting()).GetProperty("canRest").GetBoolean());
        await e.Host.Ok($"/api/flights/{e.Id}/starting/rest");
        await e.Turns(4);
        Assert.Contains("before", e.Started);
    }

    [Fact]
    public async Task A_changed_app_switched_off_and_on_again_may_be_tried_again()
    {
        await using var e = await Evening.Ready();
        e.Pc.Pc.Put(Evening.Before, "updated");
        await e.Linked();
        await e.Dispatch("justFly");
        await e.Turns(10);
        Assert.Equal("none", (await e.Host.State()).GetProperty("flight").Ask("startRest"));
        await e.Host.Setup("apps/app", new { id = "volanta", on = false, moment = "beforeSim" });
        await e.Turns(1);
        await e.Host.Setup("apps/app", new { id = "volanta", on = true, moment = "beforeSim" });
        await e.Turns(1);
        Assert.True((await e.Starting()).GetProperty("canRest").GetBoolean());
        await e.Host.Ok($"/api/flights/{e.Id}/starting/rest");
        await e.Turns(4);
        Assert.Single((await e.Host.State()).GetProperty("appNotices").EnumerateArray());
        Assert.DoesNotContain("before", e.Started);
    }

    [Fact]
    public async Task No_to_a_changed_app_leaves_it_out_and_after_a_restart_it_is_asked_again()
    {
        using var folder = new TempFolder();
        await using var e = await Evening.Ready(folder);
        e.Pc.Pc.Put(Evening.Before, "updated");
        await e.Dispatch("justFly");
        await e.Turns(4);
        await e.Linked();
        await e.Turns(6);
        // Its own question stands: the rest has nothing to start.
        Assert.Equal(("volanta", false), (Assert.Single((await e.Starting()).GetProperty("missing").EnumerateArray()).GetString()!, (await e.Starting()).GetProperty("canRest").GetBoolean()));
        var notice = Assert.Single((await e.Host.State()).GetProperty("appNotices").EnumerateArray()).GetProperty("key").GetString();
        await e.Host.Ok($"/api/apps/notices/{notice}", new { start = false });
        Assert.Empty((await e.Starting()).GetProperty("missing").EnumerateArray());
        Assert.DoesNotContain("before", e.Started);
    }

    // The order, and the wait for MSFS.

    [Fact]
    public async Task Moved_over_MSFS_in_Flows_the_next_flight_follows_and_the_suggested_order_comes_back()
    {
        await using var e = await Evening.Ready();
        var moved = await e.Host.Setup("flows/move", new { scenario = "justFly", id = "little-navmap", up = true });
        Assert.Equal(["activeSky:before", "volanta:before", "little-navmap:before", "msfs2024:sim"], Places(moved));
        await e.Dispatch("justFly");
        await e.Turns();
        Assert.Equal("activeSky msfs2024 before after", e.Started);
        Assert.Equal(["activeSky", "volanta", "little-navmap", "msfs2024"],
            (await e.Starting()).GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("id").GetString()));
        var back = await e.Host.Setup("flows/suggested", new { });
        // wayPoint suggests Little Navmap before the sim; the pilot had it after.
        Assert.Equal(["activeSky:before", "volanta:before", "little-navmap:before", "msfs2024:sim"], Places(back));
    }

    private static List<string> Places(JsonElement setup) => setup.GetProperty("flows").GetProperty("justFly").EnumerateArray()
        .Where(l => l.TryGetProperty("place", out var p) && p.ValueKind == JsonValueKind.String)
        .Select(l => $"{l.GetProperty("id").GetString()}:{l.GetProperty("place").GetString()}").ToList();

    [Fact]
    public async Task MSFS_not_ready_in_time_says_so_and_Start_the_rest_waits_anew()
    {
        await using var e = await Evening.Ready();
        await e.Dispatch("justFly");
        await e.Turns(6);
        await e.Turns(15, 60);
        Assert.Equal("notReady", (await e.Starting()).GetProperty("sim").GetString());
        await e.Linked();
        await e.Turns(3);
        Assert.DoesNotContain("after", e.Started);
        await e.Host.Ok($"/api/flights/{e.Id}/starting/retry");
        await e.Turns(4);
        // MSFS runs: it is not started again.
        Assert.Equal("activeSky msfs2024 before after", e.Started);
        var (status, answer) = await e.Host.Post($"/api/flights/{e.Id}/starting/retry");
        Assert.Equal((System.Net.HttpStatusCode.Conflict, "nothing-held"), (status, answer.Code()));
    }

    [Fact]
    public async Task MSFS_is_loading_from_its_program_being_seen_until_it_lets_wayPoint_in_and_not_while_it_closes()
    {
        await using var e = await Evening.Ready();
        async Task<bool> Loading() => (await e.Host.State()).GetProperty("sim").TryGetProperty("loading", out _);
        await e.Dispatch("justFly");
        Assert.False(await Loading());
        await e.Turns(6);
        Assert.True(await Loading());
        await e.Linked();
        Assert.False(await Loading());
        (await e.Source.Sink).TryWrite(new SimClosed(e.Source.Hand.GetUtcNow()));
        await e.Host.Until(s => s.GetProperty("sim").GetProperty("state").GetString() == "off");
        Assert.False(await Loading());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task A_free_flight_needs_From_and_not_To(string? from)
    {
        await using var e = await Evening.Ready();
        var (status, _) = await e.Host.Post("/api/flights", new { scenario = "justFly", from, to = "XEXB" });
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, status);
        await e.Host.Ok("/api/flights", new { scenario = "justFly", from = "XEXA" });
    }

    [Fact]
    public async Task MSFS_closed_while_waiting_says_so_and_Start_the_rest_starts_it()
    {
        await using var e = await Evening.Ready();
        await e.Dispatch("justFly");
        await e.Turns(6);
        e.SimRuns(ProgramId.Msfs2024, false);
        await e.Turns(3, comes: false);
        Assert.Equal("closed", (await e.Starting()).GetProperty("sim").GetString());
        await e.Host.Ok($"/api/flights/{e.Id}/starting/retry");
        await e.Turns(2);
        await e.Linked();
        await e.Turns(4);
        Assert.Equal("activeSky msfs2024 msfs2024 before after", e.Started);
    }
}
