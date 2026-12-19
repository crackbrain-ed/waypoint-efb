using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using WayPoint.App;
using WayPoint.Core.Lock;
using WayPoint.Core.Network;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.VPilot;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>Connect and disconnect through the whole program, with the scripted vPilot and a clock of the test's own.</summary>
public sealed class VPilotHostTests
{
    private sealed class Run : IAsyncDisposable
    {
        public required Host Host;
        public required PumpedSource Source;
        public required ScriptedVatsim Vatsim;
        public required ChannelWriter<SimSignal> Sink;
        public readonly ManualClock Countdown = new();
        public string Id = "";
        private List<SimSignal> _signals = [];
        private System.Threading.Channels.Channel<Snapshot>? _page;

        public ScriptedVPilot VPilot => Host.VPilot;

        public static async Task<Run> Start(bool on = true, bool watched = true, TempFolder? folder = null,
            Func<TempFolder, WayPoint.Core.Recording.IFlightStore>? store = null, StartingParts? starting = null)
        {
            var source = new PumpedSource();
            source.Hand.Advance(Example().StartUtc - source.Hand.GetUtcNow());
            var vatsim = new ScriptedVatsim(source.Hand);
            var countdown = new ManualClock();
            var host = await Host.Start(source, vatsim: vatsim, folder: folder, vpilotClock: countdown, store: store, starting: starting);
            Run run = new() { Host = host, Source = source, Vatsim = vatsim, Sink = await source.Sink };
            run._clock = countdown;
            await VatsimRouteTests.SetUp(host);
            if (on) await host.Setup("vpilot/connect", new { on = true });
            if (starting is not null) await host.Setup("starting", new { on = false });
            if (watched) run.Watch();
            run._signals = Example().Signals().ToList();
            return run;
        }

        private ManualClock _clock = null!;

        public void Watch() => _page = Host.Page();

        /// <summary>A signal of the test's own, a second on.</summary>
        public async Task Signal(Func<DateTimeOffset, SimSignal> signal)
        {
            Source.Hand.Advance(TimeSpan.FromSeconds(1));
            await Send(signal(Source.Hand.GetUtcNow()));
        }

        private async Task Send(SimSignal signal)
        {
            var ahead = signal.At - Source.Hand.GetUtcNow();
            if (ahead > TimeSpan.Zero) Source.Hand.Advance(ahead);
            Sink.TryWrite(signal);
            if (signal is not SimSampled) return;
            // The sample has to be in before anything else is asked of the worker.
            var state = await Host.State();
            for (var tries = 0; !(state.GetProperty("sim").GetProperty("lastSampleAt") is { ValueKind: JsonValueKind.String } at
                && at.GetDateTimeOffset() >= signal.At); state = await Host.State())
                Assert.True(++tries < 5000, "the sample never arrived");
        }

        /// <summary>The fixture's signals up to this time into the flight.</summary>
        public async Task Sim(int upTo)
        {
            var until = Example().StartUtc.AddSeconds(upTo);
            while (_signals.Count > 0 && _signals[0].At <= until)
            {
                await Send(_signals[0]);
                _signalsSent = _signals[0];
                _signals.RemoveAt(0);
            }
        }

        /// <summary>The rest of the example flight, and two minutes on the stand.</summary>
        public async Task Fly()
        {
            var last = _signals.OfType<SimSampled>().Last();
            _signals.AddRange(Enumerable.Range(1, 120).Select(s => (SimSignal)(last with { At = last.At.AddSeconds(s) })));
            await Sim((int)(last.At - Example().StartUtc).TotalSeconds + 120);
            _last = (SimSampled)_signalsSent!;
            await Until(async () => (await Host.State()).GetProperty("flight").GetProperty("status").GetString() == "completed");
        }

        private SimSignal? _signalsSent;

        /// <summary>The last sample once more, now: the sim has not gone silent.</summary>
        public async Task Still() => await Send(_last! with { At = Source.Hand.GetUtcNow().AddSeconds(1) });

        private SimSampled? _last;

