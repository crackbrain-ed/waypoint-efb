using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.NetworkClient;
using static WayPoint.Tests.Plugins.SwitchedOffTests;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// X30, K2b.6, risk 5: a plugin switched off in a flight. Only the tick taken away during the flight counts: one that was off
/// before it changes nothing. A filing has no such tick: that its own switch stops the job, and that
/// nothing is pressed once it is on again, is held by FilingWindowHostTests.A_job_wayPoint_stops_before_the_press.
/// </summary>
public sealed class SwitchedOffTests
{
    internal static readonly string[] All = ["msfs2024", "gsx", "any2gsx", "activeSky", "vpilot", "pegasus"];

    internal static Task Tick(Host host, string? without = null) => host.Setup("tools", new { ticked = All.Where(t => t != without) });

    internal static void IsOpen(JsonElement ask) => Assert.Contains(ask.GetProperty("state").GetString(), new[] { "current", "open" });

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

        // Switched on again, the step is still the pilot's, for the whole flight.
        await Tick(run.Host);
        await run.Turns(15);
        Assert.False(run.VPilot.Listening);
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

    /// <summary>A pilot who never had vPilot ticked: it is connected and disconnected as before there were plugins.</summary>
    [Fact]
    public async Task VPilot_unticked_before_the_flight_is_connected_and_disconnected_as_ever()
    {
        await using var run = await VPilotHostTests.Run.Start();
        await Tick(run.Host, without: "vpilot");
        await run.Filed();
        await run.Turns(3);
        await run.Counting("connect");
        // Saved once more in the flight, still without it: nothing was taken away.
        await Tick(run.Host, without: "vpilot");
        await run.Turns(5);
        await VPilotHostTests.Until(() => Task.FromResult(run.VPilot.State is VPilotState.Connected));
        Assert.True(run.VPilot.Listening);
        await run.Fly();
        await run.Turns(8);
        await VPilotHostTests.Until(() => Task.FromResult(run.VPilot.Sent.Count == 2));
        Assert.Equal([true, false], run.VPilot.Sent.Select(c => c.Connect));
    }

    /// <summary>It holds to the end of the flight: what wayPoint connected it does not disconnect any more, with the tick back or not.</summary>
    [Fact]
    public async Task VPilot_switched_off_after_the_connect_is_not_disconnected_on_the_stand()
    {
        await using var run = await VPilotHostTests.Run.Start();
        await Tick(run.Host);
        await run.Filed();
        await run.Turns(8);
        await VPilotHostTests.Until(() => Task.FromResult(run.VPilot.State is VPilotState.Connected));
        await Tick(run.Host, without: "vpilot");
        await Tick(run.Host);
        await run.Fly();
        await run.Turns(15);
        Assert.Single(run.VPilot.Sent);
        Assert.Null(await run.Round("disconnect"));
    }

    [Fact]
    public async Task VPilot_switched_off_stays_off_after_a_restart_in_the_flight()
    {
        using var folder = new TempFolder();
        await using (var first = await VPilotHostTests.Run.Start(folder: folder))
        {
            await Tick(first.Host);
            await first.Filed();
            await first.Turns(3);
            await first.Counting("connect");
            await Tick(first.Host, without: "vpilot");
            await first.Turns(1);
        }
        // The set-up of the run ticks vPilot again.
        await using var run = await VPilotHostTests.Run.Start(folder: folder);
        await run.Sim(40);
        await run.Turns(15);
        Assert.False(run.VPilot.Listening);
        Assert.Empty(run.VPilot.Sent);
        Assert.Null(await run.Round("connect"));
    }

