using System.Diagnostics;
using System.Net;
using WayPoint.App;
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
    public async Task Taking_over_is_refused_during_a_press_in_the_tracker()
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
        await using var left = await Host.Start(new QuietSource(), hand: Hand());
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
        await left.Ok("/api/flights", JustFly);
    }

    [Fact]
    public async Task Without_the_hand_nothing_is_started_closed_pressed_or_sent_from_the_first_moment()
    {
        using var first = new HandMark(_name);
        Assert.True(first.Take());
        var tools = new Tooling();
        NotingStarter starter = new();
        await using var second = await Host.Start(new QuietSource(), closing: tools.Parts, starting: new(new SteppedWatch(), starter, _clock), hand: Hand());
        await ClosingHostTests.On(second);
        await ClosingHostTests.Gone(second, tools);
        await ClosingHostTests.Countdown(second, tools, 40);
        await second.ConnectTurn();
        await second.PollStarting();
        Assert.Equal((0, 0, false), (tools.Closer.Asked.Count, starter.Asked.Count, second.VPilot.Listening));

        await Refused(second, "/api/flights", JustFly, "other-has-hand");
        foreach (var path in new[] { "plan/open", "booking/retry", "filing/open", "starting/anyway", "starting/rest", "away/now", "vpilot/anyway", "vpilot/again" })
            await Refused(second, $"/api/flights/example/{path}", null, "other-has-hand");
        await Refused(second, "/api/flights/example/next", new { disconnect = true }, "other-has-hand");
        await Refused(second, "/api/found/go-on", null, "other-has-hand");
        await Refused(second, "/api/found/fly", new { scenario = "vamsysVatsim" }, "other-has-hand");
        await Refused(second, "/api/airline/choose", null, "other-has-hand");
        await Refused(second, "/api/airline/jumpseat", new { icao = "EDDF" }, "other-has-hand");
    }
}