        /// <summary>Start, the plan, its filing on VATSIM and the aircraft standing at the origin.</summary>
        public async Task Filed(string route = "XAAAB XAAAC XAAAD XAAAE", bool filed = true)
        {
            var first = _signals.OfType<SimSampled>().First();
            await Sim((int)(first.At - Example().StartUtc).TotalSeconds + 5);
            _last = first;
            Id = (await Host.Ok("/api/flights", VatsimRouteTests.OnVatsim)).GetProperty("flight").GetProperty("id").GetString()!;
            await Host.Until(Calls.ReadIdle);
            await Host.PlanMade(Id);
            await Host.Ok($"/api/flights/{Id}/plan/read", new { reason = "made" });
            await Host.Until(s => s.GetProperty("flight").Ask("submitFiling") != "none");
            if (filed) Vatsim.Filed = ScriptedVatsim.Plan(Source.Hand.GetUtcNow().AddSeconds(45), route);
            await Feed();
        }

        public async Task Feed()
        {
            Source.Hand.Advance(TimeSpan.FromSeconds(31));
            await Host.PollNetwork();
            if (_last is not null) await Still();
        }

        /// <summary>Turns two seconds of the countdown's clock apart.</summary>
        public async Task Turns(int count)
        {
            for (var i = 0; i < count; i++)
            {
                _clock.Advance(TimeSpan.FromSeconds(2));
                await Host.ConnectTurn();
            }
        }

        public async Task<JsonElement> Ask(string id) => (await Host.State()).GetProperty("flight").GetProperty("asks").EnumerateArray()
            .FirstOrDefault(a => a.GetProperty("id").GetString() == id);

        public async Task<int?> Round(string id) => await Ask(id) is { ValueKind: JsonValueKind.Object } a
            && a.TryGetProperty("countdown", out var c) ? c.GetProperty("round").GetInt32() : null;

        public async Task Counting(string ask) => await Until(async () => await Round(ask) is not null);

        public VPilotRecordView Used() => new(Host.Command((s, _) => s.VPilotRecordOf).GetAwaiter().GetResult());

        public ValueTask DisposeAsync() => Host.DisposeAsync();
    }

    [Fact]
    public async Task A_connect_used_before_a_restart_is_not_made_again()
    {
        using var folder = new TempFolder();
        string id;
        await using (var first = await Run.Start(folder: folder))
        {
            await first.Filed();
            await first.Turns(6);
            await Until(() => Task.FromResult(first.VPilot.Sent.Count == 1));
            id = first.Id;
        }
        await using var run = await Run.Start(folder: folder);
        Assert.Equal(id, (await run.Host.State()).GetProperty("flight").GetProperty("id").GetString());
        // vPilot says it is not connected: the ask is there at once, and nothing is sent.
        await run.Sim(40);
        await run.Turns(20);
        Assert.Empty(run.VPilot.Sent);
        await Until(async () => await run.Ask("connect") is { ValueKind: JsonValueKind.Object });
        var ask = await run.Ask("connect");
        Assert.Equal("wayPoint has already asked once: connect in vPilot.", Text(ask, "line"));
    }

    [Fact]
    public async Task Disconnect_counts_down_on_stand_holds_against_the_feed_and_sends_one_command()
    {
        await using var run = await Run.Start();
        await run.Filed();
        await run.Turns(1);
        await run.Counting("connect");
        await run.Host.Ok($"/api/flights/{run.Id}/vpilot/stop", new { round = (await run.Round("connect"))!.Value });
        await run.Fly();
        run.VPilot.Say(new VPilotState.Connected("XAMPLE1", "XTWN"));
        await run.Turns(1);
        await run.Counting("disconnect");
        var ask = await run.Ask("disconnect");
        Assert.Equal(("current", "Disconnecting XAMPLE1"), (Text(ask, "state"), Text(ask, "title")));
        // The feed shows nobody: the plugin's word decides while it counts.
        await run.Feed();
        Assert.Equal("current", Text(await run.Ask("disconnect"), "state"));
        Assert.Empty(run.VPilot.Sent);
        await run.Turns(6);
        await Until(() => Task.FromResult(run.VPilot.Sent.Count == 1));
        Assert.Equal(new VPilotCommand(false), run.VPilot.Sent[0]);
        await Until(() => Task.FromResult(run.VPilot.State is VPilotState.Disconnected));
        await run.Turns(1);
        await Until(async () => Text(await run.Ask("disconnect"), "state") == "seen");
        ask = await run.Ask("disconnect");
        Assert.Equal(("seen", "Off VATSIM"), (Text(ask, "state"), Text(ask, "fact")));
        run.VPilot.Say(new VPilotState.Connected("XAMPLE1", "XTWN"));
        await run.Turns(20);
        Assert.Single(run.VPilot.Sent);
    }