    /// <summary>The tick is still off: for the next flight that is no change.</summary>
    [Fact]
    public async Task The_flight_after_the_one_VPilot_was_switched_off_in_is_as_ever()
    {
        await using var run = await VPilotHostTests.Run.Start();
        await Tick(run.Host);
        var first = (await run.Host.Ok("/api/flights", new { scenario = "justFly", from = "XEXA" })).GetProperty("flight").GetProperty("id").GetString()!;
        await run.Turns(1);
        Assert.True(run.VPilot.Listening);
        await Tick(run.Host, without: "vpilot");
        await run.Turns(1);
        Assert.False(run.VPilot.Listening);
        Assert.Equal(CommandResult.Ok, (await run.Host.Cancel(first)).Result);
        await run.Filed();
        await run.Turns(3);
        Assert.True(run.VPilot.Listening);
        await run.Counting("connect");
    }

    private sealed class Watched(IFlightStore inner) : Wrapped(inner)
    {
        public bool Fail;
        /// <summary>Runs once, inside the save that says the connect is used: after it was decided and before it is sent.</summary>
        public Action? Used;
        public override void Save(FlightBatch batch)
        {
            if (Fail) throw new StoreException("store-unavailable", "no");
            base.Save(batch);
            if (batch.Flight.State.Client?.ConnectUsedAt is not null) Interlocked.Exchange(ref Used, null)?.Invoke();
        }
    }

    /// <summary>The countdown is over and the command decided on when the tick or the switch goes: it is not sent.</summary>
    [Theory]
    [InlineData("tick")]
    [InlineData("switch")]
    public async Task VPilot_switched_off_between_the_decision_and_the_sending_is_sent_nothing(string what)
    {
        Watched? store = null;
        await using var run = await VPilotHostTests.Run.Start(store: f => store = new Watched(FlightStore.Open(f.Db)));
        await Tick(run.Host);
        var reached = false;
        store!.Used = () =>
        {
            var setup = run.Host.Setup;
            var saved = what == "tick" ? setup.ToolsAsync([.. All.Where(t => t != "vpilot")], setup.View().Version) : setup.ConnectForMeAsync(false, setup.View().Version);
            reached = saved.GetAwaiter().GetResult() == SetupResult.Ok;
        };
        await run.Filed();
        await run.Turns(20);
        Assert.True(reached);
        Assert.Empty(run.VPilot.Sent);
        Assert.DoesNotContain("Asking vPilot to connect.", run.Host.Log);
        IsOpen(await run.Ask("connect"));
        await (what == "tick" ? Tick(run.Host) : run.Host.Setup("vpilot/connect", new { on = true }));
        await run.Turns(20);
        Assert.Empty(run.VPilot.Sent);
        Assert.Null(await run.Round("connect"));
        IsOpen(await run.Ask("connect"));
    }

    /// <summary>A save that fails is made up for: after a restart the file says what memory said.</summary>
    [Fact]
    public async Task VPilot_switched_off_while_the_file_can_t_be_written_is_saved_later()
    {
        using var folder = new TempFolder();
        Watched? store = null;
        await using (var first = await VPilotHostTests.Run.Start(folder: folder, store: f => store = new Watched(FlightStore.Open(f.Db))))
        {
            await Tick(first.Host);
            await first.Filed();
            await first.Turns(3);
            await first.Counting("connect");
            store!.Fail = true;
            await Tick(first.Host, without: "vpilot");
            await first.Turns(10);
            Assert.Empty(first.VPilot.Sent);
            store.Fail = false;
            await first.Feed();
        }
        await using var run = await VPilotHostTests.Run.Start(folder: folder);
        await run.Sim(40);
        await run.Turns(15);
        Assert.True(run.Used().Connect);
        Assert.False(run.VPilot.Listening);
        Assert.Empty(run.VPilot.Sent);
    }

