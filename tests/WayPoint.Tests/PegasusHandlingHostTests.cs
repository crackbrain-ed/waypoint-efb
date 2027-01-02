using System.Net;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Closing;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Plugins;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using static WayPoint.Tests.PegasusHandlingHostTests;
using static WayPoint.Tests.PegasusTakenBackHostTests;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The scripted window, noting every look and press; a press can be held before it is made.</summary>
internal sealed class NotingWindow(ITrackerWindow inner) : ITrackerWindow
{
    public Func<string, bool> Allowed { get => inner.Allowed; set => inner.Allowed = value; }
    public int Looks;
    /// <summary>The attempts to press Complete Flight or Submit.</summary>
    public List<TrackerStep> Attempts { get; } = [];
    /// <summary>The presses of Continue, Refresh, Next and Start Flight that were made.</summary>
    public List<TrackerStep> Prepared { get; } = [];
    public TaskCompletionSource PressBegan { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource? Gate { get; set; }
    /// <summary>Completes when the token handed to the press is cancelled (the take-back).</summary>
    public TaskCompletionSource PressCancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    /// <summary>Runs inside the press, before it is made.</summary>
    public Action Pressing { get; set; } = () => { };
    public List<PressResult> Results { get; } = [];
    /// <summary>Holds the answer back after the press is made.</summary>
    public TaskCompletionSource? Answering { get; set; }
    public TaskCompletionSource Made { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool Throws { get; set; }
    public bool Hangs { get; set; }
    public bool PressThrows { get; set; }
    public bool PressHangs { get; set; }
    /// <summary>Holds a look after it began, before it reads the window.</summary>
    public TaskCompletionSource? LookGate { get; set; }
    public TaskCompletionSource LookBegan { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TrackerLook? LastLook { get; private set; }
    /// <summary>Holds the next look again.</summary>
    public void HoldNextLook() { LookBegan = new(TaskCreationOptions.RunContinuationsAsynchronously); LookGate = new(); }
    /// <summary>Holds a press of Continue, Refresh, Next or Start Flight before it is made.</summary>
    public TaskCompletionSource? PrepareGate { get; set; }
    public TaskCompletionSource PrepareBegan { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    /// <summary>The window is minimised: it is so until it is brought back, or stays so.</summary>
    public bool Hidden { get; set; }
    public bool ComesBack { get; set; }
    /// <summary>Runs after it was decided to bring the window back, before it is done.</summary>
    public Func<Task> Showing { get; set; } = () => Task.CompletedTask;
    public List<TrackerStep> Shown { get; } = [];

    public async Task<bool> ShowAsync(TrackerStep step, FlightRoles? chosen, Func<bool> may, CancellationToken ct)
    {
        await Showing();
        if (!may()) return false;
        Shown.Add(step);
        Hidden &= !ComesBack;
        return !Hidden;
    }

    /// <summary>The expected flight each look and press was given.</summary>
    public List<TrackedFlight?> Flights { get; } = [];

    public async Task<TrackerLook> LookAsync(FlightRoles? chosen, TrackedFlight? flight, CancellationToken ct)
    {
        lock (Flights) Flights.Add(flight);
        Interlocked.Increment(ref Looks);
        if (Throws) throw new InvalidOperationException("no window");
        if (Hangs) await new TaskCompletionSource().Task;
        var seen = Hidden ? new(WindowReach.TrayOnly) : await inner.LookAsync(chosen, flight, ct);
        LastLook = seen;
        if (LookGate is { } held)
        {
            LookBegan.TrySetResult();
            await held.Task;
        }
        return seen;
    }

    public async Task<PressAnswer> PressAsync(
        TrackerStep step, TrackerLook seen, FlightRoles? chosen, TrackedFlight? flight, Func<bool> goesOut, CancellationToken ct)
    {
        lock (Flights) Flights.Add(flight);
        if (step is not (TrackerStep.Complete or TrackerStep.Submit))
        {
            // The Prepare presses are noted apart, so the on-stand tests below see only their own.
            if (PrepareGate is { } held)
            {
                PrepareBegan.TrySetResult();
                await held.Task;
            }
            var prepared = await inner.PressAsync(step, seen, chosen, flight, goesOut, ct);
            lock (Prepared) Prepared.Add(step);
            return prepared;
        }
        lock (Attempts) Attempts.Add(step);
        ct.Register(() => PressCancelled.TrySetResult());
        Pressing();
        PressBegan.TrySetResult();
        if (PressThrows) throw new InvalidOperationException("no window");
        if (PressHangs) await new TaskCompletionSource().Task;
        if (Gate is { } gate) await gate.Task;
        var answer = await inner.PressAsync(step, seen, chosen, flight, goesOut, ct);
        lock (Results) Results.Add(answer.Result);
        Made.TrySetResult();
        if (Answering is { } answering) await answering.Task;
        return answer;
    }
}

/// <summary>A log whose read can be held, so that something else happens in the middle of a turn.</summary>
internal sealed class GatedLog(IProgramLog inner) : IProgramLog
{
    public ManualResetEventSlim? Gate { get; set; }
    public ManualResetEventSlim Reading { get; } = new();
    /// <summary>A line more at the next read.</summary>
    public string? Adds { get; set; }

    public bool? Back(Func<string, bool> found, CancellationToken ct) => inner.Back(found, ct);

    public LogLines Since(string watch)
    {
        if (Gate is { } gate)
        {
            Reading.Set();
            gate.Wait(Hung);
        }
        var read = inner.Since(watch);
        if (Adds is not { } line) return read;
        Adds = null;
        return read with { Lines = read.Lines.Add(line) };
    }
}

/// <summary>The example flight with a scripted Pegasus, fed by hand on one clock.</summary>
internal sealed class HandledRun : IAsyncDisposable
{
    public PumpedSource Source { get; } = VamsysRunTests.AtTheStart();
    public ScriptedTracker Script { get; }
    public NotingWindow Window { get; }
    public GatedLog Log { get; private set; } = null!;
    public FixedProgramWatch Watch { get; } = new();
    public Host Host { get; private set; } = null!;
    /// <summary>Every line a Pegasus ask has said.</summary>
    public List<string> Lines { get; } = [];
    public List<(bool Pegasus, bool Closing)> Countdowns { get; } = [];
    private System.Threading.Channels.Channel<WayPoint.Core.Session.Snapshot>? _page;
    private Task _turn = Task.CompletedTask;

    /// <summary>Read once: the script asks for the start at every look, and a run repeats the last sample every second.</summary>
    private static readonly DateTimeOffset ExampleStart = Example().StartUtc;
    private static readonly WayPoint.Core.Sim.SimSampled LastSample = Example().Signals().OfType<WayPoint.Core.Sim.SimSampled>().Last();

    /// <param name="window">What stands over the script's window; without it the script itself.</param>
    private HandledRun(string script, Func<ScriptedTracker, ITrackerWindow>? window)
    {
        var path = Path.Combine(Path.GetDirectoryName(ExamplePath)!, "pegasus", script + ".jsonl");
        Script = new(path, () => Source.Hand.GetUtcNow() - ExampleStart, Source.Hand);
        Window = new(window?.Invoke(Script) ?? Script);
        Log = new(Script);
    }

    public static async Task<HandledRun> Start(
        string script = "handled", bool on = true, bool submit = true, bool page = true, ClosingParts? closing = null,
        Func<TempFolder, IFlightStore>? store = null, TempFolder? folder = null, PluginRegistry? plugins = null,
        Func<ScriptedTracker, ITrackerWindow>? window = null, HandParts? hand = null)
    {
        var run = new HandledRun(script, window);
        run.Host = await Host.Start(run.Source, folder: folder, pegasus: run.Log, closing: closing, store: store, watch: run.Watch, plugins: plugins,
            handling: new(run.Window, run.Source.Hand), hand: hand);
        await VamsysRunTests.SetUp(run.Host);
        if (on) await run.Host.Setup("pegasus", new { on = true });
        if (on && submit) await run.Host.Setup("pegasus/submit", new { on = true });
        if (page) run._page = run.Host.Page();
        return run;
    }

    public void CloseThePage() => Host.Unpage(_page!);
    public void OpenAPage() => _page = Host.Page();

    /// <summary>Completes when a press is held elsewhere than in the window: from then on no turn is begun.</summary>
    public Task? HeldBy { get; set; }

    /// <summary>One handling turn; a turn that sits in a held press is left to finish by itself.</summary>
    public async Task Turn()
    {
        if (Window.Gate is { } && Window.PressBegan.Task.IsCompleted) return;
        if (Window.PrepareGate is { } && Window.PrepareBegan.Task.IsCompleted) return;
        if (Window.LookGate is { } && Window.LookBegan.Task.IsCompleted) return;
        if (HeldBy is { IsCompleted: true }) return;
        _turn = Host.PollPegasus();
        if (HeldBy is { } held)
        {
            await Task.WhenAny(_turn, held);
            if (held.IsCompleted) return;
        }
        if (Window.LookGate is { }) { await Task.WhenAny(_turn, Window.LookBegan.Task); return; }
        if (Window.PrepareGate is { }) { await Task.WhenAny(_turn, Window.PrepareBegan.Task); return; }
        await Task.WhenAny(_turn, Window.PressBegan.Task.ContinueWith(_ => { }, TaskScheduler.Default).ContinueWith(
            async _ => { if (Window.Gate is null) await _turn; }, TaskScheduler.Default).Unwrap());
        var latest = Host.Latest;
        Countdowns.Add((latest.Tracker is { Step: "complete" or "submit" }, latest.Closing?.State == "countdown"));
        foreach (var ask in latest.Flight?.Asks ?? [])
            if (ask.Id.EndsWith("Pegasus", StringComparison.Ordinal) && !Lines.Contains(ask.Line)) Lines.Add(ask.Line);
    }

    public Task Finish() => _turn;

    /// <summary>The presses of Complete Flight and Submit; the Prepare presses are in <see cref="NotingWindow.Prepared"/>.</summary>
    public IReadOnlyList<TrackerStep> Pressed => Script.Presses.Where(c => c is TrackerStep.Complete or TrackerStep.Submit).ToList();

    /// <summary>A countdown for Complete Flight or Submit shows.</summary>
    public bool StandCountdown => Host.Latest.Tracker is { Step: "complete" or "submit" };

    /// <summary>From second 300 to 2,700 of the flight nothing is due in Pegasus, so the test waits only for every so many samples.</summary>
    internal const int CruiseStep = 15;

    /// <summary>Flies until the test says so, given the seconds of the replay so far.</summary>
    public Task<VamsysRunTests.Flown> FlyTo(Func<bool> stop, out Func<double> seconds, bool everySecond = false)
    {
        var at = 0.0;
        seconds = () => at;
        return VamsysRunTests.Fly(Host, Source, "vamsysVatsim", (_, now) => { at = now; return stop() || now > 3000; }, Turn, everySecond ? 1 : CruiseStep);
    }

    /// <param name="everySecond">For what must hold at every second of the cruise too.</param>
    public Task<VamsysRunTests.Flown> Fly(Func<bool> stop, bool everySecond = false) =>
        VamsysRunTests.Fly(Host, Source, "vamsysVatsim", (_, seconds) => stop() || seconds > 3000, Turn, everySecond ? 1 : CruiseStep);

    /// <summary>Seconds more of the last sample's time, a turn each.</summary>
    public async Task Run(int seconds, Func<bool>? stop = null, Func<WayPoint.Core.Sim.SimSample, WayPoint.Core.Sim.SimSample>? change = null)
    {
        for (var i = 0; i < seconds && stop?.Invoke() != true; i++)
        {
            Source.Hand.Advance(TimeSpan.FromSeconds(1));
            var sink = await Source.Sink;
            sink.TryWrite(LastSample with { At = Source.Hand.GetUtcNow(), Sample = change?.Invoke(LastSample.Sample) ?? LastSample.Sample });
            await Host.Command((_, _) => true);
            await Host.PollLocal();
            await Turn();
        }
    }

    /// <summary>One more sample, changed, with no turn.</summary>
    public async Task Sample(Func<WayPoint.Core.Sim.SimSample, WayPoint.Core.Sim.SimSample> change)
    {
        Source.Hand.Advance(TimeSpan.FromSeconds(1));
        (await Source.Sink).TryWrite(LastSample with { At = Source.Hand.GetUtcNow(), Sample = change(LastSample.Sample) });
        var until = DateTime.UtcNow + Hung;
        // The sample has to be in before anything else is asked of the worker.
        while (!((await Host.State()).GetProperty("sim").GetProperty("lastSampleAt") is { ValueKind: JsonValueKind.String } at
            && at.GetDateTimeOffset() >= Source.Hand.GetUtcNow()))
        {
            Assert.True(DateTime.UtcNow < until, "the sample never arrived");
            await Task.Delay(20);
        }
        await Host.Command((_, _) => true);
    }

    /// <summary>Lines of the log, as the other loop would bring them.</summary>
    public Task Arrive(params TrackerSign[] signs) => Host.Command((s, now) =>
    {
        s.TrackerArrived(s.TrackerWatch()!, new(true, signs), now);
        return true;
    });

    public async Task<JsonElement> Flight() => (await Host.State()).GetProperty("flight");

    public async Task<JsonElement> Ask(string id) =>
        (await Flight()).GetProperty("asks").EnumerateArray().Single(a => a.GetProperty("id").GetString() == id);

    public async Task<JsonElement?> Countdown() => (await Host.State()).TryGetProperty("pegasus", out var view) ? view : null;

    public ValueTask DisposeAsync() => Host.DisposeAsync();
}

/// <summary>
/// Handling Pegasus through the whole program. Every test flies a flight, and the tests of a class run one after another, so they
/// are in classes that take about as long as each other.
/// </summary>
public sealed class PegasusHandlingHostTests
{
    /// <summary>The four Prepare presses take rounds 1 to 4, so Complete Flight is the fifth countdown and Submit the sixth.</summary>
    internal const int CompleteRound = 5, SubmitRound = 6;

    internal const string MayBeSent = "Your report may already be sent. Look in Pegasus before you press anything.";
    internal const string MayBeCompleted = "The flight may already be completed in Pegasus. Look there before you press anything.";
    internal const string CompletePressed = "wayPoint pressed Complete Flight in Pegasus. Look there before you press anything.";
    internal const string PressComplete = "wayPoint needs you: press Complete Flight, then Submit in Pegasus.";
    internal const string Unseen = "wayPoint needs you: open wayPoint, or press Continue in Pegasus yourself.";

    [Fact]
    public async Task Off_makes_no_window_call_and_on_makes_them()
    {
        await using (var off = await HandledRun.Start(on: false))
        {
            await off.Fly(() => false, everySecond: true);
            await off.Run(30);
            Assert.Equal((0, 0), (off.Window.Looks, off.Window.Attempts.Count));
        }
        await using var on = await HandledRun.Start();
        await on.Fly(() => on.Pressed.Count == 2);
        Assert.True(on.Window.Looks > 0);
        Assert.Equal([TrackerStep.Complete, TrackerStep.Submit], on.Pressed);
    }

    /// <summary>The pilot puts the flight away while a press in the tracker is not back.</summary>
    [Fact]
    public async Task An_update_waits_for_a_press_that_is_still_out_after_Done()
    {
        await using var run = await HandledRun.Start();
        run.Window.Gate = new();
        var flown = await run.Fly(() => run.Window.PressBegan.Task.IsCompleted);
        UpdaterTests.FakeSource source = new();
        await using var updater = await VPilotHostTests.Newer(run.Host, source);
        await run.Host.Ok($"/api/flights/{flown.Id}/done", new { without = true });
        // Past the time in which what a press came to may still show: only the press itself is left.
        async Task Later()
        {
            run.Source.Hand.Advance(WayPoint.Core.Tracking.TrackerRules.TrackingWait + TimeSpan.FromSeconds(1));
            await run.Host.Command((_, _) => true);
        }
        await Later();
        Assert.Equal((true, WayPoint.Core.Updates.Updater.Result.FlightOpen), (run.Host.Latest.Flight!.Closed, updater.Install(() => { })));
        run.Window.Gate.SetResult();
        await run.Finish();
        await Later();
        Assert.Equal(WayPoint.Core.Updates.Updater.Result.Started, updater.Install(() => { }));
    }

    [Fact]
    public async Task Off_in_mid_countdown_stops_the_calls()
    {
        await using var run = await HandledRun.Start();
        await run.Fly(() => run.StandCountdown);
        await run.Host.Setup("pegasus", new { on = false });
        var looks = run.Window.Looks;
        await run.Run(20);
        Assert.Equal(looks, run.Window.Looks);
        Assert.Empty(run.Window.Attempts);
        Assert.Null(await run.Countdown());
    }

    [Theory]
    [InlineData("simbriefVatsim", true)]
    [InlineData("vamsysVatsim", false)]
    [InlineData("simbriefOffline", true)]
    [InlineData("justFly", true)]
    [InlineData("vamsysVatsim", true, true)]
    public async Task Scenarios_without_Pegasus_never_use_it(string scenario, bool ticked, bool used = false)
    {
        await using var run = await HandledRun.Start();
        await VamsysRunTests.SetUp(run.Host, ticked);
        await run.Host.Setup("scenarios", new { scenarios = new[] { "vamsysVatsim", "simbriefVatsim", "simbriefOffline", "justFly" } });
        await run.Host.Dispatched(VamsysRunTests.Booking(scenario), opens: scenario.StartsWith("vamsys"));
        if (scenario != "justFly") await ReadPlan(run);
        await run.Run(20);
        Assert.Equal(used, run.Window.Looks > 0);
    }

    [Fact]
    public async Task Pegasus_gone_in_flight_is_told_and_nothing_is_looked_at_pressed_started_or_logged()
    {
        await using var run = await HandledRun.Start();
        var (looks, log) = (0, 0);
        await run.Fly(() =>
        {
            var gone = run.Host.Latest is { Flight: { } flight, Stage.Id: Core.Stages.FlightStage.Cruise } && flight.Status == Core.Recording.FlightStatus.Open;
            if (gone && !run.Watch.States.ContainsKey(ProgramId.Pegasus)) (run.Watch.States[ProgramId.Pegasus], looks, log) = (false, run.Window.Looks, run.Host.Log.Count);
            return run.Host.Latest.Flight?.TrackerGone is not null;
        });
        Assert.NotNull(run.Host.Latest.Flight!.TrackerGone);
        Assert.Equal(looks, run.Window.Looks);
        Assert.DoesNotContain(run.Host.Log.Skip(log), l => l.Contains("Pegasus", StringComparison.Ordinal));
        Assert.Empty(run.Pressed);
        Assert.Empty(run.Host.Front.Asked);
        // The pilot's own press brings it.
        await run.Host.Ok($"/api/flights/{run.Host.Latest.Flight.Id}/pegasus/open");
        Assert.Equal([ProgramId.Pegasus], run.Host.Front.Asked);
    }

    [Fact]
    public async Task A_handled_flight_is_completed_submitted_and_Pegasus_closes_after_it()
    {
        var tools = new Tooling();
        tools.Pegasus.Verdict = PegasusVerdict.SendUnproven;
        await using var run = await HandledRun.Start(closing: tools.Parts);
        await run.Host.Setup("closing", new { on = true });
        var flown = await run.Fly(() => run.Pressed.Count == 2, everySecond: true);
        await run.Run(15, () => false);

        var complete = await run.Ask("completePegasus");
        Assert.Equal(("seen", "Pegasus sent your report"), (complete.GetProperty("state").GetString(), complete.GetProperty("fact").GetString()));
        Assert.Contains("Waiting for Pegasus to finish the flight.", run.Lines);
        Assert.Contains(run.Host.Log, l => l == "Pressing complete in Pegasus.");
        Assert.Contains(run.Host.Log, l => l == "Pressing submit in Pegasus.");
        Assert.DoesNotContain(run.Host.Log, l => l.Contains("No bookings", StringComparison.Ordinal) || l.Contains("No Flight", StringComparison.Ordinal));
        Assert.True(await run.Host.Command((s, _) => s.TrackerReportProven));

        // It outlives Done: the pilot may tap it before closing MSFS.
        await run.Host.Ok($"/api/flights/{flown.Id}/done");
        Assert.True(await run.Host.Command((s, _) => s.TrackerReportProven));
        await ClosingHostTests.Gone(run.Host, tools);
        await ClosingHostTests.Countdown(run.Host, tools, 5);
        await run.Turn();
        await ClosingHostTests.Countdown(run.Host, tools, 25);
        Assert.Contains(tools.Closer.Asked, a => a.Tool == ProgramId.Pegasus);
        // One countdown at a time, in every state seen, the closing one among them.
        Assert.Contains(run.Countdowns, c => c.Closing);
        Assert.Contains(run.Countdowns, c => c.Pegasus);
        Assert.DoesNotContain(run.Countdowns, c => c.Pegasus && c.Closing);
    }
}

/// <summary>Where wayPoint does not finish by itself, the ask says what is left to the pilot.</summary>
public sealed class PegasusHandlingAskHostTests
{
    [Theory]
    [InlineData("send-fails", MayBeSent, 2)]
    [InlineData("question", PressComplete, 0)]
    public async Task The_other_scripts_end_in_the_ask_with_one_line(string script, string line, int presses)
    {
        await using var run = await HandledRun.Start(script);
        await run.Fly(() => run.Lines.Contains(line));
        await run.Run(40);
        var ask = await run.Ask("completePegasus");
        Assert.Equal(line, ask.GetProperty("line").GetString());
        Assert.Contains(script == "send-fails" ? "Pegasus: the report is not proven sent" : "Pegasus: page not known", run.Host.Log);
        Assert.Equal(script == "send-fails" ? "Report not confirmed" : "Complete the flight in Pegasus", ask.GetProperty("title").GetString());
        Assert.Equal(presses, run.Pressed.Count);
        Assert.NotEqual("seen", ask.GetProperty("state").GetString());
    }

    [Fact]
    public async Task A_tray_only_pegasus_ends_in_the_ask_with_one_line_and_presses_nothing()
    {
        await using var run = await HandledRun.Start("tray");
        const string line = "Pegasus is running, but its window is hidden. Once it is open, wayPoint goes on by itself.";
        await run.Fly(() => run.Lines.Contains(line));
        await run.Run(40);
        var ask = await run.Ask("refreshPegasus");
        Assert.Equal((line, "Open Pegasus"), (ask.GetProperty("line").GetString(), ask.GetProperty("open").GetString()));
        Assert.Empty(run.Host.Front.Asked);
        Assert.Empty(run.Window.Prepared);
        Assert.Empty(run.Pressed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_window_minimised_on_stand_is_brought_back_once_and_the_pilot_is_asked_only_where_it_stays_hidden(bool comesBack)
    {
        await using var run = await HandledRun.Start();
        await run.Fly(() => run.StandCountdown);
        (run.Window.Hidden, run.Window.ComesBack) = (true, comesBack);
        await run.Run(90, () => run.Pressed.Count == 2, s => s with { OnRunway = false });
        Assert.Equal([TrackerStep.Complete], run.Window.Shown);
        TrackerStep[] pressed = comesBack ? [TrackerStep.Complete, TrackerStep.Submit] : [];
        Assert.Equal(pressed, run.Pressed);
        Assert.Contains($"Bringing Pegasus's window back for complete: {(comesBack ? "done" : "not done")}.", run.Host.Log);
        if (comesBack) return;
        var ask = await run.Ask("completePegasus");
        Assert.Equal(("Report not sent yet", "Pegasus is running, but its window is hidden. Once it is open, wayPoint goes on by itself.", "Open Pegasus"),
            (ask.GetProperty("title").GetString(), ask.GetProperty("line").GetString(), ask.GetProperty("open").GetString()));
    }

    [Fact]
    public async Task Switched_off_right_before_it_the_window_stays_minimised()
    {
        await using var run = await HandledRun.Start();
        await run.Fly(() => run.StandCountdown);
        (run.Window.Hidden, run.Window.ComesBack) = (true, true);
        run.Window.Showing = () => run.Host.Setup("pegasus", new { on = false });
        await run.Run(30, null, s => s with { OnRunway = false });
        Assert.Contains("Bringing Pegasus's window back for complete: not done.", run.Host.Log);
        Assert.Empty(run.Window.Shown);
        Assert.Empty(run.Pressed);
    }

    [Fact]
    public async Task Without_the_second_switch_the_ask_says_press_submit()
    {
        await using var run = await HandledRun.Start(submit: false);
        await run.Fly(() => run.Pressed.Count == 1);
        await run.Run(30);
        Assert.Equal([TrackerStep.Complete], run.Pressed);
        var ask = await run.Ask("completePegasus");
        Assert.Equal(("Complete the flight in Pegasus", "wayPoint needs you: press Submit in Pegasus."),
            (ask.GetProperty("title").GetString(), ask.GetProperty("line").GetString()));
    }
}

/// <summary>A countdown needs a screen that somebody sees, and ends with Leave it to me.</summary>
public sealed class PegasusHandlingCountdownHostTests
{
    [Fact]
    public async Task A_countdown_needs_a_connected_unlocked_screen()
    {
        await using var run = await HandledRun.Start(page: false);
        await run.Fly(() => run.Lines.Contains(Unseen));
        await run.Run(30);
        Assert.Null(await run.Countdown());
        Assert.Empty(run.Window.Attempts);
        run.OpenAPage();
        // A held step is looked at every five seconds, a counting one every second.
        await run.Run(7);
        var view = (await run.Countdown())!.Value;
        Assert.Equal(("continue", 1), (view.GetProperty("step").GetString(), view.GetProperty("round").GetInt32()));
        Assert.InRange(view.GetProperty("secondsLeft").GetInt32(), 4, 10);
        run.CloseThePage();
        await run.Run(20);
        Assert.Null(await run.Countdown());
        Assert.Empty(run.Window.Attempts);
    }

    /// <summary>A page stays connected behind the lock: it shows nothing, so nobody could stop the press.</summary>
    [Fact]
    public async Task A_locked_screen_holds_the_countdown()
    {
        await using var run = await HandledRun.Start();
        // The flight is flown through the API, so the PIN is set only at the stand.
        await run.Fly(() => run.StandCountdown);
        Assert.Equal(WayPoint.Core.Lock.PinResult.Ok, (await run.Host.Lock.SetAsync("2580", null, null)).Result);
        run.Host.Lock.LockAll();
        await run.Run(30);
        Assert.Empty(run.Window.Attempts);
        Assert.Null(run.Host.Latest.Tracker);
        Assert.Equal(WayPoint.Core.Lock.PinResult.Ok, (await run.Host.Lock.UnlockAsync("2580")).Result);
        await run.Run(2);
        Assert.InRange(run.Host.Latest.Tracker!.SecondsLeft, 8, 10);
    }

    [Fact]
    public async Task Leave_it_to_me_stops_for_good_and_a_stale_round_is_refused()
    {
        await using var run = await HandledRun.Start();
        var flown = await run.Fly(() => run.StandCountdown);
        var (status, body) = await run.Host.Post($"/api/flights/{flown.Id}/pegasus/leave", new { round = 99 });
        Assert.Equal((HttpStatusCode.Conflict, "pegasus-over"), (status, body.Code()));
        Assert.Equal("That wait is over. Look in Pegasus.", body.GetProperty("error").GetProperty("message").GetString());
        Assert.NotNull(await run.Countdown());
        await run.Host.Ok($"/api/flights/{flown.Id}/pegasus/leave", new { round = CompleteRound });
        Assert.Null(await run.Countdown());
        await run.Run(30);
        Assert.Empty(run.Window.Attempts);
        Assert.Equal(PressComplete, (await run.Ask("completePegasus")).GetProperty("line").GetString());
    }

    /// <summary>Asked to close while its press is held: a program on its way out is not pressed.</summary>
    [Fact]
    public async Task Pegasus_on_its_way_out_is_not_pressed()
    {
        var tools = new Tooling();
        tools.Closer.Held = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var run = await HandledRun.Start(closing: tools.Parts);
        await run.Host.Setup("closing", new { on = true });
        await run.Host.PollClosing();
        run.Window.Gate = new();
        await run.Fly(() => run.Window.PressBegan.Task.IsCompleted);
        await ClosingHostTests.Gone(run.Host, tools);
        await ClosingHostTests.Countdown(run.Host, tools);
        // The close is asked for off the session's channel.
        for (var i = 0; i < 500; i++)
        {
            // The tools are asked side by side, so another one may come first.
            lock (tools.Closer.Asked) if (tools.Closer.Asked.Any(a => a.Tool == ProgramId.Pegasus)) break;
            await Task.Delay(10);
        }
        lock (tools.Closer.Asked) Assert.Contains(tools.Closer.Asked, a => a.Tool == ProgramId.Pegasus);
        run.Window.Gate.SetResult();
        await run.Finish();
        Assert.Empty(run.Pressed);
        tools.Closer.Held.SetResult();
    }
}

/// <summary>A press taken back or left to the pilot at the last moment.</summary>
public sealed class PegasusTakenBackHostTests
{
    [Theory]
    [InlineData("leave")]
    [InlineData("off")]
    [InlineData("done")]
    public Task Taken_back_between_record_and_press_presses_nothing(string how) => Between(how);

    internal static async Task Between(string how)
    {
        // The press is written down before it is made: with the file as the program opens it.
        await using var run = await HandledRun.Start(store: f => FlightStore.Open(f.Db));
        run.Window.Gate = new();
        var recorded = 0L;
        run.Window.Pressing = () =>
        {
            using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(run.Host.DataFolder, "waypoint.sqlite")};Pooling=False");
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "SELECT count(*) FROM events WHERE lower(kind) = 'pegasuspressed'";
            recorded = (long)command.ExecuteScalar()!;
        };
        var flown = await run.Fly(() => run.Window.PressBegan.Task.IsCompleted);
        // In the file before the press is made.
        Assert.Equal(run.Window.Prepared.Count + 1, recorded);
        switch (how)
        {
            case "leave": await run.Host.Ok($"/api/flights/{flown.Id}/pegasus/leave", new { round = CompleteRound }); break;
            case "off": await run.Host.Setup("pegasus", new { on = false }); break;
            case "done": await run.Host.Ok($"/api/flights/{flown.Id}/asks/completePegasus/done"); break;
            case "skip": await run.Host.Ok($"/api/flights/{flown.Id}/asks/completePegasus/skip"); break;
            case "brake": await run.Sample(s => s with { ParkingBrakeSet = false }); break;
            case "engine": await run.Sample(s => s with { EnginesRunning = [true, false] }); break;
            case "silent":
                run.Source.Hand.Advance(TimeSpan.FromSeconds(60));
                await run.Host.Command((_, _) => true);
                break;
            default: run.CloseThePage(); break;
        }
        // The take-back cancels the press's token. "unwatched" is the page closing: no sign is awaited for it, so a worker
        // round (every command queued before it has been handled) is the barrier before the gate opens.
        if (how != "unwatched") await run.Window.PressCancelled.Task.WaitAsync(Hung);
        else await run.Host.Command((_, _) => true);
        run.Window.Gate.SetResult();
        await run.Finish();
        await run.Host.Command((_, _) => true);
        Assert.Empty(run.Pressed);
        Assert.Equal([PressResult.NotPressed], run.Window.Results);
    }

    internal static async Task ReadPlan(HandledRun run)
    {
        await run.Host.Until(Calls.ReadIdle);
        var id = (await run.Flight()).GetProperty("id").GetString();
        await run.Host.Post($"/api/flights/{id}/plan/read", new { reason = "made" });
        await run.Host.Until(Calls.ReadIdle);
    }
}

/// <summary>A press taken back by the pilot's Skip, a closed page or the brake.</summary>
public sealed class PegasusTakenBackLaterHostTests
{
    [Theory]
    [InlineData("skip")]
    [InlineData("unwatched")]
    [InlineData("brake")]
    public Task Taken_back_between_record_and_press_presses_nothing(string how) => Between(how);
}

/// <summary>A press taken back by an engine or a silent sim, and what is said of one that was made.</summary>
public sealed class PegasusTakenBackLastHostTests
{
    [Theory]
    [InlineData("engine")]
    [InlineData("silent")]
    public Task Taken_back_between_record_and_press_presses_nothing(string how) => Between(how);

    [Theory]
    [InlineData(1, CompletePressed)]
    [InlineData(2, MayBeSent)]
    public async Task Leave_it_to_me_while_the_made_press_is_unanswered_says_what_was_done(int press, string line)
    {
        await using var run = await HandledRun.Start("send-fails");
        if (press == 1)
        {
            run.Window.Gate = new();
            run.Window.Answering = new();
        }
        var flown = await run.Fly(() => press == 1 ? run.Window.PressBegan.Task.IsCompleted : run.Pressed.Count == 1);
        if (press == 1) run.Window.Gate!.SetResult();
        else
        {
            await run.Run(3);
            run.Window.Answering = new();
            for (var i = 0; i < 40 && run.Pressed.Count < 2; i++)
            {
                await run.Sample(s => s);
                await Task.WhenAny(run.Host.PollPegasus(), Task.Delay(500));
            }
        }
        for (var i = 0; run.Pressed.Count < press && i < 500; i++) await Task.Delay(10);
        await run.Host.Ok($"/api/flights/{flown.Id}/pegasus/leave", new { round = press == 1 ? CompleteRound : SubmitRound });
        run.Window.Answering!.SetResult();
        for (var i = 0; i < 500 && (await run.Ask("completePegasus")).GetProperty("line").GetString() != line; i++) await Task.Delay(10);
        Assert.Equal(line, (await run.Ask("completePegasus")).GetProperty("line").GetString());
        Assert.Equal(press, run.Pressed.Count);
    }
}

/// <summary>What the log of Pegasus proves, and what takes the proof away.</summary>
public sealed class PegasusOnePressHostTests
{
    [Theory]
    [InlineData("poll", true)]
    [InlineData("turn", true)]
    [InlineData("poll", false)]
    public async Task The_tracking_line_closes_the_refresh_ask_whichever_loop_reads_it(string reader, bool on)
    {
        await using var run = await HandledRun.Start("tray", on: on);
        await run.Host.Dispatched(VamsysRunTests.Booking(), opens: true);
        await ReadPlan(run);
        await run.Host.Until(s => s.GetProperty("flight").Ask("refreshPegasus") != "none");
        // The first look at the log, before the line is written.
        await run.Host.PollLocal();
        await run.Turn();
        run.Source.Hand.Advance(TimeSpan.FromSeconds(101));
        if (reader == "poll") await run.Host.PollLocal(); else await run.Turn();
        await run.Host.Command((_, _) => true);
        var ask = await run.Ask("refreshPegasus");
        if (!on) Assert.NotEqual("seen", ask.GetProperty("state").GetString());
        else
            Assert.Equal(("seen", "Your booking shows in Pegasus"),
                (ask.GetProperty("state").GetString(), ask.GetProperty("fact").GetString()));
    }

    [Theory]
    [InlineData(TrackerSign.TrackingStarted)]
    [InlineData(TrackerSign.ReportSending)]
    public async Task A_later_line_or_the_setting_off_takes_the_proof_from_closing(TrackerSign later)
    {
        await using var run = await HandledRun.Start();
        await run.Fly(() => run.Pressed.Count == 2);
        await run.Run(15);
        Task<bool> Proven() => run.Host.Command((s, _) => s.TrackerReportProven);
        Assert.True(await Proven());
        await run.Host.Setup("pegasus", new { on = false });
        Assert.False(await Proven());
        await run.Host.Setup("pegasus", new { on = true });
        Assert.True(await Proven());
        await run.Arrive(later);
        Assert.False(await Proven());
    }

    [Fact]
    public async Task The_pilots_own_submit_proves_nothing()
    {
        await using var run = await HandledRun.Start(submit: false);
        await run.Fly(() => run.Pressed.Count == 1);
        await run.Run(15);
        await run.Arrive(TrackerSign.ReportSending);
        await run.Run(5);
        Assert.False(await run.Host.Command((s, _) => s.TrackerReportProven));
    }
}

/// <summary>The proof stays with its flight, and the switch turned off and on presses nothing twice.</summary>
public sealed class PegasusOnePressNextFlightHostTests
{
    [Fact]
    public async Task The_next_flight_does_not_have_the_last_ones_proof()
    {
        await using var run = await HandledRun.Start();
        var flown = await run.Fly(() => run.Pressed.Count == 2);
        await run.Run(15);
        var proven = await run.Host.Command((s, _) => s.TrackerLogNow()!);
        await run.Host.Ok($"/api/flights/{flown.Id}/done");
        await run.Host.Dispatched(VamsysRunTests.Booking(), opens: true);
        await ReadPlan(run);
        // The same counts as at the proof: only the flight differs.
        await run.Arrive([.. Enumerable.Repeat(TrackerSign.TrackingStarted, proven.Tracked),
            .. Enumerable.Repeat(TrackerSign.ReportSending, proven.Sent)]);
        var log = await run.Host.Command((s, _) => s.TrackerLogNow()!);
        Assert.Equal((proven.Tracked, proven.Sent), (log.Tracked, log.Sent));
        Assert.False(await run.Host.Command((s, _) => s.TrackerReportProven));
    }

    /// <summary>The engines start in the second after Submit: the log and the window are read on for the last flight, and only for it.</summary>
    [Fact]
    public async Task A_report_on_its_way_out_is_seen_sent_over_the_next_flight()
    {
        await using var run = await HandledRun.Start();
        await run.Fly(() => run.StandCountdown);
        var old = run.Host.Latest.Flight!.Id;
        Assert.False(await run.Host.Worker.UnderWayAsync());
        Assert.Contains("XAMPLE1 was not seen as sent", await run.Host.Worker.EndOpenAsync());
        await run.Run(60, () => run.Pressed.Count == 2);
        await run.Sample(s => s with { EnginesRunning = [true, true, null, null] });
        Assert.NotEqual(old, run.Host.Latest.Flight!.Id);
        Assert.True(await run.Host.Worker.UnderWayAsync());
        var next = run.Host.Latest.Flight.Id;
        await run.Run(30, () => run.Host.Latest.UnsentReportFlight is null);
        var (sent, own) = await run.Host.Command((s, now) => { s.Shutdown(now); return (s.Debrief(old, now).Debrief!.End!.Seen, s.Snapshot(now).Flight!); });
        Assert.Equal((Core.Session.ReportIs.Sent, Core.Session.SaidBy.TrackerLog), (sent.Report, sent.ReportBy));
        Assert.Equal((next, null), (own.Id, own.Report));
        Assert.Null(await run.Host.Worker.EndOpenAsync());
        Assert.Equal(2, run.Pressed.Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task The_setting_off_and_on_presses_nothing_twice(int presses)
    {
        await using var run = await HandledRun.Start(presses == 1 ? "send-fails" : "handled", submit: presses == 2);
        await run.Fly(() => run.Pressed.Count == presses);
        await run.Host.Setup("pegasus", new { on = false });
        await run.Run(5);
        await run.Host.Setup("pegasus", new { on = true });
        await run.Host.Setup("pegasus/submit", new { on = presses == 2 });
        await run.Run(40);
        Assert.Equal(presses, run.Window.Attempts.Count);
    }
}

/// <summary>After a restart, a close under way, a save that failed and a sim that went, nothing is pressed.</summary>
public sealed class PegasusOnePressRestartHostTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task A_restart_presses_nothing_twice_and_forgets_the_proof(int presses)
    {
        using var folder = new TempFolder();
        await using (var first = await HandledRun.Start(folder: folder))
        {
            await first.Fly(() => first.Pressed.Count == presses);
            await first.Run(presses == 2 ? 15 : 1);
        }
        await using var run = await HandledRun.Start(folder: folder);
        await run.Run(40);
        Assert.Empty(run.Window.Attempts);
        Assert.False(await run.Host.Command((s, _) => s.TrackerReportProven));
    }

    /// <summary>A close under way when the turn began is over by the time it looks: that turn does not count.</summary>
    [Fact]
    public async Task A_turn_that_began_while_Pegasus_was_closing_does_not_look()
    {
        var tools = new Tooling();
        tools.Closer.Held = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var run = await HandledRun.Start(page: false, closing: tools.Parts);
        await run.Host.Setup("closing", new { on = true });
        await run.Host.PollClosing();
        await run.Fly(() => run.Lines.Contains(Unseen));
        await ClosingHostTests.Gone(run.Host, tools);
        await ClosingHostTests.Countdown(run.Host, tools);
        for (var i = 0; i < 500; i++)
        {
            // The tools are asked side by side, so another one may come first.
            lock (tools.Closer.Asked) if (tools.Closer.Asked.Any(a => a.Tool == ProgramId.Pegasus)) break;
            await Task.Delay(10);
        }
        run.Log.Gate = new();
        run.Source.Hand.Advance(TimeSpan.FromSeconds(2));
        var looks = run.Window.Looks;
        var turn = run.Host.PollPegasus();
        Assert.True(await Task.Run(() => run.Log.Reading.Wait(Hung)));
        tools.Closer.Held.SetResult();
        await run.Host.ClosingAnswered();
        run.Log.Gate.Set();
        await turn;
        Assert.Equal(looks, run.Window.Looks);
    }

    [Fact]
    public async Task A_save_that_fails_presses_nothing_and_says_so()
    {
        SessionRestartTests.Breakable? store = null;
        FlightStore? inner = null;
        await using var run = await HandledRun.Start(store: f => store = new(inner = QuickStore.Open(f.Db)));
        await run.Fly(() => run.StandCountdown);
        store!.SaveFails = true;
        await run.Run(15);
        Assert.Empty(run.Window.Attempts);
        Assert.Equal(PressComplete, (await run.Ask("completePegasus")).GetProperty("line").GetString());
        Assert.Contains("Pegasus: the flight can't be saved", run.Host.Log);
        // The wrapper leaves the file open.
        await run.Host.StopWorker();
        inner!.Dispose();
    }

    [Fact]
    public async Task MSFS_gone_stops_the_countdown()
    {
        var tools = new Tooling();
        await using var run = await HandledRun.Start(closing: tools.Parts);
        await run.Host.Setup("closing", new { on = true });
        await run.Host.PollClosing();
        await run.Fly(() => run.StandCountdown);
        await ClosingHostTests.Gone(run.Host, tools);
        // No turn is made here: the countdown goes with MSFS, not with the next look at Pegasus.
        await run.Host.Until(s => !s.TryGetProperty("pegasus", out _));
        await run.Run(20);
        Assert.Empty(run.Window.Attempts);
        await ClosingHostTests.Countdown(run.Host, tools, 5);
        await run.Turn();
        Assert.Contains(run.Countdowns, c => c.Closing);
        Assert.DoesNotContain(run.Countdowns, c => c.Pegasus && c.Closing);
    }
}

/// <summary>A window that throws, hangs or shows what no longer holds.</summary>
public sealed class PegasusPagesHostTests
{
    [Fact]
    public async Task A_window_that_throws_cant_be_read()
    {
        await using var run = await HandledRun.Start();
        run.Window.Throws = true;
        const string line = "wayPoint needs you: refresh Pegasus so your booking shows.";
        await run.Fly(() => run.Lines.Contains(line));
        Assert.Equal(line, (await run.Ask("refreshPegasus")).GetProperty("line").GetString());
        // One line for a reason that stays.
        Assert.Single(run.Host.Log, l => l == "Pegasus: the window was not read");
    }

    [Fact]
    public async Task A_press_that_throws_is_followed_like_a_press()
    {
        await using var run = await HandledRun.Start();
        run.Window.PressThrows = true;
        await run.Fly(() => run.Lines.Contains(MayBeCompleted));
        Assert.Contains(MayBeCompleted, run.Lines);
        Assert.Contains("Pegasus: no summary after Complete Flight", run.Host.Log);
        Assert.Equal([TrackerStep.Complete], run.Window.Attempts);
        Assert.Contains(run.Host.Log, l => l == "Pressing in Pegasus failed: InvalidOperationException");
    }

    [Fact]
    public async Task A_press_that_never_answers_does_not_hold_the_session_or_the_exit()
    {
        await using var run = await HandledRun.Start();
        run.Window.PressHangs = true;
        // Nothing lets the turn go on: the driver must not wait for it.
        run.Window.Gate = new();
        await run.Fly(() => run.Window.PressBegan.Task.IsCompleted);
        await run.Host.Command((_, _) => true).WaitAsync(TimeSpan.FromSeconds(10));
        await run.Host.StopWorker().WaitAsync(TimeSpan.FromSeconds(10));
        await run.Finish().WaitAsync(TimeSpan.FromSeconds(10));
    }

    /// <summary>
    /// The picked plan is replaced by one with another callsign. A real replace needs a corrected plan or a plan taken
    /// by hand, which these pages do not offer here, so the held plan's pick is set directly.
    /// </summary>
    private static async Task ReplacePlan(HandledRun run)
    {
        const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var callsign = await run.Host.Command((s, _) =>
        {
            var plan = typeof(WayPoint.Core.Session.FlightSession).GetField("_plan", Any)!.GetValue(s)!;
            var field = plan.GetType().GetField("_picked", Any)!;
            var picked = (WayPoint.Core.Plans.PlanSummary)field.GetValue(plan)!;
            field.SetValue(plan, picked with { Callsign = picked.Callsign == "XEXZ" ? "XEXY" : "XEXZ" });
            return s.TrackedFlight()?.Callsign;
        });
        Assert.StartsWith("XEX", callsign);
    }

    [Fact]
    public async Task A_look_taken_before_the_picked_plan_changed_presses_nothing()
    {
        await using var run = await HandledRun.Start();
        // After Continue, every look is held and the pick changed under it. One of those turns would press Refresh on
        // its look if the pick were not compared again.
        await run.Fly(() => run.Window.Prepared.Count >= 1);
        var before = run.Window.Prepared.Count;
        for (var i = 0; i < 60; i++)
        {
            run.Window.HoldNextLook();
            await run.Turn();
            if (run.Window.LookBegan.Task.IsCompleted)
            {
                await ReplacePlan(run);
                run.Window.LookGate!.SetResult();
                await run.Finish().WaitAsync(Hung);
            }
            run.Source.Hand.Advance(TimeSpan.FromSeconds(1));
        }
        Assert.Equal(before, run.Window.Prepared.Count);
    }

    [Fact]
    public async Task A_press_decided_before_the_picked_plan_changed_is_given_up()
    {
        await using var run = await HandledRun.Start();
        run.Window.PrepareGate = new();
        await run.Fly(() => run.Window.PrepareBegan.Task.IsCompleted);
        await ReplacePlan(run);
        run.Window.PrepareGate.SetResult();
        await run.Finish().WaitAsync(Hung);
        Assert.Empty(run.Script.Presses);
    }

    /// <summary>
    /// The plan the press was matched against can't be read any more: whose flight it is, is not known. The program reads a kept
    /// plan only when it takes a flight up, so that is done here by hand, with a planner that does not answer.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_press_decided_before_the_kept_plan_became_unreadable_is_taken_back(bool atTheStand)
    {
        const System.Reflection.BindingFlags Own = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        await using var run = await HandledRun.Start();
        if (atTheStand) run.Window.Gate = new();
        else run.Window.PrepareGate = new();
        await run.Fly(() => (atTheStand ? run.Window.PressBegan : run.Window.PrepareBegan).Task.IsCompleted);
        var before = run.Script.Presses.Count;
        await run.Host.Command((s, _) =>
        {
            object Of(object from, string field) => from.GetType().GetField(field, Own)!.GetValue(from)!;
            var plans = Of(s, "_keptPlans");
            ((System.Collections.IList)Of(plans, "_held")).Clear();
            // Kept by planner: this flight's own failed just now.
            var planners = (WayPoint.Core.Plans.PluginPlans)Assert.Single(plans.GetType().GetFields(Own), f => f.FieldType == typeof(WayPoint.Core.Plans.PluginPlans)).GetValue(plans)!;
            var planner = Registries.Ways.Of(((StoredFlight)Of(s, "_flight")).Start).Planner;
            ((Dictionary<WayPoint.Core.Plans.PluginPlans, long>)Of(plans, "_failedAt"))[planners.By(planner)] = run.Source.Hand.GetTimestamp();
            Assert.True(((WayPoint.Core.Plans.KeptPlans)plans).RestingFor(planner));
            Assert.NotNull(s.TrackedFlight());
            s.GetType().GetMethod("RestorePlan", Own)!.Invoke(s, [Of(s, "_flight")]);
            Assert.Null(s.TrackedFlight());
            return true;
        });
        (atTheStand ? run.Window.Gate : run.Window.PrepareGate)!.SetResult();
        await run.Finish().WaitAsync(Hung);
        for (var i = 0; i < 30; i++)
        {
            run.Source.Hand.Advance(TimeSpan.FromSeconds(1));
            await run.Turn();
        }
        Assert.Equal(before, run.Script.Presses.Count);
    }

    [Fact]
    public async Task A_window_that_never_answers_does_not_hold_the_session_or_the_exit()
    {
        await using var run = await HandledRun.Start();
        run.Window.Hangs = true;
        await run.Host.Dispatched(VamsysRunTests.Booking(), opens: true);
        await run.Host.Until(Calls.ReadIdle);
        await run.Host.Ok($"/api/flights/{(await run.Flight()).GetProperty("id").GetString()}/plan/read", new { reason = "made" });
        await run.Host.Until(s => s.GetProperty("flight").Ask("refreshPegasus") != "none");
        var turn = run.Host.PollPegasus();
        for (var i = 0; run.Window.Looks == 0 && i < 500; i++) await Task.Delay(10);
        Assert.True(run.Window.Looks > 0);
        await run.Host.StopWorker().WaitAsync(TimeSpan.FromSeconds(10));
        await turn.WaitAsync(TimeSpan.FromSeconds(10));
    }
}

/// <summary>The pages one after another, from the notice to the report.</summary>
public sealed class PegasusPagesStepsHostTests
{
    /// <summary>"beta" shows its notice with more buttons, and loading pages between the known ones.</summary>
    [Theory]
    [InlineData("handled")]
    [InlineData("beta")]
    public async Task Handled_presses_continue_refresh_next_start_then_complete_and_submit(string script)
    {
        await using var run = await HandledRun.Start(script);
        await run.FlyTo(() => run.Window.Prepared.Count == 4, out var seconds);
        Assert.Equal([TrackerStep.Continue, TrackerStep.Refresh, TrackerStep.Next, TrackerStep.Start], run.Window.Prepared);
        // Before the replay's Pushback line.
        Assert.True(seconds() < 150, $"the presses came at {seconds()} s");
        Assert.Contains(run.Host.Log, l => l == "Pressing next in Pegasus.");
        Assert.Contains(run.Host.Log, l => l == "Pressing start in Pegasus.");
        Assert.Equal(4, run.Script.Presses.Count);
        var whys = run.Host.Log.Where(l => l.StartsWith("Pegasus: ", StringComparison.Ordinal)).ToList();
        if (script == "beta") Assert.Contains("Pegasus: page not known", whys);
        Assert.All(whys.Zip(whys.Skip(1)), two => Assert.NotEqual(two.First, two.Second));
    }

    [Fact]
    public async Task A_pilot_who_pressed_continue_and_refresh_himself_is_followed()
    {
        await using var run = await HandledRun.Start("pilot-first");
        await run.Fly(() => run.Window.Prepared.Contains(TrackerStep.Start));
        Assert.Equal([TrackerStep.Next, TrackerStep.Start], run.Window.Prepared);
    }

    [Fact]
    public async Task The_look_and_the_press_get_the_same_expected_flight()
    {
        await using var run = await HandledRun.Start();
        await run.Fly(() => run.Window.Prepared.Count >= 1);
        Assert.NotEmpty(run.Window.Flights);
        var flights = run.Window.Flights.Where(f => f is not null).ToList();
        Assert.NotEmpty(flights);
        Assert.Single(flights.Distinct());
        Assert.Equal(("XEXA", "XEXB"), (flights[0]!.From, flights[0]!.To));
    }

    [Fact]
    public async Task Every_press_needs_a_seen_screen()
    {
        await using var run = await HandledRun.Start(page: false);
        await run.Fly(() => run.Lines.Contains(Unseen));
        await run.Run(40);
        Assert.Empty(run.Window.Prepared);
        Assert.Empty(run.Script.Presses);
    }

    [Fact]
    public async Task An_extra_page_after_the_notice_is_passed_with_its_one_button()
    {
        await using var run = await HandledRun.Start("extra-page");
        await run.Fly(() => run.Window.Prepared.Contains(TrackerStep.Start));
        // The extra page opened the booking: no refresh is needed.
        Assert.Equal([TrackerStep.Continue, TrackerStep.Forward, TrackerStep.Next, TrackerStep.Start], run.Window.Prepared);
        Assert.Contains(run.Host.Log, l => l == "Pressing forward in Pegasus.");
    }

    [Theory]
    [InlineData("extra-page-other")]
    [InlineData("extra-page-cancel")]
    public async Task An_extra_page_that_names_another_flight_or_holds_more_buttons_is_never_pressed(string script)
    {
        await using var run = await HandledRun.Start(script);
        await run.Fly(() => run.Window.Prepared.Count > 0);
        await run.Run(60);
        Assert.Equal([TrackerStep.Continue], run.Window.Prepared);
        Assert.Equal([TrackerStep.Continue], run.Script.Presses);
    }

    [Fact]
    public async Task The_flight_view_at_its_end_is_completed_and_the_report_sent()
    {
        await using var run = await HandledRun.Start("flight-end");
        await run.Fly(() => run.Pressed.Count == 2);
        Assert.Equal([TrackerStep.Complete, TrackerStep.Submit], run.Pressed);
    }

    [Fact]
    public async Task The_flight_view_at_its_end_with_another_flights_line_is_not_pressed()
    {
        await using var run = await HandledRun.Start("flight-end-other");
        const string line = "Pegasus has another flight loaded, not this one. wayPoint presses nothing there.";
        await run.Fly(() => run.Lines.Contains(line));
        await run.Run(70);
        Assert.Empty(run.Pressed);
    }

    [Fact]
    public async Task After_a_restart_Send_it_presses_nothing_while_Pegasus_has_another_booking_open()
    {
        using var folder = new TempFolder();
        string id;
        await using (var before = await HandledRun.Start("flight-end", folder: folder))
        {
            // The page is closed before the stand: nobody could stop a press, so none is made.
            var closed = false;
            Func<double> seconds = () => 0;
            var flown = await before.FlyTo(() =>
            {
                if (!closed && seconds() > 2700) { closed = true; before.CloseThePage(); }
                return before.Host.Latest.Flight?.Report is not null;
            }, out seconds);
            Assert.NotNull(before.Host.Latest.Flight?.Report);
            id = flown.Id;
            Assert.Empty(before.Pressed);
        }
        await using var run = await HandledRun.Start("flight-end-other", folder: folder);
        run.Source.Hand.Advance(TimeSpan.FromSeconds(3000));
        await run.Run(5);
        await run.Arrive(TrackerSign.Completed);
        await run.Run(20);
        Assert.Equal(FlightMatch.Differs, run.Window.LastLook!.Line);
        var report = (await run.Flight()).GetProperty("report");
        Assert.Equal((false, true, true), (report.GetProperty("canSend").GetBoolean(), report.GetProperty("mayBeSent").GetBoolean(), report.GetProperty("afterRestart").GetBoolean()));
        Assert.Equal("report-yours", await Code(run.Host, $"/api/flights/{id}/report/send"));
        await run.Run(70);
        Assert.Empty(run.Script.Presses);

        // Done asks; finished without it, no reminder is left.
        Assert.Equal("report-open", await Code(run.Host, $"/api/flights/{id}/done"));
        using (var no = await run.Host.Http.PostAsync($"/api/flights/{id}/done", System.Net.Http.Json.JsonContent.Create(new { without = false })))
            Assert.Equal(HttpStatusCode.Conflict, no.StatusCode);
        Assert.False((await run.Flight()).GetProperty("closed").GetBoolean());
        var fly = await run.Host.Ok($"/api/flights/{id}/done", new { without = true });
        Assert.True(fly.GetProperty("flight").GetProperty("closed").GetBoolean());
        Assert.False(fly.TryGetProperty("unsentReport", out _));
        Assert.Empty(run.Script.Presses);
    }

    private static async Task<string?> Code(Host host, string path)
    {
        using var answer = await host.Http.PostAsync(path, null);
        Assert.Equal(HttpStatusCode.Conflict, answer.StatusCode);
        return JsonDocument.Parse(await answer.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetProperty("code").GetString();
    }

    [Fact]
    public async Task The_shape_is_logged_with_the_reason_once_and_holds_nothing_of_the_flight()
    {
        await using var run = await HandledRun.Start("other-booking");
        await run.Fly(() => run.Window.Prepared.Count > 0);
        await run.Run(40);
        var flight = run.Window.Flights.First(f => f is not null)!;
        var shapes = run.Host.Log.Where(l => l.StartsWith(LookWords.Line("Pegasus"), StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(shapes);
        Assert.All(shapes, l => Assert.True(LookWords.Are(l[LookWords.Line("Pegasus").Length..]), l));
        foreach (var needle in new[] { flight.Callsign!, flight.From!, flight.To! }) Assert.DoesNotContain(run.Host.Log, l => l.Contains("Pegasus", StringComparison.Ordinal) && l.Contains(needle, StringComparison.Ordinal));
        // 40 looks of the same page: its shape is written once.
        Assert.Equal(shapes.Count, shapes.Distinct().Count());
        Assert.Contains(shapes, l => l.Contains("line=differs", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Other_booking_stops_after_refresh_with_differs_and_presses_nothing_while_it_shows()
    {
        await using var run = await HandledRun.Start("other-booking");
        const string line = "Pegasus has another flight loaded, not this one. wayPoint presses nothing there. Load this flight in Pegasus: wayPoint goes on by itself.";
        await run.Fly(() => run.Lines.Contains(line));
        await run.Run(40);
        Assert.Equal([TrackerStep.Refresh], run.Window.Prepared);
        var ask = await run.Ask("refreshPegasus");
        Assert.Equal(line, ask.GetProperty("line").GetString());
        Assert.NotEqual("seen", ask.GetProperty("state").GetString());
    }

    [Fact]
    public async Task No_sim_is_waited_for_and_start_is_not_pressed()
    {
        await using var run = await HandledRun.Start("no-sim");
        const string line = "Waiting for Pegasus to find the sim. Then wayPoint starts the flight in Pegasus.";
        await run.Fly(() => run.Lines.Contains(line));
        Assert.Contains("Pegasus: Pegasus hasn't found the sim", run.Host.Log);
        Assert.Equal([TrackerStep.Continue, TrackerStep.Refresh, TrackerStep.Next], run.Window.Prepared);
        Assert.DoesNotContain(TrackerStep.Start, run.Script.Presses);
    }

    [Fact]
    public async Task A_booking_listed_already_is_opened_by_one_refresh()
    {
        await using var run = await HandledRun.Start("listed");
        await run.Fly(() => run.Window.Prepared.Contains(TrackerStep.Start));
        Assert.Equal([TrackerStep.Refresh, TrackerStep.Next, TrackerStep.Start], run.Window.Prepared);
    }

    [Fact]
    public async Task No_flight_view_stops_refresh_after_20_s()
    {
        await using var run = await HandledRun.Start("no-flight-view");
        const string line = "wayPoint needs you: press refresh in Pegasus.";
        await run.Fly(() => run.Lines.Contains(line));
        Assert.Equal([TrackerStep.Refresh], run.Window.Prepared);
        Assert.NotEqual("seen", (await run.Ask("refreshPegasus")).GetProperty("state").GetString());
    }
}
