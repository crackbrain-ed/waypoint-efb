using System.Diagnostics;
using System.Net;
using WayPoint.App;
using WayPoint.Core.Apps;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>Several wayPoints on one PC. Every mark here has a name of its own, never the one of a real wayPoint.</summary>
public sealed class OneHandTests
{
    private static readonly object JustFly = new { scenario = "justFly", from = "XEXA" };
    private readonly string _name = $"wayPoint-test-{Guid.NewGuid():N}";
    private readonly ManualClock _clock = new();

    private HandParts Hand() => new(new HandMark(_name), _clock);

    /// <summary>What the pages have after all that was asked before.</summary>
    private static async Task<string?> Says(Host host)
    {
        await host.State();
        return host.Latest.Hand;
    }

    private static async Task Refused(Host host, string path, object? body, string code)
    {
        var (status, answer) = await host.Post(path, body ?? new { });
        Assert.Equal((path, HttpStatusCode.Conflict, code), (path, status, answer.Code()));
    }

    [Fact]
    public async Task The_mark_goes_with_the_process_that_held_it()
    {
        using var mark = new HandMark(_name);
        using var other = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "WayPoint.WindowRounds.exe"))
            { ArgumentList = { "hand", _name }, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        try
        {
            Assert.Equal("held", await other.StandardOutput.ReadLineAsync().WaitAsync(Hung));
            Assert.Equal((false, false), (mark.Free, mark.Take()));
        }
        finally
        {
            other.Kill();
            await other.WaitForExitAsync().WaitAsync(Hung);
        }
        // Windows drops what a process had open just after its end is told.
        Assert.True(SpinWait.SpinUntil(() => mark.Free, Hung));
        Assert.True(mark.Take());
    }

    [Fact]
    public async Task Taking_over_is_refused_during_a_press_in_the_tracker_and_until_it_shows()
    {
        await using var run = await HandledRun.Start(hand: Hand());
        await using var other = await Host.Start(new QuietSource(), hand: Hand());
        run.Window.Gate = new();
        await run.Fly(() => run.Window.PressBegan.Task.IsCompleted);
        await Refused(other, "/api/hand", null, "hand-busy");
        Assert.Equal((null, "other"), (await Says(run.Host), await Says(other)));
        run.Window.Gate.SetResult();
        await run.Finish().WaitAsync(Hung);
        Assert.Single(run.Pressed);
        // Answered, and the page is still the one it was pressed on.
        await Refused(other, "/api/hand", null, "hand-busy");
        run.Window.Gate = null;
        await run.Run(60, () => run.Pressed.Count == 2);
        await Refused(other, "/api/hand", null, "hand-busy");
        await run.Run(10);
        await other.Ok("/api/hand");
        Assert.Equal((true, true), (await run.Host.Command((s, _) => s.HandCameAt is null), await other.Command((s, _) => s.HandCameAt is not null)));
        await run.Run(40);
        Assert.Equal(2, run.Pressed.Count);
    }

    [Fact]
    public async Task A_look_at_the_tracker_from_before_the_hand_was_given_leads_to_nothing_and_none_follows()
    {
        await using var run = await HandledRun.Start(page: false, hand: Hand());
        await using var other = await Host.Start(new QuietSource(), hand: Hand());
        await run.Fly(() => run.Lines.Contains(PegasusHandlingHostTests.Unseen));
        run.OpenAPage();
        run.Window.HoldNextLook();
        await run.Run(10, () => run.Window.LookBegan.Task.IsCompleted);
        await other.Ok("/api/hand");
        run.Window.LookGate!.SetResult();
        run.Window.LookGate = null;
        await run.Finish().WaitAsync(Hung);
        await run.Host.State();
        var (step, looks) = (run.Host.Latest.Tracker?.Step, run.Window.Looks);
        await run.Run(10);
        Assert.Equal((null, 0, 0), (step, run.Window.Looks - looks, run.Window.Prepared.Count));
    }

    [Fact]
    public async Task Taking_over_is_refused_while_the_tracker_is_being_opened()
    {
        await using var run = await HandledRun.Start(page: false, hand: Hand());
        await using var other = await Host.Start(new QuietSource(), hand: Hand());
        await run.Fly(() => run.Host.Latest.Flight is not null);
        run.Host.Front.Meanwhile = () => Refused(other, "/api/hand", null, "hand-busy");
        await run.Host.Ok($"/api/flights/{run.Host.Latest.Flight!.Id}/pegasus/open");
        run.Host.Front.Meanwhile = () => Task.CompletedTask;
        await other.Ok("/api/hand");
        await Refused(run.Host, $"/api/flights/{run.Host.Latest.Flight!.Id}/pegasus/open", null, "other-has-hand");
    }

    [Fact]
    public async Task An_emergency_stays_with_the_hand_and_is_taken_nowhere_else()
    {
        await using var run = await HandledRun.Start(page: false, hand: Hand());
        await using var other = await Host.Start(new QuietSource(), hand: Hand());
        await run.Fly(() => run.Host.Latest.Stage.Id == WayPoint.Core.Stages.FlightStage.Climb);
        var path = $"/api/flights/{run.Host.Latest.Flight!.Id}/emergency";
        await run.Host.Ok($"{path}/on");
        await Refused(other, "/api/hand", null, "hand-busy");
        await run.Host.Ok($"{path}/off");
        await other.Ok("/api/hand");
        await Refused(run.Host, $"{path}/on", null, "other-has-hand");
    }

    [Theory]
    [InlineData("due")]
    [InlineData("working")]
    [InlineData("signedOut")]
    public async Task Taking_over_is_refused_while_a_window_works_and_after_it_nothing_is_filed(string at)
    {
        await using var run = await FilingWindowHostTests.Run.Start(hand: Hand());
        await using var other = await Host.Start(new QuietSource(), hand: Hand());
        await run.Planned();
        if (at == "due")
        {
            await other.Ok("/api/hand");
            await run.Feed();
            await run.Quiet();
            Assert.Empty(run.Pages.Windows);
            return;
        }
        // The form is not whole yet, so the window works and does not press.
        run.Pages.Shown["route"] = null;
        await run.Feed();
        await run.Until(() => run.Pages.Windows.Count == 1);
        if (at == "working")
        {
            await Refused(other, "/api/hand", null, "hand-busy");
            return;
        }
        run.Pages.Window.SignIn = true;
        await run.Ask(a => a.TryGetProperty("window", out var window) && window.GetString() == "waiting");
        await other.Ok("/api/hand");
        run.Pages.Window.SignIn = false;
        run.Pages.Window.Shown.Clear();
        run.Pages.Window.Load(run.Pages.Window.Address);
        await run.Quiet();
        Assert.Equal((0, false), (run.Clicks, run.Pages.Window.Closed));
    }

    /// <summary>A wayPoint that dispatched a flight, ended and is back asks for the hand.</summary>
    [Theory]
    [InlineData("idle", true)]
    [InlineData("dispatched", false)]
    [InlineData("pressedFor", false)]
    public async Task The_hand_goes_back_unless_the_holder_dispatched_or_the_pilot_pressed_for_it(string holder, bool given)
    {
        var mark = new SaidMark { Held = holder != "pressedFor" };
        await using var host = await Host.Start(new QuietSource(), hand: new(mark, _clock));
        if (holder == "dispatched") await host.Ok("/api/flights", JustFly);
        if (holder == "pressedFor") await host.Ok("/api/hand");
        Assert.Equal(given, await mark.Asked!(true));
    }

    private sealed class SaidMark : IHandMark
    {
        public bool Held { get; init; }
        public Func<bool, Task<bool>>? Asked { get; set; }
        public bool Free => false;
        public bool Take() => Held;
        public void Give() { }
        public Task<HandAnswer> AskAsync(CancellationToken ct) => Task.FromResult(HandAnswer.Taken);
        public void AskBack() { }
        public void Dispose() { }
    }

    [Fact]
    public async Task What_a_holder_with_more_rights_had_closed_is_opened_once_it_is_gone()
    {
        // Another kind of object under the name can't be opened either.
        List<Mutex> closed = [new(false, $@"Local\{_name}-asked"), new(false, $@"Local\{_name}-refused")];
        using HandMark holder = new(_name), asker = new(_name);
        closed.ForEach(c => c.Dispose());
        Assert.True(holder.Take());
        holder.Asked = _ => { holder.Give(); return Task.FromResult(true); };
        Assert.Equal(HandAnswer.Taken, await asker.AskAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Taking_over_waits_for_a_start_under_way_and_then_the_first_one_starts_no_more()
    {
        SteppedWatch watch = new();
        NotingStarter starter = new() { Held = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var first = await Host.Start(new QuietSource(), starting: new(watch, starter, _clock), hand: Hand());
        await using var other = await Host.Start(new QuietSource(), hand: Hand());
        await first.Setup("tools", new { ticked = new[] { "msfs2024", "activeSky" } });
        await first.Ok("/api/flights", JustFly);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await first.PollStarting();
        await Refused(other, "/api/hand", null, "hand-busy");
        starter.Held.SetResult();
        await first.StartsAnswered();
        watch.Set(ProgramId.ActiveSky, true);

        await other.Ok("/api/hand");
        Assert.Equal(("other", "taken"), (await Says(first), await Says(other)));
        for (var i = 0; i < 5; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await first.PollStarting();
        }
        Assert.Equal([ProgramId.ActiveSky], starter.Asked);
        await Refused(first, "/api/flights", JustFly, "other-has-hand");
    }

    [Fact]
    public void The_mark_is_one_for_the_PC_and_only_wayPoints_at_the_real_sim_hold_it()
    {
        Assert.Matches("^[A-Za-z-]+$", HandMark.Name);
        Assert.DoesNotContain(Environment.UserName, HandMark.Name, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Hand = options.Sim == SimSourceKind.Real && !UnseenWindows.Test ? new(new HandMark(HandMark.Name), TimeProvider.System) : null",
            File.ReadAllText(Path.Combine(BuildOutputTests.Root(), "src", "WayPoint.App", "Program.cs")));
    }

    [Fact]
    public async Task The_one_left_takes_it_after_10_s_without_a_holder()
    {
        var first = new HandMark(_name);
        Assert.True(first.Take());
        var tools = new Tooling();
        await using var left = await Host.Start(new QuietSource(), closing: tools.Parts, hand: Hand());
        await ClosingHostTests.On(left);
        await left.PollHand();
        first.Give();
        await left.PollHand();
        _clock.Advance(TimeSpan.FromSeconds(9));
        // Back within the time: it is counted anew.
        Assert.True(first.Take());
        await left.PollHand();
        first.Dispose();
        await left.PollHand();
        _clock.Advance(TimeSpan.FromSeconds(9));
        await left.PollHand();
        Assert.Equal("other", await Says(left));
        _clock.Advance(TimeSpan.FromSeconds(1));
        await left.PollHand();
        Assert.Equal("taken", await Says(left));
        // Whether a report is still to go out is not known here.
        await ClosingHostTests.Gone(left, tools);
        await ClosingHostTests.Countdown(left, tools, 40);
        Assert.Empty(tools.Closer.Asked);
        await left.Ok("/api/flights", JustFly);
    }

    [Fact]
    public async Task Without_the_hand_nothing_is_started_closed_pressed_or_sent_from_the_first_moment()
    {
        using var first = new HandMark(_name);
        Assert.True(first.Take());
        var tools = new Tooling();
        NotingStarter starter = new();
        var pc = new InventedPc();
        pc.Pc.Put(InventedPc.Volanta, "Volanta");
        using var folder = AppsHostTests.WithApps(new PilotApp("volanta", "Volanta", InventedPc.Volanta, AppsHostTests.Hash(pc, InventedPc.Volanta), true, AppMoment.WithWayPoint, false));
        await using var second = await Host.Start(new QuietSource(), folder: folder, apps: pc.Parts, closing: tools.Parts, starting: new(new SteppedWatch(), starter, _clock), hand: Hand());
        await ClosingHostTests.On(second);
        await ClosingHostTests.Gone(second, tools);
        await ClosingHostTests.Countdown(second, tools, 40);
        await second.ConnectTurn();
        await second.PollStarting();
        for (var i = 0; i < 3; i++)
        {
            pc.Clock.Advance(TimeSpan.FromSeconds(1));
            await second.PollApps();
        }
        await second.AppsAnswered();
        Assert.Equal((0, 0, 0, false), (tools.Closer.Asked.Count, starter.Asked.Count, pc.Pc.Started.Count, second.VPilot.Listening));

        await Refused(second, "/api/flights", JustFly, "other-has-hand");
        foreach (var path in new[] { "plan/open", "booking/retry", "booking/again", "filing/open", "filing/again", "starting/anyway", "starting/rest", "away/now", "vpilot/anyway", "vpilot/again" })
            await Refused(second, $"/api/flights/example/{path}", null, "other-has-hand");
        await Refused(second, "/api/flights/example/booking/fly", new { to = "XEXC" }, "other-has-hand");
        await Refused(second, "/api/flights/example/next", new { disconnect = true }, "other-has-hand");
        await Refused(second, "/api/found/go-on", null, "other-has-hand");
        await Refused(second, "/api/found/fly", new { scenario = "vamsysVatsim" }, "other-has-hand");
        await Refused(second, "/api/airline/choose", null, "other-has-hand");
        await Refused(second, "/api/airline/jumpseat", new { icao = "EDDF" }, "other-has-hand");
    }
}
