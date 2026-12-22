using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Setup;
using WayPoint.Core.VPilot;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// X30, K2b.6, risk 5: a plugin switched off in a flight. A filing has no such tick: that its own switch stops the job, and that
/// nothing is pressed once it is on again, is held by FilingWindowHostTests.A_job_wayPoint_stops_before_the_press.
/// </summary>
public sealed class SwitchedOffTests
{
    private static readonly string[] All = ["msfs2024", "gsx", "any2gsx", "activeSky", "vpilot", "pegasus"];

    private static Task Tick(Host host, string? without = null) => host.Setup("tools", new { ticked = All.Where(t => t != without) });

    private static void IsOpen(JsonElement ask) => Assert.Contains(ask.GetProperty("state").GetString(), new[] { "current", "open" });

    [Fact]
    public async Task VPilot_switched_off_in_its_countdown_never_connects_and_the_ask_stays()
    {
        await using var run = await VPilotHostTests.Run.Start();
        await Tick(run.Host);
        await run.Filed();
        await run.Turns(3);
        await run.Counting("connect");
        await Tick(run.Host, without: "vpilot");
        await run.Turns(1);
        Assert.False(run.VPilot.Listening);
        await Asked();
        await run.Turns(15);
        await Asked();

        // Switched on again, the step is still the pilot's.
        await Tick(run.Host);
        await run.Turns(15);
        Assert.True(run.VPilot.Listening);
        await Asked();

        async Task Asked()
        {
            Assert.Empty(run.VPilot.Sent);
            Assert.Null(await run.Round("connect"));
            IsOpen(await run.Ask("connect"));
        }
    }

    /// <summary>On again before the next look: the countdown is over all the same.</summary>
    [Fact]
    public async Task VPilot_switched_off_and_on_at_once_does_not_go_on_counting()
    {
        await using var run = await VPilotHostTests.Run.Start();
        await Tick(run.Host);
        await run.Filed();
        await run.Turns(3);
        await run.Counting("connect");
        await Tick(run.Host, without: "vpilot");
        await Tick(run.Host);
        await run.Turns(15);
        Assert.Empty(run.VPilot.Sent);
        Assert.Null(await run.Round("connect"));
        IsOpen(await run.Ask("connect"));
    }

    /// <summary>What would ask vPilot again by itself is over too.</summary>
    [Fact]
    public async Task VPilot_switched_off_while_wayPoint_waits_to_ask_again_is_not_asked_again()
    {
        await using var run = await VPilotHostTests.Run.Start();
        await Tick(run.Host);
        run.VPilot.Answer = VPilotAnswer.SimNotReady;
        await run.Filed();
        for (var i = 0; i < 20 && run.VPilot.Sent.Count == 0; i++) await run.Turns(1);
        Assert.Single(run.VPilot.Sent);
        await run.Turns(1);
        await Tick(run.Host, without: "vpilot");
        await Tick(run.Host);
        await run.Turns(60);
        Assert.Single(run.VPilot.Sent);
        IsOpen(await run.Ask("connect"));
    }

    /// <summary>A countdown that was cut comes back by itself on the stand alone: once the flight has left it, no ask is raised for it.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, null)]
    public void A_countdown_that_was_cut_is_given_up_while_it_could_come_back(bool onStand, bool? given)
    {
        var ready = new VPilotFacts(true, new VPilotState.Disconnected(), true, "WPT101", "XTWN", false, true, true, true, true, false, false, true, false);
        var handling = new VPilotHandling("f", false, false);
        handling.Step(ready, TimeSpan.FromSeconds(1));
        Assert.NotNull(handling.Counting);
        handling.Step(ready with { SimRunning = false }, TimeSpan.FromSeconds(2));
        Assert.Null(handling.Counting);
        handling.Step(ready with { SimRunning = false, BeforeOffBlocks = onStand }, TimeSpan.FromSeconds(3));
        Assert.Equal(given, handling.GiveUp());
        Assert.Equal(given == true, handling.ConnectUsed);
        if (!onStand) return;
        for (var s = 4; s < 40; s++) Assert.Null(handling.Step(ready, TimeSpan.FromSeconds(s)));
        Assert.Null(handling.Counting);
    }

    [Fact]
    public async Task Pegasus_switched_off_in_its_countdown_is_neither_pressed_nor_closed_and_the_ask_stays()
    {
        var tools = new Tooling();
        await using var run = await HandledRun.Start(closing: tools.Parts);
        await run.Fly(() => run.StandCountdown);
        await Tick(run.Host, without: "pegasus");
        Assert.Null(await run.Countdown());
        var looks = run.Window.Looks;
        await run.Run(20);
        Assert.Equal(looks, run.Window.Looks);
        await Asked();

        await Tick(run.Host);
        await run.Run(30);
        await Asked();

        async Task Asked()
        {
            Assert.Empty(run.Window.Attempts);
            Assert.Null(await run.Countdown());
            Assert.Empty(tools.Closer.Asked);
            IsOpen(await run.Ask("completePegasus"));
        }
    }

    /// <summary>A press decided on but not made yet is taken back, and does not come with the switch.</summary>
    [Fact]
    public async Task Pegasus_switched_off_while_a_press_is_on_its_way_is_not_pressed()
    {
        await using var run = await HandledRun.Start();
        run.Window.Gate = new();
        await run.Fly(() => run.Window.PressBegan.Task.IsCompleted);
        Assert.True(run.Window.PressBegan.Task.IsCompleted);
        await Tick(run.Host, without: "pegasus");
        await run.Host.Command((_, _) => true);
        await Tick(run.Host);
        run.Window.Gate.SetResult();
        await run.Finish();
        run.Window.Gate = null;
        await run.Run(30);
        Assert.Empty(run.Pressed);
        IsOpen(await run.Ask("completePegasus"));
    }

    /// <summary>In a flight whose programs are being started: the switch itself starts and closes none.</summary>
    [Fact]
    public async Task Switching_on_and_off_starts_and_closes_nothing()
    {
        var (watch, starter, tools, clock) = (new SteppedWatch(), new NotingStarter(), new Tooling(), new ManualClock());
        await using var host = await Host.Start(new QuietSource(), starting: new StartingParts(watch, starter, clock), closing: tools.Parts);
        await Tick(host, without: "activeSky");
        await host.Ok("/api/flights", new { scenario = "justFly", from = "XEXA" });
        await Turn();
        ToolId[] started = [.. starter.Asked];
        Assert.NotEmpty(started);
        Assert.DoesNotContain(ToolId.ActiveSky, started);
        await Tick(host);
        await Turn();
        await Tick(host, without: "activeSky");
        await Turn();
        Assert.Equal(started, starter.Asked);
        Assert.Empty(tools.Closer.Asked);

        async Task Turn()
        {
            for (var i = 0; i < 5; i++)
            {
                clock.Advance(TimeSpan.FromSeconds(1));
                await host.PollStarting();
                await host.StartsAnswered();
                foreach (var tool in starter.Asked) watch.Set(tool, true);
                await host.PollClosing();
            }
        }
    }
}