    [Fact]
    public async Task The_briefing_still_shows_when_the_connect_ask_came_before_loading_was_done()
    {
        await using var run = await Run.Start();
        await run.Filed();
        await run.Turns(1);
        var briefing = async () => (await run.Host.State()).GetProperty("flight").GetProperty("network").GetProperty("briefing").GetBoolean();
        await run.Turns(5);
        await Until(() => Task.FromResult(run.VPilot.State is VPilotState.Connected));
        run.Vatsim.Connected = run.Vatsim.Filed;
        await run.Feed();
        await Until(async () => Text(await run.Ask("connect"), "state") == "seen");
        Assert.True(await briefing());
    }

    private sealed record VPilotRecordView(WayPoint.Core.Recording.VPilotRecord? Record)
    {
        public bool Connect => Record?.ConnectUsedAt is not null;
    }

    private static string Text(JsonElement ask, string name) => ask.GetProperty(name).GetString()!;

    private static async Task Until(Func<Task<bool>> done)
    {
        for (var i = 0; i < 400; i++, await Task.Delay(25))
            if (await done()) return;
        Assert.Fail("timed out");
    }

    [Fact]
    public async Task Connect_counts_down_sends_one_command_and_the_feed_closes_the_ask()
    {
        await using var run = await Run.Start();
        await run.Filed();
        await run.Turns(1);
        await run.Counting("connect");
        var ask = await run.Ask("connect");
        Assert.Equal(("current", "Connecting as XAMPLE1"), (Text(ask, "state"), Text(ask, "title")));
        Assert.Equal("Press Stop to connect yourself.", Text(ask, "line"));
        await run.Turns(5);
        await Until(() => Task.FromResult(run.VPilot.Sent.Count == 1));
        Assert.Equal(new VPilotCommand(true, "XAMPLE1", "XTWN"), run.VPilot.Sent[0]);
        Assert.True(run.Used().Connect);
        await Until(() => Task.FromResult(run.VPilot.State is VPilotState.Connected));
        await run.Turns(1);
        // Only the feed closes it.
        Assert.Equal("current", Text(await run.Ask("connect"), "state"));
        run.Vatsim.Connected = run.Vatsim.Filed;
        await run.Feed();
        await Until(async () => Text(await run.Ask("connect"), "state") == "seen");
        run.VPilot.Say(new VPilotState.Disconnected());
        await run.Turns(20);
        Assert.Single(run.VPilot.Sent);
    }

    [Fact]
    public async Task Stop_sends_nothing_ever_and_a_late_round_is_refused()
    {
        await using var run = await Run.Start();
        await run.Filed();
        await run.Turns(2);
        await run.Counting("connect");
        var round = (await run.Round("connect"))!.Value;
        var late = await run.Host.Http.PostAsJsonAsync($"/api/flights/{run.Id}/vpilot/stop", new { round = round + 1 });
        Assert.Equal(System.Net.HttpStatusCode.Conflict, late.StatusCode);
        Assert.Contains("vpilot-over", await late.Content.ReadAsStringAsync());
        await run.Host.Ok($"/api/flights/{run.Id}/vpilot/stop", new { round });
        await run.Turns(30);
        Assert.Empty(run.VPilot.Sent);
        Assert.True(run.Used().Connect);
        await Until(async () => Text(await run.Ask("connect"), "line").StartsWith("Stopped"));
        var ask = await run.Ask("connect");
        Assert.Equal(("current", "Stopped. Connect in vPilot with this callsign and type."), (Text(ask, "state"), Text(ask, "line")));
        Assert.False(ask.TryGetProperty("countdown", out _));
    }

    [Theory]
    [InlineData("plugin")]
    [InlineData("differs")]
    [InlineData("unfiled")]
    [InlineData("switch")]
    [InlineData("unseen")]
    public async Task Nothing_counts_without_the_plugin_the_filing_the_switch_or_somebody_looking(string what)
    {
        await using var run = await Run.Start(on: what != "switch", watched: what != "unseen");
        if (what == "plugin") run.VPilot.Say(new VPilotState.None());
        await run.Filed(route: what == "differs" ? "XAAAB XAAAF" : "XAAAB XAAAC XAAAD XAAAE", filed: what != "unfiled");
        await run.Turns(8);
        Assert.Empty(run.VPilot.Sent);
        Assert.Null(await run.Round("connect"));
        Assert.Equal(what != "switch", run.VPilot.Listening);
    }