    /// <summary>
    /// Connected in cruise, and the connection ended. The program does no round of its own: a look at VATSIM of its own would
    /// let "I'm back" connect at once, before the test's next step.
    /// </summary>
    private static async Task<VPilotHostTests.Run> Away()
    {
        var run = await VPilotHostTests.Run.Start(rounds: new ManualClock());
        await Tick(run.Host);
        await run.Filed();
        await run.Turns(1);
        await run.Counting("connect");
        await run.Host.Ok($"/api/flights/{run.Id}/vpilot/stop", new { round = (await run.Round("connect"))!.Value });
        run.VPilot.Say(new VPilotState.Connected("XAMPLE1", "XTWN"));
        run.Vatsim.Connected = run.Vatsim.Filed;
        await run.Sim(1450);
        await run.Turns(1);
        run.VPilot.Say(new VPilotState.Disconnected());
        await run.Turns(1);
        await Says(run, "away");
        run.Vatsim.Connected = null;
        return run;
    }

    private static Task Says(VPilotHostTests.Run run, string step) => VPilotHostTests.Until(async () =>
        (await run.Host.State()).GetProperty("flight").TryGetProperty("away", out var away) && away.GetProperty("step").GetString() == step);

    /// <summary>"I'm back", and the look at VATSIM that lets it connect.</summary>
    private static async Task Back(VPilotHostTests.Run run)
    {
        await run.Host.Ok($"/api/flights/{run.Id}/away/back");
        await run.Sim(1500);
        await run.Host.PollNetwork();
    }

    /// <summary>A time away: what is asked of vPilot is the pilot's at once, and not said to have failed half a minute later.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task VPilot_switched_off_while_the_pilot_is_away_is_connected_by_hand(bool pressedBefore)
    {
        await using var run = await Away();
        if (!pressedBefore) await Tick(run.Host, without: "vpilot");
        await run.Host.Ok($"/api/flights/{run.Id}/away/back");
        // Nothing has looked at VATSIM since the press, so nothing can be sent before the tick is gone.
        if (pressedBefore) await Tick(run.Host, without: "vpilot");
        await run.Sim(1500);
        await run.Host.PollNetwork();
        await run.Turns(1);
        await Says(run, "connectByHand");
        await run.Turns(5);
        Assert.Empty(run.VPilot.Sent);
        await Tick(run.Host);
        await run.Turns(5);
        Assert.Empty(run.VPilot.Sent);
    }

    /// <summary>The other order: the connect of "I'm back" went out before the tick was gone. It stays the only one.</summary>
    [Fact]
    public async Task VPilot_switched_off_after_the_connect_of_a_return_is_sent_nothing_more()
    {
        await using var run = await Away();
        run.VPilot.Silent = true;
        await Back(run);
        for (var i = 0; i < 20 && run.VPilot.Sent.Count == 0; i++) await run.Turns(1);
        Assert.Equal([true], run.VPilot.Sent.Select(c => c.Connect));
        await Tick(run.Host, without: "vpilot");
        await run.Turns(20);
        await Tick(run.Host);
        await run.Turns(20);
        Assert.Single(run.VPilot.Sent);
    }

