using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Plugins;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>
/// What a command takes back is ended before its caller is answered. The worker's loop is held right after the answer, so
/// anything it would do only later has not happened when the press or the start goes on.
/// </summary>
public sealed class TakenBackBeforeAnswerTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    /// <summary>Holds the worker's loop once a chosen command has answered: in the backups' turn, or where a failure is logged.</summary>
    internal sealed class HeldLoop : IBackupJobs
    {
        private readonly ManualResetEventSlim _go = new();
        private readonly TaskCompletionSource _held = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile Task? _answer;

        public void Completed(string flight) { }
        public void Newest(string flight, DateTimeOffset endedAt) { }
        public void Turn(bool mayCopy, bool damaged, string? beside) => Look();
        public void Logged(string line)
        {
            if (line.StartsWith("Session error", StringComparison.Ordinal)) Look();
        }
        public void Release() => _go.Set();

        private void Look()
        {
            if (_answer is not { IsCompleted: true }) return;
            _held.TrySetResult();
            _go.Wait(Limit);
        }

        /// <summary>Sends the command while the loop is busy, so it is known before the loop comes to it. Back once it has answered and the loop is held.</summary>
        public async Task Answered(Host host, Func<Task> send)
        {
            host.Worker.Backups = this;
            using var sent = new ManualResetEventSlim();
            var busy = host.Command((_, _) => sent.Wait(Limit));
            var answer = _answer = send();
            sent.Set();
            await busy;
            await Task.WhenAny(answer).WaitAsync(Limit);
            await _held.Task.WaitAsync(Limit);
        }
    }

    /// <summary>The scripted Pegasus; a press waits at the gate before it is made.</summary>
    private sealed class HeldPress(ITrackerWindow inner) : ITrackerWindow
    {
        public Func<string, bool> Allowed { get => inner.Allowed; set => inner.Allowed = value; }
        public TaskCompletionSource<CancellationToken> Began { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<PressResult> Over { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        /// <summary>The only press that waits; null for the first of all.</summary>
        public TrackerStep? Only { get; set; }
        /// <summary>Taking the press back fails.</summary>
        public bool CancelThrows { get; set; }

        public Task<TrackerLook> LookAsync(FlightRoles? chosen, TrackedFlight? flight, CancellationToken ct) => inner.LookAsync(chosen, flight, ct);

        public async Task<PressAnswer> PressAsync(
            TrackerStep step, TrackerLook seen, FlightRoles? chosen, TrackedFlight? flight, Func<bool> goesOut, CancellationToken ct)
        {
            if (Only is { } only && step != only) return await inner.PressAsync(step, seen, chosen, flight, goesOut, ct);
            if (CancelThrows) ct.Register(() => throw new InvalidOperationException("the take-back failed"));
            Began.TrySetResult(ct);
            await Gate.Task;
            var answer = await inner.PressAsync(step, seen, chosen, flight, goesOut, ct);
            Over.TrySetResult(answer.Result);
            return answer;
        }
    }

    /// <summary>A flight with a press in Pegasus that is decided and not made yet: the first one, in Prepare, or Submit on stand.</summary>
    private sealed class PressOut : IAsyncDisposable
    {
        public PumpedSource Source { get; } = VamsysRunTests.AtTheStart();
        public HeldLoop Loop { get; } = new();
        public ScriptedTracker Script { get; }
        public HeldPress Window { get; }
        public Host Host { get; private set; } = null!;
        public string Id { get; private set; } = "";
        public CancellationToken Token { get; private set; }
        private Task _turn = Task.CompletedTask;

        private PressOut()
        {
            var path = Path.Combine(Path.GetDirectoryName(ExamplePath)!, "pegasus", "handled.jsonl");
            Script = new(path, () => Source.Hand.GetUtcNow() - Example().StartUtc, Source.Hand);
            Window = new(Script);
        }

        public static async Task<PressOut> Start(bool cancelThrows = false, bool submit = false)
        {
            var run = new PressOut();
            run.Window.CancelThrows = cancelThrows;
            if (submit) run.Window.Only = TrackerStep.Submit;
            run.Host = await Host.Start(run.Source, pegasus: run.Script, tee: run.Loop.Logged, watch: new FixedProgramWatch(),
                handling: new(run.Window, run.Source.Hand));
            await VamsysRunTests.SetUp(run.Host);
            await run.Host.Setup("pegasus", new { on = true });
            if (submit) await run.Host.Setup("pegasus/submit", new { on = true });
            run.Host.Page();
            var began = run.Window.Began.Task;
            var flown = await VamsysRunTests.Fly(run.Host, run.Source, "vamsysVatsim", (_, seconds) => began.IsCompleted || seconds > 3000, cruiseStep: HandledRun.CruiseStep, each: async () =>
            {
                if (began.IsCompleted) return;
                run._turn = run.Host.PollPegasus();
                await Task.WhenAny(run._turn, began);
            });
            (run.Id, run.Token) = (flown.Id, await began.WaitAsync(Limit));
            Assert.False(run.Token.IsCancellationRequested);
            return run;
        }

        /// <summary>The window goes on with the press, and says what came of it.</summary>
        public Task<PressResult> GoOn()
        {
            Window.Gate.TrySetResult();
            return Window.Over.Task.WaitAsync(Limit);
        }

        public async ValueTask DisposeAsync()
        {
            Loop.Release();
            Window.Gate.TrySetResult();
            // A worker whose loop has ended is never done stopping: the test then fails instead of standing still.
            await Host.DisposeAsync().AsTask().WaitAsync(Limit);
        }
    }

    /// <summary>No page here can change the picked plan, so it is set directly.</summary>
    private static bool ReplacePlan(FlightSession session)
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic;
        var plan = typeof(FlightSession).GetField("_plan", Any)!.GetValue(session)!;
        var field = plan.GetType().GetField("_picked", Any)!;
        field.SetValue(plan, (WayPoint.Core.Plans.PlanSummary)field.GetValue(plan)! with { Callsign = "XEXZ" });
        return session.TrackedFlight()?.Callsign == "XEXZ";
    }

    /// <summary>Risk 1: no press in Pegasus after the answer that took it back. "fails" changes the plan and then throws.</summary>
    [Theory]
    [InlineData("plan")]
    [InlineData("leave")]
    [InlineData("cancel")]
    [InlineData("fails")]
    public async Task A_press_is_taken_back_before_the_command_answers(string how)
    {
        await using var run = await PressOut.Start();
        var worker = run.Host.Worker;
        Task? answer = null;
        await run.Loop.Answered(run.Host, () => answer = how switch
        {
            "plan" => run.Host.Command((s, _) => ReplacePlan(s)),
            "leave" => worker.LeaveTrackerAsync(run.Id, 1),
            "cancel" => worker.CancelAsync(run.Id),
            _ => run.Host.Command<bool>((s, _) => ReplacePlan(s) ? throw new InvalidOperationException("after the change") : false),
        });
        // Judged with the loop still held: what the pilot was told holds already.
        Assert.Equal(PressResult.NotPressed, await run.GoOn());
        Assert.Empty(run.Script.Presses);
        Assert.True(run.Token.IsCancellationRequested);
        switch (answer)
        {
            case Task<bool> when how == "fails": Assert.Equal("after the change", (await Assert.ThrowsAsync<InvalidOperationException>(() => answer)).Message); break;
            case Task<bool> changed: Assert.True(await changed); break;
            case Task<(CommandResult Result, Snapshot Snapshot)> said: Assert.Equal(CommandResult.Ok, (await said).Result); break;
            default: Assert.Fail("no command was sent"); break;
        }
    }

    /// <summary>Risk 1, for a setting: it is saved off the worker's channel, so its answer waits for the channel.</summary>
    [Theory]
    [InlineData("pegasus")]
    [InlineData("tools")]
    [InlineData("pegasus/submit")]
    public async Task A_press_is_taken_back_before_the_setting_that_ends_it_answers(string step)
    {
        await using var run = await PressOut.Start(submit: step == "pegasus/submit");
        var before = run.Script.Presses.ToList();
        var version = (await run.Host.Http.GetFromJsonAsync<JsonElement>("/api/setup")).GetProperty("version").GetString();
        using var go = new ManualResetEventSlim();
        var busy = run.Host.Command((_, _) => go.Wait(Limit));
        var saved = run.Host.Ok($"/api/setup/{step}", step == "tools" ? new { ticked = new[] { "msfs2024", "vpilot" }, version } : new { on = false, version });
        try
        {
            // An answer now would be one before the worker knows of the change.
            if (await Task.WhenAny(saved, Task.Delay(TimeSpan.FromSeconds(2))) != saved) go.Set();
            await saved;
            Assert.Equal(PressResult.NotPressed, await run.GoOn());
            Assert.Equal(before, run.Script.Presses);
        }
        // Also when a check fails, or the worker could not stop and that would be the failure told.
        finally { go.Set(); }
        await busy;
    }

    /// <summary>Risk 2: a command about something else leaves the press alone, also with the look before the answer.</summary>
    [Fact]
    public async Task A_press_still_wanted_is_made()
    {
        await using var run = await PressOut.Start();
        await run.Loop.Answered(run.Host, () => run.Host.Worker.LeaveTrackerAsync(run.Id, 99));
        Assert.False(run.Token.IsCancellationRequested);
        Assert.Equal(PressResult.Pressed, await run.GoOn());
        Assert.Single(run.Script.Presses);
    }

    /// <summary>Risks 1 and 2 for a program wayPoint starts: a cancelled flight starts nothing more, another command changes nothing.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_start_is_ended_before_the_answer_only_when_the_flight_is_cancelled(bool cancel)
    {
        var (watch, starter, clock, loop) = (new SteppedWatch(), new NotingStarter(), new ManualClock(), new HeldLoop());
        await using var host = await Host.Start(new QuietSource(), starting: new(watch, starter, clock));
        await host.Setup("tools", new { ticked = new[] { "msfs2024", "activeSky" } });
        var id = (await host.Ok("/api/flights", new { scenario = "justFly", from = "XEXA" })).GetProperty("flight").GetProperty("id").GetString()!;
        using var looking = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var looks = 0;
        // The first look is the run's, the second the attempt's own, right before it starts the program.
        watch.Before = _ => { if (Interlocked.Increment(ref looks) == 2) { looking.Set(); release.Wait(Limit); } };
        clock.Advance(TimeSpan.FromSeconds(1));
        await host.PollStarting();
        Assert.True(looking.Wait(Limit));
        try
        {
            await loop.Answered(host, () => cancel ? host.Cancel(id) : host.Command((_, _) => true));
            release.Set();
            await host.Worker.StartsAnswered().WaitAsync(Limit);
            Assert.Equal(cancel ? [] : [ProgramId.ActiveSky], starter.Asked);
        }
        finally
        {
            release.Set();
            loop.Release();
        }
    }

    /// <summary>Risk 3: the take-back itself fails. The caller is told, and the next one is served.</summary>
    [Fact]
    public async Task A_take_back_that_fails_reaches_the_caller_and_the_next_command_answers()
    {
        await using var run = await PressOut.Start(cancelThrows: true);
        await Assert.ThrowsAsync<AggregateException>(() => run.Host.Command((s, _) => ReplacePlan(s)).WaitAsync(Limit));
        Assert.True(await run.Host.Command((_, _) => true).WaitAsync(Limit));
        Assert.Equal(PressResult.NotPressed, await run.GoOn());
    }

    /// <summary>Risk 3: the same in work nobody waits for, here the sim going. It must not end the worker's loop.</summary>
    [Fact]
    public async Task A_take_back_that_fails_after_a_signal_leaves_the_worker_answering()
    {
        await using var run = await PressOut.Start(cancelThrows: true);
        (await run.Source.Sink).TryWrite(new SimClosed(run.Source.Hand.GetUtcNow()));
        for (var i = 0; i < 2000 && !run.Token.IsCancellationRequested; i++) await Task.Delay(10);
        Assert.True(run.Token.IsCancellationRequested);
        Assert.True(await run.Host.Command((_, _) => true).WaitAsync(Limit));
    }
}