    [Fact]
    public async Task A_refusal_leaves_the_ask_with_a_line_and_is_not_tried_again()
    {
        await using var run = await Run.Start();
        run.VPilot.Answer = VPilotAnswer.SimNotReady;
        await run.Filed();
        await run.Turns(6);
        await Until(async () => Text(await run.Ask("connect"), "line").Contains("isn't ready"));
        await run.Turns(20);
        Assert.Single(run.VPilot.Sent);
        Assert.Equal("current", Text(await run.Ask("connect"), "state"));
    }

    [Fact]
    public async Task The_switch_off_drops_a_countdown_and_on_again_it_starts_in_full()
    {
        await using var run = await Run.Start();
        await run.Filed();
        await run.Turns(4);
        await run.Counting("connect");
        await run.Host.Setup("vpilot/connect", new { on = false });
        await run.Turns(1);
        Assert.Null(await run.Ask("connect") is { ValueKind: JsonValueKind.Object } off && off.TryGetProperty("countdown", out var c) ? c.ToString() : null);
        await run.Host.Setup("vpilot/connect", new { on = true });
        await run.Turns(1);
        await run.Counting("connect");
        Assert.Equal(10, (await run.Ask("connect")).GetProperty("countdown").GetProperty("secondsLeft").GetInt32());
        Assert.Empty(run.VPilot.Sent);
    }

    private sealed class Failing(WayPoint.Core.Recording.IFlightStore inner) : Wrapped(inner)
    {
        public bool Fail;
        public override void Save(WayPoint.Core.Recording.FlightBatch batch)
        {
            if (Fail) throw new WayPoint.Core.Recording.StoreException("store-unavailable", "no");
            base.Save(batch);
        }
    }

    [Fact]
    public async Task A_stop_that_cannot_be_saved_is_still_marked_to_be_saved_later()
    {
        Failing? failing = null;
        await using var run = await Run.Start(store: f => failing = new Failing(WayPoint.Core.Recording.FlightStore.Open(f.Db)));
        await run.Filed();
        failing!.Fail = true;
        // The first stop's save fails, so the recorder knows of it when the second is pressed.
        await run.Turns(1);
        await run.Counting("connect");
        await run.Host.Ok($"/api/flights/{run.Id}/vpilot/stop", new { round = (await run.Round("connect"))!.Value });
        await run.Fly();
        run.VPilot.Say(new VPilotState.Connected("XAMPLE1", "XTWN"));
        await run.Turns(1);
        await run.Counting("disconnect");
        await run.Host.Ok($"/api/flights/{run.Id}/vpilot/stop", new { round = (await run.Round("disconnect"))!.Value });
        Assert.NotNull(run.Used().Record!.DisconnectUsedAt);
    }

    [Fact]
    public async Task Stop_in_the_disconnect_countdown_sends_nothing_ever()
    {
        using var folder = new TempFolder();
        await using (var run = await Run.Start(folder: folder))
        {
            await run.Filed();
            await run.Turns(1);
            await run.Counting("connect");
            await run.Host.Ok($"/api/flights/{run.Id}/vpilot/stop", new { round = (await run.Round("connect"))!.Value });
            await run.Fly();
            run.VPilot.Say(new VPilotState.Connected("XAMPLE1", "XTWN"));
            await run.Turns(1);
            await run.Counting("disconnect");
            await run.Host.Ok($"/api/flights/{run.Id}/vpilot/stop", new { round = (await run.Round("disconnect"))!.Value });
            await run.Turns(30);
            Assert.Empty(run.VPilot.Sent);
            Assert.NotNull(run.Used().Record!.DisconnectUsedAt);
            Assert.Null(await run.Round("disconnect"));
        }
        await using var again = await Run.Start(folder: folder);
        again.VPilot.Say(new VPilotState.Connected("XAMPLE1", "XTWN"));
        await again.Turns(20);
        Assert.Empty(again.VPilot.Sent);
    }