    /// <summary>
    /// The connect of a return, and the one asked again after a refusal, held after the last look at the switch and right before
    /// it goes out. The tick or the switch goes, the page is answered, and only then the client goes on: nothing is sent.
    /// </summary>
    [Theory]
    [InlineData("back", "tools")]
    [InlineData("back", "vpilot/connect")]
    [InlineData("refused", "tools")]
    [InlineData("refused", "vpilot/connect")]
    public async Task VPilot_switched_off_while_a_connect_is_about_to_go_out_is_sent_nothing_after_the_answer(string way, string step)
    {
        await using var run = way == "back" ? await Away() : await VPilotHostTests.Run.Start(rounds: new ManualClock());
        if (way == "refused")
        {
            await Tick(run.Host);
            run.VPilot.Answer = VPilotAnswer.SimNotReady;
            await run.Filed();
            for (var i = 0; i < 20 && run.VPilot.Sent.Count == 0; i++) await run.Turns(1);
        }
        var before = run.VPilot.Sent.Count;
        Assert.Equal(way == "back" ? 0 : 1, before);
        var send = new ConnectTakenBackTests.HeldSend(run, Capability.Connect);
        try
        {
            if (way == "back") await Back(run);
            await send.Reached();
            Assert.Equal(before, run.VPilot.Sent.Count);
            await WindowPressTakenBackTests.Saved(run.Host, step,
                version => step == "tools" ? new { ticked = All.Where(t => t != "vpilot"), version } : new { on = false, version }, async () =>
                {
                    await send.GoOn();
                    Assert.Equal(before, run.VPilot.Sent.Count);
                });
        }
        finally { send.Release(); }
        await run.Turns(5);
        if (way == "back") await Says(run, "connectByHand");
        else IsOpen(await run.Ask("connect"));
        await (step == "tools" ? Tick(run.Host) : run.Host.Setup("vpilot/connect", new { on = true }));
        await run.Turns(40);
        Assert.Equal(before, run.VPilot.Sent.Count);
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
        var handling = new VPilotHandling("f", false, false, Support.Client);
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
}

/// <summary>Pegasus switched off in a flight, in its countdown and with a press on its way.</summary>
public sealed class SwitchedOffPegasusTests
{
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
}

/// <summary>Pegasus switched off right before the press or before the flight, and a switch while the programs are being started.</summary>
public sealed class SwitchedOffPegasusPressTests
{
    /// <summary>The press is about to be made while the worker has not come to the change yet: what is saved is asked, and nothing is pressed.</summary>
    [Theory]
    [InlineData("tick")]
    [InlineData("tick and back")]
    [InlineData("switch")]
    public async Task Pegasus_switched_off_just_before_the_press_is_not_pressed(string what)
    {
        await using var run = await HandledRun.Start();
        run.Window.Gate = new();
        await run.Fly(() => run.Window.PressBegan.Task.IsCompleted);
        Assert.True(run.Window.PressBegan.Task.IsCompleted);
        using var busy = new ManualResetEventSlim();
        using var stands = new ManualResetEventSlim();
        var held = run.Host.Command((_, _) => { stands.Set(); return busy.Wait(TimeSpan.FromSeconds(30)); });
        Assert.True(stands.Wait(TimeSpan.FromSeconds(30)));
        try
        {
            var setup = run.Host.Setup;
            Assert.Equal(SetupResult.Ok, what != "switch" ? await setup.ToolsAsync([.. All.Where(t => t != "pegasus")], setup.View().Version)
                : await setup.TrackerAsync(false, setup.View().Version));
            if (what == "tick and back") Assert.Equal(SetupResult.Ok, await setup.ToolsAsync(All, setup.View().Version));
            run.Window.Gate.SetResult();
            await run.Window.Made.Task.WaitAsync(TimeSpan.FromSeconds(30));
            // The worker had not taken it back: the press itself asked.
            Assert.False(run.Window.PressCancelled.Task.IsCompleted);
            Assert.Equal([PressResult.NotPressed], run.Window.Results);
        }
        finally { busy.Set(); }
        Assert.True(await held);
        await run.Finish();
        run.Window.Gate = null;
        await run.Run(30);
        Assert.Empty(run.Pressed);
        IsOpen(await run.Ask("completePegasus"));
    }

    /// <summary>As before there were plugins: a flight that began without the tick has no Pegasus, and one saved again without it keeps it so.</summary>
    [Fact]
    public async Task Pegasus_unticked_before_the_flight_is_left_alone_as_ever()
    {
        await using var run = await HandledRun.Start();
        await Tick(run.Host, without: "pegasus");
        await run.Fly(() => false, everySecond: true);
        await run.Run(20);
        Assert.Equal((0, 0), (run.Window.Looks, run.Window.Attempts.Count));
        Assert.DoesNotContain((await run.Flight()).GetProperty("asks").EnumerateArray(), a => a.GetProperty("id").GetString()!.EndsWith("Pegasus", StringComparison.Ordinal));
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
        string[] started = [.. starter.Asked];
        Assert.NotEmpty(started);
        Assert.DoesNotContain(ProgramId.ActiveSky, started);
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
