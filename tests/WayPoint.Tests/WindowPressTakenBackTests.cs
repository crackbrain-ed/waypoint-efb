using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Booking;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Session;
using HeldLoop = WayPoint.Tests.TakenBackBeforeAnswerTests.HeldLoop;

namespace WayPoint.Tests;

/// <summary>
/// The presses in wayPoint's own windows: one that was allowed and not made yet is taken back before the pilot's Cancel,
/// "Not now" or changed setting is answered. The press is held right after the flight said yes to it.
/// </summary>
public sealed class WindowPressTakenBackTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    /// <summary>Holds a window's press once it was allowed: the flight's yes goes on to the window only at the gate.</summary>
    internal sealed class HeldYes
    {
        private readonly TaskCompletionSource _allowed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Task _look = Task.CompletedTask;

        public async Task<bool> Hold(Task<bool> asked)
        {
            if (!await asked) return false;
            _allowed.TrySetResult();
            await _gate.Task;
            return true;
        }

        /// <summary>The same for a yes that carries the time of the press.</summary>
        public async Task<DateTimeOffset?> Hold(Task<DateTimeOffset?> asked)
        {
            var recorded = await asked;
            return await Hold(Task.FromResult(recorded is not null)) ? recorded : null;
        }

        /// <summary>Look after look until the press is allowed; the bound is a count of looks, not a time.</summary>
        public async Task Reached(ManualClock clock, Func<Task> look)
        {
            for (var i = 0; !_allowed.Task.IsCompleted; i++)
            {
                Assert.True(i < 200, "the press was never allowed");
                clock.Advance(ManualClock.Look);
                await Task.WhenAny(look(), _allowed.Task).WaitAsync(Limit);
            }
            // The held look may be the window's own. This one waits behind it, and so is over only after it.
            _look = look();
        }

        /// <summary>The window has its yes, and what it does with it is done.</summary>
        public Task GoOn()
        {
            _gate.TrySetResult();
            return _look.WaitAsync(Limit);
        }
    }

    private sealed class HeldFiling(IFilingJobTold inner, HeldYes yes) : IFilingJobTold
    {
        public void Step(FilingStep step) => inner.Step(step);
        public Task<bool> MayPressAsync() => yes.Hold(inner.MayPressAsync());
        public bool SwitchedOn => inner.SwitchedOn;
        public void NoWindow() => inner.NoWindow();
    }

    private sealed class HeldPlan(IPlanJobTold inner, HeldYes yes) : IPlanJobTold
    {
        public bool SwitchedOn => inner.SwitchedOn;
        public void Step(MakingStep step) => inner.Step(step);
        public Task<bool> MayPressAsync() => yes.Hold(inner.MayPressAsync());
        public void NotPressed() => inner.NotPressed();
        public void BriefingSeen() => inner.BriefingSeen();
        public void NoWindow() => inner.NoWindow();
        public void NoPage() => inner.NoPage();
        public void UseBrowser() => inner.UseBrowser();
    }

    internal sealed class HeldJumpseat(IJumpseatTold inner, HeldYes yes) : IJumpseatTold
    {
        public void Step(JumpseatAt at) => inner.Step(at);
        public Task<bool> MayPressAsync() => yes.Hold(inner.MayPressAsync());
        public void Over(JumpseatOver over) => inner.Over(over);
        public bool SwitchedOn => inner.SwitchedOn;
    }

    /// <summary>What the window has at work. Read directly: the program has no use for it.</summary>
    internal static object Running(object window) => window.GetType().GetField("_running", Any)!.GetValue(window)!;
    internal static T Get<T>(object running, string field) => (T)running.GetType().GetField(field, Any)!.GetValue(running)!;
    internal static void Set(object running, string field, object value) => running.GetType().GetField(field, Any)!.SetValue(running, value);
    internal static WorkerPlans Plans(Host host) => Get<WorkerPlans>(host.Worker, "_plans");

    /// <summary>
    /// Saves the setting while the worker is busy with something else, and judges at its answer. An answer that does not wait
    /// for the worker comes at once, and then what it took back still stands.
    /// </summary>
    internal static async Task Saved(Host host, string step, Func<string?, object> body, Func<Task> atTheAnswer)
    {
        var version = (await host.Http.GetFromJsonAsync<JsonElement>("/api/setup")).GetProperty("version").GetString();
        using var go = new ManualResetEventSlim();
        var busy = host.Command((_, _) => go.Wait(Limit));
        try
        {
            var saved = host.Ok($"/api/setup/{step}", body(version));
            if (await Task.WhenAny(saved, Task.Delay(TimeSpan.FromSeconds(1))) != saved) go.Set();
            await saved;
            await atTheAnswer();
        }
        finally { go.Set(); }
        await busy;
    }

    /// <summary>The network's own plugin, but the press is held inside its call.</summary>
    private static NetworkFiling Held(HeldYes yes)
    {
        var own = new WayPoint.Plugins.Vatsim.VatsimPlugin();
        var plugin = new Plugins.FilingPluginTests.Files("vatsim") { Manifest = own.Manifest, Facts = own.Facts };
        plugin.Does = async (plan, form, ct) =>
        {
            await yes.Hold(Task.FromResult(true));
            return await plugin.Press(plan, form, ct);
        };
        return NetworkFiling.Of(Plugins.TestPlugin.Started([plugin]).Registry, "vatsim")!;
    }

    /// <summary>A flight whose filing was allowed its press, which is not made yet.</summary>
    private static async Task<(FilingWindowHostTests.Run Run, HeldYes Yes)> Filing(bool inThePlugin = false, TempFolder? folder = null)
    {
        var run = await FilingWindowHostTests.Run.Start(clock: new ManualClock(), folder: folder);
        await run.Planned();
        await run.Feed();
        await run.Until(() => run.Pages.Windows.Count == 1);
        var yes = await Held(run.Host, run.Clock!, inThePlugin);
        Assert.Equal(0, run.Clicks);
        return (run, yes);
    }

    /// <summary>The open window's press, allowed and held.</summary>
    private static async Task<HeldYes> Held(Host host, ManualClock clock, bool inThePlugin)
    {
        var yes = new HeldYes();
        var running = Running(host.Filing);
        var job = Get<FilingJob>(running, "Job");
        Set(running, "Job", inThePlugin ? job with { On = Held(yes) } : job with { Told = new HeldFiling(job.Told, yes) });
        await yes.Reached(clock, host.Filing.LookAsync);
        return yes;
    }

    /// <summary>The windows with the filled form. The switch turned on opens one more, which only looks whether the pilot is signed in.</summary>
    private static IEnumerable<ScriptedWindow> Forms(FilingWindowHostTests.Run run) => run.Pages.Windows.Where(w => w.Address.Query.Length > 0);

    /// <summary>Risk 1 for the commands.</summary>
    [Theory]
    [InlineData("cancel")]
    [InlineData("notNow")]
    public async Task A_filing_is_taken_back_before_the_command_answers(string how)
    {
        var (run, yes) = await Filing();
        await using var _ = run;
        var worker = run.Host.Worker;
        var loop = new HeldLoop();
        try
        {
            Task<(CommandResult Result, Snapshot Snapshot)>? answer = null;
            await loop.Answered(run.Host, () => answer = how == "cancel" ? worker.CancelAsync(run.Id) : worker.SkipAskAsync(run.Id, AskId.SubmitFiling));
            // Judged with the loop still held: what the pilot was told holds already.
            await yes.GoOn();
            Assert.Equal(0, run.Clicks);
            Assert.True(run.Pages.Window.Closed);
            Assert.Equal(CommandResult.Ok, (await answer!).Result);
        }
        finally { loop.Release(); }
        Assert.Single(run.Pages.Windows);
    }

    /// <summary>Risks 1 and 3 for a setting. The press was allowed and is in the file: nothing says that it was not made.</summary>
    [Theory]
    [InlineData("vatsim/window")]
    [InlineData("vatsim")]
    [InlineData("vatsim/skip")]
    public async Task A_filing_is_taken_back_before_the_setting_that_ends_it_answers(string step)
    {
        var (run, yes) = await Filing();
        await using var _ = run;
        await Saved(run.Host, step, version => step switch
        {
            "vatsim/window" => new { on = false, version },
            // With the choice made the ID is saved without a question to the worker first.
            "vatsim" => new { value = "9000002", version, history = "keep" },
            _ => new { version, history = "keep" },
        }, async () =>
        {
            Assert.True(run.Pages.Window.Closed);
            await yes.GoOn();
            Assert.Equal(0, run.Clicks);
        });
        Assert.NotNull(run.Record!.PressedAt);
        if (step != "vatsim/window") return;
        await run.Host.Setup("vatsim/window", new { on = true });
        await run.Feed();
        var ask = FilingWindowHostTests.Run.Filing(await run.Host.State());
        Assert.Equal("stopped", ask.GetProperty("window").GetString());
        Assert.StartsWith("wayPoint doesn't know if the plan was filed.", ask.GetProperty("line").GetString());
        // And it is not made a second time.
        Assert.Single(Forms(run));
    }

    /// <summary>Risk 3, the other way round: the click was made, and the switch goes off before the feed shows anything.</summary>
    [Fact]
    public async Task A_filing_that_was_pressed_is_not_said_to_be_unpressed_when_it_is_stopped()
    {
        var (run, yes) = await Filing();
        await using var _ = run;
        await yes.GoOn();
        Assert.Equal(1, run.Clicks);
        await run.Host.Setup("vatsim/window", new { on = false });
        Assert.True(run.Pages.Window.Closed);
        await run.Host.Setup("vatsim/window", new { on = true });
        await run.Feed();
        Assert.StartsWith("wayPoint doesn't know if the plan was filed.", FilingWindowHostTests.Run.Filing(await run.Host.State()).GetProperty("line").GetString());
        Assert.NotNull(run.Record!.PressedAt);
        Assert.Equal((1, 1), (run.Clicks, Forms(run).Count()));
    }

    /// <summary>
    /// K19, risk 1: what the yes was given on goes while the plugin has the press. Nothing is filed, now or later, and it is not said that nothing was.
    /// </summary>
    [Theory]
    [InlineData("nothing")]
    [InlineData("plan")]
    [InlineData("callsign")]
    [InlineData("filed")]
    [InlineData("standing")]
    [InlineData("stale")]
    [InlineData("switch")]
    [InlineData("id")]
    [InlineData("ask")]
    [InlineData("end")]
    public async Task A_fact_that_goes_while_the_plugin_has_the_press_takes_it_back(string goes)
    {
        var (run, yes) = await Filing(inThePlugin: true);
        await using var _ = run;
        var window = run.Pages.Window;
        run.Source.Hand.Advance(TimeSpan.FromSeconds(1));
        var now = run.Source.Hand.GetUtcNow();
        switch (goes)
        {
            case "plan" or "callsign":
                await run.Read(id => Tests.Plans.Read("made-again.json", id) is var made
                    ? made with { Plan = made.Plan with { MadeAt = now, Callsign = goes == "plan" ? made.Plan.Callsign : "XAMPLE2" } } : null!);
                await run.Host.Until(s => s.GetProperty("flight").GetProperty("planRead").TryGetProperty("latest", out var latest)
                    && latest.GetProperty("requestId").GetString() == "900000004");
                break;
            case "filed":
                run.Vatsim.Filed = ScriptedVatsim.Plan(now);
                await run.Feed();
                await run.Ask(a => a.GetProperty("state").GetString() == "seen");
                break;
            case "standing":
                run.Vatsim.Connected = ScriptedVatsim.Plan(now.AddHours(-2));
                await run.Feed();
                break;
            case "stale":
                run.Vatsim.Silent = true;
                await run.Feed(300);
                break;
            case "switch":
                await run.Host.Setup("vatsim/window", new { on = false });
                break;
            case "id":
                await run.Host.Setup("vatsim", new { value = "9000002", history = "keep" });
                break;
            case "ask":
                Assert.Equal(CommandResult.Ok, (await run.Host.Worker.SkipAskAsync(run.Id, AskId.SubmitFiling)).Result);
                break;
            case "end":
                Assert.Equal(CommandResult.Ok, (await run.Host.Worker.EndAsync(run.Id)).Result);
                break;
        }
        await yes.GoOn();
        for (var i = 0; i < 20; i++) await run.Look();
        Assert.Equal(goes == "nothing" ? 1 : 0, window.Clicks);
        Assert.Equal(goes == "nothing" ? 1 : 0, window.Commands.Count(c => c == "press!"));
        Assert.Single(Forms(run));
        if (goes == "end") return;
        Assert.NotNull(run.Record!.PressedAt);
        if (goes is "standing" or "stale" or "plan" or "callsign") Assert.StartsWith("wayPoint doesn't know if the plan was filed.", FilingWindowHostTests.Run.Filing(await run.Host.State()).GetProperty("line").GetString());
    }

    /// <summary>
    /// The page's button between the yes and the click hands the window one more job, which only looks. The press under way is still
    /// watched: a fact that goes takes it back.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_look_at_the_form_leaves_the_press_that_is_under_way_watched(bool goes)
    {
        var (run, yes) = await Filing(inThePlugin: true);
        await using var _ = run;
        await run.Host.Ok($"/api/flights/{run.Id}/filing/open");
        if (goes)
        {
            run.Vatsim.Connected = ScriptedVatsim.Plan(run.Source.Hand.GetUtcNow().AddHours(-2));
            await run.Feed();
        }
        await yes.GoOn();
        for (var i = 0; i < 20; i++) await run.Look();
        Assert.Equal((goes ? 0 : 1, 1), (run.Clicks, Forms(run).Count()));
    }

    /// <summary>The ID is saved, and the button's command comes before the word of it: the press asked for under the old ID is not made.</summary>
    [Fact]
    public async Task A_look_at_the_form_under_another_id_does_not_carry_the_old_ids_press()
    {
        var (run, yes) = await Filing(inThePlugin: true);
        await using var _ = run;
        var window = run.Pages.Window;
        using var go = new ManualResetEventSlim();
        var busy = run.Host.Command((_, _) => go.Wait(Limit));
        var opened = run.Host.Worker.OpenFilingAsync(run.Id);
        Task saved;
        try
        {
            saved = run.Host.Setup("vatsim", new { value = "9000002", history = "keep" });
            Assert.True(SpinWait.SpinUntil(() => Plans(run.Host).Setup.Settings.Member?.Value == "9000002", Limit));
        }
        finally { go.Set(); }
        await busy;
        await opened;
        await saved;
        await yes.GoOn();
        for (var i = 0; i < 20; i++) await run.Look();
        Assert.Equal((0, 0), (window.Clicks, run.Clicks));
    }

    /// <summary>The program ends between the press being written down and the click: the next start can't tell, and presses nothing.</summary>
    [Fact]
    public async Task A_restart_between_the_yes_and_the_click_cant_tell_and_presses_nothing()
    {
        using var folder = new TempFolder();
        var (first, yes) = await Filing(inThePlugin: true, folder);
        var id = first.Id;
        await first.DisposeAsync();
        await yes.GoOn();
        Assert.Equal(0, first.Clicks);
        await using var run = await FilingWindowHostTests.Run.Start(folder: folder);
        run.Id = id;
        for (var i = 0; i < 3; i++) await run.Feed();
        await run.Quiet();
        Assert.NotNull(run.Record!.PressedAt);
        Assert.StartsWith("wayPoint doesn't know if the plan was filed.", FilingWindowHostTests.Run.Filing(await run.Host.State()).GetProperty("line").GetString());
        Assert.Equal((0, 0), (run.Clicks, Forms(run).Count()));
    }

    /// <summary>The one filing of a return to the network: what its yes was given on goes while the plugin has the press.</summary>
    [Theory]
    [InlineData("nothing")]
    [InlineData("shows")]
    [InlineData("prefiled")]
    [InlineData("plan")]
    [InlineData("end")]
    public async Task A_filing_after_a_time_away_is_taken_back_when_a_fact_goes(string goes)
    {
        var pages = new ScriptedPages();
        var clock = new ManualClock();
        await using var run = await VPilotHostTests.Run.Start(rounds: new ManualClock(), pages: pages, filing: clock);
        await run.Host.Setup("vatsim/window", new { on = true });
        await run.Filed();
        await run.Turns(1);
        await run.Counting("connect");
        await run.Host.Ok($"/api/flights/{run.Id}/vpilot/stop", new { round = (await run.Round("connect"))!.Value });
        run.VPilot.Say(new VPilotState.Connected("XAMPLE1", "XTWN"));
        run.Vatsim.Connected = run.Vatsim.Filed;
        await run.Sim(1450);
        await run.Host.PollNetwork();
        await run.Turns(1);
        Task Says(string step) => VPilotHostTests.Until(async () =>
            (await run.Host.State()).GetProperty("flight").TryGetProperty("away", out var away) && away.GetProperty("step").GetString() == step);
        run.VPilot.Say(new VPilotState.Disconnected());
        await Says("away");
        run.Vatsim.Connected = null;
        await run.Host.Ok($"/api/flights/{run.Id}/away/back");
        await run.Sim(1500);
        await run.Host.PollNetwork();
        await run.Turns(1);
        await VPilotHostTests.Until(() => Task.FromResult(run.VPilot.State is VPilotState.Connected));
        await run.Turns(1);
        await Says("lookingForPlan");
        pages.Forget();
        run.Vatsim.Planless = true;
        var at = 1500;
        for (; pages.Windows.Count == 0; at += 20)
        {
            Assert.True(at < 2200, "the return's filing never started: " + (await run.Host.State()).GetProperty("flight").GetProperty("away"));
            await run.Sim(at + 20);
            await run.Host.PollNetwork();
            await run.Turns(1);
        }
        await run.Host.Round();
        var yes = await Held(run.Host, clock, inThePlugin: true);
        switch (goes)
        {
            case "shows":
                run.Vatsim.Connected = ScriptedVatsim.Plan(run.Source.Hand.GetUtcNow(), "XAAAB XZZZZ");
                break;
            case "prefiled":
                run.Vatsim.Prefile = ScriptedVatsim.Plan(run.Source.Hand.GetUtcNow());
                break;
            case "plan":
                await run.Host.Command((s, _) => ConnectTakenBackTests.ReplacePlan(s));
                break;
            case "end":
                Assert.Equal(CommandResult.Ok, await run.Host.Command((s, now) => s.PressAway(run.Id, AwayPress.End, now)));
                break;
        }
        if (goes is "shows" or "prefiled")
        {
            await run.Sim(at + 31);
            await run.Host.PollNetwork();
        }
        await yes.GoOn();
        for (var i = 0; i < 20; i++)
        {
            clock.Advance(FilingWindow.Every);
            await run.Host.Filing.LookAsync();
        }
        Assert.Equal(goes == "nothing" ? 1 : 0, pages.Windows.Sum(w => w.Clicks));
    }

    /// <summary>Risk 2: commands about something else neither end the job nor start it again, before the press and after it.</summary>
    [Fact]
    public async Task A_filing_still_wanted_is_made_once()
    {
        var (run, yes) = await Filing();
        await using var _ = run;
        var loop = new HeldLoop();
        try
        {
            await loop.Answered(run.Host, () => run.Host.Worker.ClearMessagesAsync(run.Id));
            Assert.False(run.Pages.Window.Closed);
            await yes.GoOn();
            Assert.Equal(1, run.Clicks);
        }
        finally { loop.Release(); }
        await run.Host.Worker.SettingAppliedAsync();
        await run.Feed();
        for (var i = 0; i < 20; i++) await run.Look();
        Assert.Equal((1, 1, false), (run.Clicks, run.Pages.Windows.Count, run.Pages.Window.Closed));
    }

    /// <summary>
    /// Risks 1 and 3 when the pilot takes "File it myself": the page opens for them, and wayPoint's press does not come as a second
    /// filing. The press is in the file, so it is not said that nothing was filed.
    /// </summary>
    [Fact]
    public async Task A_filing_is_taken_back_before_the_pilots_own_way_answers()
    {
        var (run, yes) = await Filing();
        await using var _ = run;
        await run.Host.Ok($"/api/flights/{run.Id}/filing/open", new { site = true });
        Assert.Equal("my.vatsim.net", run.Host.Opener.Opened.Last().Host);
        await yes.GoOn();
        for (var i = 0; i < 20; i++) await run.Look();
        Assert.Equal((0, 1), (run.Clicks, Forms(run).Count()));
        Assert.StartsWith("wayPoint doesn't know if the plan was filed.", FilingWindowHostTests.Run.Filing(await run.Host.State()).GetProperty("line").GetString());
    }

    /// <summary>Risk 1 for SimBrief's Generate, given back to the pilot: wayPoint does not press, and the window stays for them.</summary>
    [Fact]
    public async Task A_plans_press_is_the_pilots_once_the_setting_answers()
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, windows: pages.Clock);
        var (window, yes, _) = await Plan(host, pages);
        await Saved(host, "simbrief/make", version => new { on = false, version }, async () =>
        {
            await yes.GoOn();
            Assert.Equal((0, false), (window.Clicks, window.Closed));
        });
        var ask = (await host.State()).GetProperty("flight").GetProperty("asks").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "makePlan");
        Assert.Contains("Press Generate Flight there", ask.GetProperty("line").GetString());
        await host.Pass(10);
        Assert.Equal((0, false), (window.Clicks, window.Closed));
    }

    /// <summary>A flight whose plan was allowed its press in SimBrief's window, which is not made yet.</summary>
    private static async Task<(ScriptedWindow Window, HeldYes Yes, string Id)> Plan(Host host, ScriptedPages pages)
    {
        await VatsimRouteTests.SetUp(host);
        await host.Setup("simbrief/make", new { on = true });
        await pages.ForgetChecks(host);
        var id = (await host.Ok("/api/flights", VatsimRouteTests.OnVatsim)).GetProperty("flight").GetProperty("id").GetString()!;
        var window = Assert.Single(pages.Windows);
        var yes = new HeldYes();
        var running = Running(host.HandOver);
        var job = Get<PlanJob>(running, "Job");
        Set(running, "Job", job with { Told = new HeldPlan(job.Told, yes) });
        await yes.Reached(pages.Clock, host.HandOver.LookAsync);
        return (window, yes, id);
    }

    /// <summary>Risk 1 for SimBrief's Generate: the settings that take it from wayPoint's window. The commands ended it before already.</summary>
    [Theory]
    [InlineData("simbrief/browser")]
    [InlineData("simbrief/skip")]
    [InlineData("cancel")]
    [InlineData("notNow")]
    public async Task A_plans_press_is_taken_back_before_the_answer(string how)
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, windows: pages.Clock);
        var (window, yes, id) = await Plan(host, pages);

        async Task TakenBack()
        {
            Assert.True(window.Closed);
            await yes.GoOn();
            Assert.Equal(0, window.Clicks);
        }
        if (how.StartsWith("simbrief", StringComparison.Ordinal))
        {
            await Saved(host, how, version => how == "simbrief/browser" ? new { on = true, version } : new { version }, TakenBack);
            return;
        }
        var loop = new HeldLoop();
        try
        {
            await loop.Answered(host, () => how == "cancel" ? host.Cancel(id) : host.Worker.SkipAskAsync(id, AskId.MakePlan));
            await TakenBack();
        }
        finally { loop.Release(); }
    }

    /// <summary>
    /// Risks 1 and 3 for the booking. The scripted page has no booking form, so the press is asked for as the window asks; that a
    /// window stopped then makes no click is BookingWindowTests'.
    /// </summary>
    [Theory]
    [InlineData("airline/window")]
    [InlineData("airline")]
    [InlineData("airline/skip")]
    [InlineData("cancel")]
    [InlineData("notNow")]
    public async Task A_booking_is_taken_back_before_the_answer(string how)
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true, windows: pages.Clock);
        await host.SetUp();
        await host.Setup("airline", new { value = "airline.example" });
        await pages.ForgetChecks(host);
        var id = (await host.Dispatched(new
        {
            scenario = "vamsysOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00",
        })).GetProperty("flight").GetProperty("id").GetString()!;
        var window = Assert.Single(pages.Windows);
        var booking = Plans(host).Booking!;
        var job = Get<BookingJob>(Running(booking), "Job");
        Assert.NotNull(await job.Told.MayPressAsync(job.Values));

        Task TakenBack()
        {
            Assert.True(window.Closed);
            Assert.False(booking.Busy);
            return Task.CompletedTask;
        }
        if (how.StartsWith("airline", StringComparison.Ordinal))
        {
            await Saved(host, how, version => how switch
            {
                "airline/window" => new { on = false, version },
                "airline" => new { value = "other.example", version },
                _ => new { version },
            }, TakenBack);
            // It may have been pressed for all the flight knows: nothing invites a second one.
            if (how != "airline/skip") Assert.Equal(BookingAt.CantTell, await host.Command((s, _) => s.BookingStepOf(id)?.At));
            return;
        }
        var loop = new HeldLoop();
        try
        {
            await loop.Answered(host, () => how == "cancel" ? host.Cancel(id) : host.Worker.SkipAskAsync(id, AskId.MakePlan));
            await TakenBack();
        }
        finally { loop.Release(); }
    }

    /// <summary>
    /// Risks 1 and 3 for the jumpseat: allowed and written down, then the switch goes off or the airline is another one. It is
    /// certain that nothing was pressed, so the record goes too.
    /// </summary>
    [Theory]
    [InlineData("airline/window")]
    [InlineData("airline")]
    [InlineData("airline/skip")]
    public async Task A_jumpseat_is_taken_back_with_its_record_before_the_setting_answers(string step)
    {
        await using var a = await JumpseatRoutesTests.Airline.Open();
        await a.Begin();
        var jumpseat = Plans(a.Host).Jumpseat!;
        var yes = new HeldYes();
        var running = Running(jumpseat);
        Set(running, "Told", new HeldJumpseat(Get<IJumpseatTold>(running, "Told"), yes));
        await yes.Reached(a.Pages.Clock, jumpseat.LookAsync);
        Assert.NotEqual("", a.File);
        await Saved(a.Host, step, version => step switch
        {
            "airline/window" => new { on = false, version },
            "airline" => new { value = "other.example", version },
            _ => new { version },
        }, async () =>
        {
            Assert.True(a.Windows.Single().Closed);
            await yes.GoOn();
            Assert.Equal(0, a.Submits);
        });
        Assert.Equal("", a.File);
        Assert.Null(await a.View());
    }

    /// <summary>Risk 3: a jumpseat that was pressed is not said to be unpressed. It ends by itself, as before.</summary>
    [Fact]
    public async Task A_jumpseat_that_was_pressed_keeps_its_record_when_the_switch_goes_off()
    {
        await using var a = await JumpseatRoutesTests.Airline.Open();
        a.Works = false;
        await a.Begin();
        await a.For(() => Task.FromResult(a.Submits == 1 ? "pressed" : null), "pressed");
        await a.Host.Setup("airline/window", new { on = false });
        Assert.False(a.Windows.Single().Closed);
        Assert.NotEqual("", a.File);
        // Said again with the switch on: with it off the page shows nothing of a jumpseat.
        await a.Host.Setup("airline/window", new { on = true });
        Assert.NotNull(await a.View());
    }
}