    [Theory]
    [InlineData("load")]
    [InlineData("resume")]
    public async Task A_connect_is_not_made_again_after_an_aircraft_load_or_a_resume(string what)
    {
        await using var run = await Run.Start();
        await run.Filed();
        await run.Turns(6);
        await Until(() => Task.FromResult(run.VPilot.Sent.Count == 1));
        var parked = Example().Signals().OfType<SimSampled>().First();
        if (what == "load") await run.Signal(at => new SimFlightLoaded(at, false, false));
        else
        {
            // Taxiing when MSFS closes: the flight is interrupted, and resumed.
            await run.Sim(200);
            await run.Signal(at => new SimClosed(at));
            await Until(async () => (await run.Host.State()).GetProperty("flight").GetProperty("interruption").ValueKind == JsonValueKind.Object);
            await run.Host.Ok($"/api/flights/{run.Id}/resume", (await run.Host.State()).GetProperty("flight").GetProperty("interruption"));
            await run.Signal(at => new SimConnected(at, "MSFS 2024"));
        }
        for (var i = 0; i < 6; i++) await run.Signal(at => parked with { At = at });
        run.VPilot.Say(new VPilotState.Disconnected());
        await run.Turns(20);
        Assert.Single(run.VPilot.Sent);
        Assert.True(run.Used().Connect);
    }

    [Fact]
    public async Task A_feed_that_loses_the_pilot_does_not_end_a_running_disconnect_countdown()
    {
        await using var run = await Run.Start();
        await run.Filed();
        await run.Turns(1);
        await run.Counting("connect");
        await run.Host.Ok($"/api/flights/{run.Id}/vpilot/stop", new { round = (await run.Round("connect"))!.Value });
        await run.Fly();
        run.Vatsim.Connected = run.Vatsim.Filed;
        await run.Feed();
        run.VPilot.Say(new VPilotState.Connected("XAMPLE1", "XTWN"));
        await run.Turns(1);
        await run.Counting("disconnect");
        var round = (await run.Round("disconnect"))!.Value;
        run.Vatsim.Connected = null;
        await run.Feed();
        Assert.Equal(round, await run.Round("disconnect"));
        Assert.Equal("current", Text(await run.Ask("disconnect"), "state"));
    }

    [Fact]
    public async Task The_countdown_is_current_over_an_open_ask_to_start_a_program()
    {
        // Nothing can be told, so nothing is started, and the run ends with all of it missing.
        var (watch, clock) = (new SteppedWatch(), new ManualClock());
        foreach (var tool in WayPoint.Core.Setup.Tools.Programs) watch.Set(tool, null);
        await using var run = await Run.Start(starting: new(watch, new NotingStarter(), clock));
        await run.Host.Setup("tools", new { ticked = new[] { "activeSky", "msfs2024", "vpilot" } });
        await run.Host.Setup("starting", new { on = true });
        await run.Filed();
        for (var i = 0; i < 5; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(35));
            await run.Host.PollStarting();
        }
        // The snapshot the page gets can be one turn behind the answer.
        await Until(async () => await run.Ask("startRest") is { ValueKind: JsonValueKind.Object } ask && Text(ask, "state") == "current");
        await run.Turns(1);
        await run.Counting("connect");
        Assert.Equal("current", Text(await run.Ask("connect"), "state"));
        Assert.Equal("waiting", Text(await run.Ask("startRest"), "state"));
    }

    [Fact]
    public async Task A_locked_PC_gets_nothing_of_the_countdown()
    {
        await using var run = await Run.Start();
        await run.Filed();
        var pin = Pins.NewPin();
        Assert.Equal(PinResult.Ok, (await run.Host.Lock.SetAsync(pin, null, null)).Result);
        var token = await LockHostTests.Unlock(run.Host, pin);
        await run.Turns(1);
        string[] secrets = ["countdown", "Connecting as", "XAMPLE1"];
        var visible = "";
        await Until(async () => (visible = await LockHostTests.Visible(run.Host, token, "/api/state")).Contains("Connecting as"));
        foreach (var secret in secrets) Assert.Contains(secret, visible);
        run.Host.Lock.LockAll();
        var expired = await LockHostTests.Unlock(run.Host, pin);
        run.Host.LockClock.Advance(TimeSpan.FromMinutes(16));
        await LockHostTests.RefusedEverywhere(run.Host, run.Id, expired, secrets);
        await run.Turns(20);
        Assert.Empty(run.VPilot.Sent);
    }

    [Fact]
    public async Task Closing_wayPoint_sends_nothing_and_stops_listening()
    {
        var run = await Run.Start();
        await run.Filed();
        await run.Turns(2);
        var vpilot = run.VPilot;
        await run.DisposeAsync();
        Assert.Empty(vpilot.Sent);
        Assert.False(vpilot.Listening);
    }
}
