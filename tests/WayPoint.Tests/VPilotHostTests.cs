using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using WayPoint.App;
using WayPoint.Core.Lock;
using WayPoint.Core.Network;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.NetworkClient;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>Connect and disconnect through the whole program, with the scripted vPilot and a clock of the test's own.</summary>
public sealed class VPilotHostTests
{
    internal sealed class Run : IAsyncDisposable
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
            Func<TempFolder, WayPoint.Core.Recording.IFlightStore>? store = null, StartingParts? starting = null,
            WayPoint.Core.Plugins.PluginRegistry? plugins = null, IClientLink? client = null, TimeProvider? rounds = null,
            ScriptedPages? pages = null, TimeProvider? filing = null, ClosingParts? closing = null)
        {
            var source = new PumpedSource();
            source.Hand.Advance(Example().StartUtc - source.Hand.GetUtcNow());
            var vatsim = new ScriptedVatsim(source.Hand);
            var countdown = new ManualClock();
            var host = await Host.Start(source, vatsim: vatsim, folder: folder, vpilotClock: countdown, store: store, starting: starting, plugins: plugins, client: client, rounds: rounds,
                pages: pages, filingClock: filing, windows: pages?.Clock, closing: closing);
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
            await Host.SampleIn(signal.At);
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

        /// <summary>How many waits there were on the client's clock so far.</summary>
        public int Waits => _clock.TimersCreated;

        /// <summary>The client's limit goes by on its clock, without a turn, and then the answer is there.</summary>
        /// <param name="before">The waits before the answer was asked for: its own is there once there is one more.</param>
        public async Task LimitIsOver(Task answer, int before)
        {
            await Until(() => Task.FromResult(Waits > before));
            // Not the program's own limit: one that grew there must be seen here.
            _clock.Advance(TimeSpan.FromSeconds(8));
            await answer.WaitAsync(Support.Hung);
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

        public VPilotRecordView Used() => new(Host.Command((s, _) => s.ClientRecordOf).GetAwaiter().GetResult());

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
        Assert.Equal(("vPilot is not connected.", true), (Text(ask, "line"), ask.GetProperty("canRetry").GetBoolean()));
        // One press is one connect more.
        await run.Host.Ok($"/api/flights/{id}/vpilot/again");
        await run.Turns(20);
        Assert.Single(run.VPilot.Sent);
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
        Assert.Equal(("current", "Disconnecting XAMPLE1", "wayPoint disconnects you from VATSIM. Press Stop to stay online."), (Text(ask, "state"), Text(ask, "title"), Text(ask, "line")));
        // The feed shows nobody: the plugin's word decides while it counts.
        await run.Feed();
        // A turn of the program's own between the feed and the next sample takes the countdown back, and the one after it starts it again.
        await run.Counting("disconnect");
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
    public async Task Away_and_back_is_one_disconnect_and_one_connect_each_on_a_press()
    {
        await using var run = await Run.Start();
        await run.Filed();
        await run.Turns(1);
        await run.Counting("connect");
        await run.Host.Ok($"/api/flights/{run.Id}/vpilot/stop", new { round = (await run.Round("connect"))!.Value });
        run.VPilot.Say(new VPilotState.Connected("XAMPLE1", "XTWN"));
        run.Vatsim.Connected = run.Vatsim.Filed;
        // The program's own look at VATSIM may come at any moment: it gets no answer until the pilot is back.
        run.Vatsim.Silent = true;
        await run.Sim(1450);
        await run.Turns(1);
        var state = async () => (await run.Host.State()).GetProperty("flight");
        // The state read may be the one before the turn.
        var says = (string step) => Until(async () => (await state()).TryGetProperty("away", out var away) && Text(away, "step") == step);
        await Until(async () => (await state()).TryGetProperty("canStepAway", out _));

        var (status, body) = await run.Host.Post($"/api/flights/{run.Id}/away/nothing");
        Assert.Equal((System.Net.HttpStatusCode.Conflict, "away-over"), (status, body.Code()));
        // No ATC read since the aircraft moved: it asks first.
        await run.Host.Ok($"/api/flights/{run.Id}/away/leave");
        await says("askLeave");
        Assert.Empty(run.VPilot.Sent);
        await run.Host.Ok($"/api/flights/{run.Id}/away/now");
        await Until(() => Task.FromResult(run.VPilot.State is VPilotState.Disconnected));
        await run.Turns(1);
        await says("away");
        await run.Turns(30);
        Assert.Equal([new VPilotCommand(false)], run.VPilot.Sent);

        // Nobody online here: the one press connects, once a feed is read.
        (run.Vatsim.Connected, run.Vatsim.Silent) = (null, false);
        await run.Host.Ok($"/api/flights/{run.Id}/away/back");
        // On for longer than the pace: a look after the press is due whenever the last one was.
        await run.Sim(1470);
        await run.Host.PollNetwork();
        await run.Turns(1);
        await Until(() => Task.FromResult(run.VPilot.State is VPilotState.Connected));
        await run.Turns(1);
        await says("lookingForPlan");
        Assert.Equal([new VPilotCommand(false), new VPilotCommand(true, "XAMPLE1", "XTWN")], run.VPilot.Sent);
        Assert.DoesNotContain(run.Host.Log, line => line.Contains("XAMPLE1"));
    }

    [Fact]
    public async Task A_dropped_connection_comes_back_by_one_press_and_by_no_press_from_a_locked_device()
    {
        await using var run = await Run.Start();
        await run.Filed();
        await run.Turns(1);
        await run.Counting("connect");
        await run.Host.Ok($"/api/flights/{run.Id}/vpilot/stop", new { round = (await run.Round("connect"))!.Value });
        run.VPilot.Say(new VPilotState.Connected("XAMPLE1", "XTWN"));
        run.Vatsim.Connected = run.Vatsim.Filed;
        await run.Sim(1450);
        await run.Turns(1);
        var flight = async () => (await run.Host.State()).GetProperty("flight");
        var says = (string step) => Until(async () => (await flight()).TryGetProperty("away", out var away) && Text(away, "step") == step);
        run.VPilot.Say(new VPilotState.Disconnected());
        await says("away");
        Assert.True((await flight()).GetProperty("away").GetProperty("unasked").GetBoolean());
        await run.Turns(30);
        Assert.Empty(run.VPilot.Sent);

        // Every press needs the unlocked page.
        var pin = Pins.NewPin();
        await run.Host.Lock.SetAsync(pin, null, null);
        run.Host.Lock.LockAll();
        foreach (var press in new[] { "back", "connect", "file", "stay" })
        {
            using var refused = await run.Host.Http.PostAsync($"/api/flights/{run.Id}/away/{press}", null);
            Assert.Equal(System.Net.HttpStatusCode.Unauthorized, refused.StatusCode);
        }
        using var opened = await run.Host.Http.PostAsJsonAsync("/api/lock/unlock", new { pin = pin });
        var token = (await opened.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        run.Host.Http.DefaultRequestHeaders.Add("X-WayPoint-Token", token);
        await run.Turns(5);
        Assert.Empty(run.VPilot.Sent);

        run.Vatsim.Connected = null;
        await run.Host.Ok($"/api/flights/{run.Id}/away/back");
        // Time goes on, or a read made just before the press leaves none due after it.
        await run.Sim(1500);
        await run.Host.PollNetwork();
        await run.Turns(1);
        await Until(() => Task.FromResult(run.VPilot.State is VPilotState.Connected));
        await run.Turns(1);
        await says("lookingForPlan");
        Assert.Equal([new VPilotCommand(true, "XAMPLE1", "XTWN")], run.VPilot.Sent);
        Assert.DoesNotContain(run.Host.Log, line => line.Contains("XAMPLE1"));
    }

    [Fact]
    public async Task The_briefing_still_shows_when_the_connect_ask_came_before_loading_was_done()
    {
        await using var run = await Run.Start();
        // With no loading program ticked, loading is done with the aircraft at its departure airport, however fast this PC is.
        await run.Host.Setup("tools", new { ticked = new[] { "msfs2024", "vpilot" } });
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

    internal sealed record VPilotRecordView(WayPoint.Core.Recording.ClientRecord? Record)
    {
        public bool Connect => Record?.ConnectUsedAt is not null;
    }

    private static string Text(JsonElement ask, string name) => ask.GetProperty(name).GetString()!;

    internal static async Task Until(Func<Task<bool>> done)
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_callsign_in_use_waits_for_the_feed_or_for_Connect_anyway(bool anyway)
    {
        await using var run = await Run.Start();
        run.Vatsim.Other = "XAMPLE1";
        await run.Filed();
        await run.Turns(8);
        Assert.Empty(run.VPilot.Sent);
        Assert.Null(await run.Round("connect"));
        var ask = await run.Ask("connect");
        Assert.Equal(("current", "XAMPLE1 is already online, flown by someone else", "wayPoint keeps looking and connects when the callsign is free. Or press Connect anyway."), (Text(ask, "state"), Text(ask, "title"), Text(ask, "line")));
        Assert.True(ask.GetProperty("anyway").GetBoolean());
        var check = (await run.Host.State()).GetProperty("flight").GetProperty("checks").EnumerateArray().Single(c => Text(c, "id") == "callsign");
        Assert.Equal("differs", Text(check, "state"));
        // Nothing of the other pilot is in what the page gets.
        Assert.DoesNotContain("9000009", (await run.Host.State()).GetRawText());
        if (anyway) await run.Host.Ok($"/api/flights/{run.Id}/vpilot/anyway");
        else
        {
            run.Vatsim.Other = null;
            await run.Feed();
        }
        await run.Turns(1);
        await run.Counting("connect");
        Assert.False((await run.Ask("connect")).TryGetProperty("anyway", out _));
        await run.Turns(5);
        await Until(() => Task.FromResult(run.VPilot.Sent.Count == 1));
        var late = await run.Host.Http.PostAsync($"/api/flights/{run.Id}/vpilot/anyway", null);
        Assert.Equal(System.Net.HttpStatusCode.Conflict, late.StatusCode);
        await run.Turns(20);
        Assert.Single(run.VPilot.Sent);
    }

    [Fact]
    public async Task Without_the_plugin_a_callsign_in_use_is_said_and_nothing_is_offered()
    {
        await using var run = await Run.Start(on: false);
        await run.Host.Setup("tools", new { ticked = new[] { "msfs2024", "vpilot" } });
        run.Vatsim.Other = "XAMPLE1";
        await run.Filed();
        await run.Feed();
        await Until(async () => await run.Ask("connect") is { ValueKind: JsonValueKind.Object });
        var ask = await run.Ask("connect");
        Assert.Equal("XAMPLE1 is already online, flown by someone else", Text(ask, "title"));
        Assert.False(ask.GetProperty("anyway").GetBoolean());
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
        if (what == "plugin")
        {
            await run.Host.ConnectTurn();
            run.VPilot.Say(new VPilotState.None());
        }
        await run.Filed(route: what == "differs" ? "XAAAB XAAAF" : "XAAAB XAAAC XAAAD XAAAE", filed: what != "unfiled");
        await run.Turns(8);
        Assert.Empty(run.VPilot.Sent);
        Assert.Null(await run.Round("connect"));
        Assert.Equal(what != "switch", run.VPilot.Listening);
    }

    [Fact]
    public async Task A_sim_that_is_not_ready_is_asked_again_and_the_page_is_told()
    {
        await using var run = await Run.Start();
        run.VPilot.Answer = VPilotAnswer.SimNotReady;
        await run.Filed();
        await run.Turns(6);
        await Until(async () => Text(await run.Ask("connect"), "line").Contains("isn't ready"));
        Assert.Single(run.VPilot.Sent);
        var ask = await run.Ask("connect");
        Assert.Equal(("current", "wayPoint connects vPilot", true), (Text(ask, "state"), Text(ask, "title"), ask.GetProperty("said").GetBoolean()));
        run.VPilot.Answer = VPilotAnswer.Taken;
        for (var i = 0; i < 60 && run.VPilot.Sent.Count < 2; i++) await run.Turns(1);
        Assert.Equal(2, run.VPilot.Sent.Count);
        await run.Turns(60);
        Assert.Equal(2, run.VPilot.Sent.Count);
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
        await using var run = await Run.Start(store: f => failing = new Failing(QuickStore.Open(f.Db)));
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

    /// <summary>On the stand, with vPilot connected under this callsign and the countdown not begun.</summary>
    internal static async Task<Run> Landed(string callsign = "XAMPLE1", Func<TempFolder, WayPoint.Core.Recording.IFlightStore>? store = null)
    {
        // Nobody looks, so no countdown runs.
        var run = await Run.Start(watched: false, store: store);
        await run.Filed();
        await run.Fly();
        run.VPilot.Say(new VPilotState.Connected(callsign, "XTWN"));
        await run.Turns(1);
        return run;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Stop_for_tonight_disconnects_with_the_second_press_and_never_under_another_flight(bool flies)
    {
        var tools = new Tooling();
        await using var run = await Run.Start(watched: false, closing: tools.Parts);
        await ClosingHostTests.On(run.Host);
        await run.Filed();
        run.VPilot.Say(new VPilotState.Connected("XAMPLE1", "XTWN"));
        for (var i = 0; i < 10; i++) await run.Still();
        await run.Turns(1);

        await run.Host.Ok($"/api/flights/{run.Id}/tonight");
        await run.Host.PollClosing();
        await run.Turns(20);
        Assert.Empty(run.VPilot.Sent);
        var closing = (await run.Host.State()).GetProperty("closing");
        Assert.Equal(("asks", true), (Text(closing, "state"), closing.GetProperty("stays").GetProperty("disconnects").GetBoolean()));

        if (flies) await run.Sim(1450);
        var (status, _) = await run.Host.Post("/api/closing/now", new { round = closing.GetProperty("round").GetInt32() });
        Assert.Equal(flies ? System.Net.HttpStatusCode.Conflict : System.Net.HttpStatusCode.OK, status);
        if (!flies) await Until(() => Task.FromResult(run.VPilot.Sent.Count == 1));
        await run.Turns(20);
        await ClosingHostTests.Countdown(run.Host, tools, 20);
        Assert.Equal(flies ? [] : [new VPilotCommand(false)], run.VPilot.Sent);
        Assert.Equal(!flies, tools.Closer.Asked.Count > 0);
    }

    /// <summary>An updater that knows of a newer wayPoint and asks this host whether a flight is open.</summary>
    internal static async Task<WayPoint.Core.Updates.Updater> Newer(Host host, UpdaterTests.FakeSource source)
    {
        WayPoint.Core.Updates.Updater updater = new(source, new Out(), new(new(1, 0, 6), 1), () => host.Latest.FlightOpen, new ManualClock(), _ => { });
        await updater.LookAsync(true, CancellationToken.None);
        return updater;
    }

    private sealed class Out : WayPoint.Core.Updates.ILatestSource
    {
        public Task<WayPoint.Core.Updates.ProgramBuild?> ReadAsync(CancellationToken ct) => Task.FromResult<WayPoint.Core.Updates.ProgramBuild?>(new(new(1, 0, 7), 1));
    }

    private sealed class HeldLink : IClientLink
    {
        public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<ClientAnswer> Back { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ClientState State { get; set; } = new ClientState.Disconnected();
        public Action Changed { get; set; } = () => { };
        public int Speaks => 2;
        public Action<AtcSaid> Said { get; set; } = _ => { };
        public Func<string, bool> Allowed { get; set; } = _ => false;
        public void Listen(bool on) { }
        public Task<ClientAnswer> SendAsync(ClientCommand command, WayPoint.Core.Plugins.FlightRoles? flight, Func<bool> goesOut, CancellationToken ct)
        {
            Assert.True(goesOut() && !command.Connect);
            Asked.TrySetResult();
            return Back.Task;
        }
    }

    /// <summary>The pilot puts the flight away while the disconnect at its end is not answered.</summary>
    [Fact]
    public async Task An_update_waits_for_a_disconnect_that_is_still_out_after_Done()
    {
        HeldLink link = new();
        await using var run = await Run.Start(watched: false, client: link);
        await run.Filed();
        await run.Fly();
        link.State = new ClientState.Connected("XAMPLE1", "XTWN");
        run.Watch();
        var turn = Task.CompletedTask;
        for (var i = 0; i < 30 && !link.Asked.Task.IsCompleted; i++) await Task.WhenAny(turn = run.Turns(1), link.Asked.Task);
        Assert.True(link.Asked.Task.IsCompleted);
        await using var updater = await Newer(run.Host, new());
        await run.Host.Ok($"/api/flights/{run.Id}/done");
        Assert.Equal((true, WayPoint.Core.Updates.Updater.Result.FlightOpen), (run.Host.Latest.Flight!.Closed, updater.Install(() => { })));
        link.State = new ClientState.Disconnected();
        link.Back.SetResult(ClientAnswer.Taken);
        await turn;
        // The worker takes the answer after the turn that sent the command.
        await Until(() => Task.FromResult(!run.Host.Latest.Finishing));
        Assert.Equal(WayPoint.Core.Updates.Updater.Result.Started, updater.Install(() => { }));
    }

    private static async Task<bool> Disconnects(Run run) =>
        (await run.Host.State()).GetProperty("flight").TryGetProperty("disconnectsOnNext", out var on) && on.GetBoolean();

    [Fact]
    public async Task Fly_on_disconnects_the_callsign_once_after_it_is_saved_and_closes_the_flight()
    {
        await using var run = await Landed();
        Assert.True(await Disconnects(run));
        var after = await run.Host.Ok($"/api/flights/{run.Id}/next", new { disconnect = true });
        Assert.True(after.GetProperty("flight").GetProperty("closed").GetBoolean());
        Assert.NotNull(run.Used().Record!.DisconnectUsedAt);
        await Until(() => Task.FromResult(run.VPilot.Sent.Count == 1));
        Assert.Equal(new VPilotCommand(false), run.VPilot.Sent[0]);
        Assert.False(await Disconnects(run));
        await run.Host.Ok($"/api/flights/{run.Id}/next", new { disconnect = true });
        await run.Turns(20);
        Assert.Single(run.VPilot.Sent);
    }

    [Theory]
    [InlineData("other callsign")]
    [InlineData("switch off")]
    [InlineData("done")]
    [InlineData("not said")]
    public async Task Fly_on_leaves_VATSIM_alone_when_the_page_did_not_say_so_or_it_is_not_this_flight(string what)
    {
        await using var run = await Landed(what == "other callsign" ? "XOTHER9" : "XAMPLE1");
        if (what == "switch off") await run.Host.Setup("vpilot/connect", new { on = false });
        if (what == "done") await run.Host.Ok($"/api/flights/{run.Id}/done");
        Assert.Equal(what == "not said", await Disconnects(run));
        var after = await run.Host.Ok($"/api/flights/{run.Id}/next", new { disconnect = what != "not said" });
        Assert.True(after.GetProperty("flight").GetProperty("closed").GetBoolean());
        await run.Turns(8);
        Assert.Empty(run.VPilot.Sent);
        Assert.Null(run.Used().Record?.DisconnectUsedAt);
    }

    [Fact]
    public async Task Fly_on_sends_no_disconnect_it_cannot_save()
    {
        Failing? failing = null;
        await using var run = await Landed(store: f => failing = new Failing(QuickStore.Open(f.Db)));
        failing!.Fail = true;
        await run.Host.Ok($"/api/flights/{run.Id}/next", new { disconnect = true });
        await run.Turns(8);
        Assert.Empty(run.VPilot.Sent);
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
        foreach (var tool in Support.Programs.All) watch.Set(tool, null);
        await using var run = await Run.Start(starting: new(watch, new NotingStarter(), clock));
        await run.Host.Setup("tools", new { ticked = new[] { "activeSky", "msfs2024", "vpilot" } });
        await run.Host.Setup("starting", new { on = true });
        await run.Filed();
        for (var i = 0; i < 5; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(35));
            await run.Host.PollStarting();
        }
        // The last look's answers come after it: a look of the test's own takes them, as the worker's own look on the PC's clock did.
        await Until(async () =>
        {
            await run.Host.StartsAnswered();
            await run.Host.PollStarting();
            return await run.Ask("startRest") is { ValueKind: JsonValueKind.Object } ask && Text(ask, "state") == "current";
        });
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

    private sealed class Toasts : WayPoint.Core.Notifications.IToastSender
    {
        public readonly List<WayPoint.Core.Notifications.Toast> Shown = [];
        public bool Show(WayPoint.Core.Notifications.Toast toast)
        {
            Shown.Add(toast);
            return true;
        }
        public void Hide(string tag) { }
    }

    [Fact]
    public async Task A_message_is_on_the_page_and_in_a_notification_and_its_words_in_no_log_and_no_file()
    {
        using var folder = new TempFolder();
        await using (var run = await Run.Start(folder: folder))
        {
            await run.Filed();
            await run.Turns(1);
            var flight = async () => (await run.Host.State()).GetProperty("flight");
            var toasts = new Toasts();
            var unlocked = new ToastService(run.Host.Hub, () => new(), () => false, () => !run.Host.Lock.AnyUnlocked, _ => { }, (_, _) => Task.CompletedTask, _ => { }) { Sender = toasts };
            var locked = new Toasts();
            var behind = new ToastService(run.Host.Hub, () => new(), () => false, () => true, _ => { }, (_, _) => Task.CompletedTask, _ => { }) { Sender = locked };
            unlocked.Look(run.Host.Hub.Latest);
            behind.Look(run.Host.Hub.Latest);

            run.VPilot.Say(new AtcSaid(MessageKind.Private, "EDDF_APP", null, "secretwords one"));
            run.VPilot.Say(new AtcSaid(MessageKind.Radio, "EDDF_TWR", 20805, "XAMPLE1 secretwords two"));
            run.VPilot.Say(new AtcSaid(MessageKind.Pilot, "WPT102", null, "secretwords of a pilot"));
            run.VPilot.Say(new AtcSaid(MessageKind.Selcal, "EDGG_CTR", 36130));
            await Until(async () => (await flight()).TryGetProperty("messages", out var m) && m.GetArrayLength() == 3);
            var rows = (await flight()).GetProperty("messages").EnumerateArray()
                .Select(m => (Text(m, "kind"), Text(m, "from"), m.TryGetProperty("frequency", out var f) ? f.GetString() : null, m.TryGetProperty("text", out var t) ? t.GetString() : null));
            Assert.Equal([("selcal", "EDGG_CTR", "136.130", null), ("radio", "EDDF_TWR", "120.805", "XAMPLE1 secretwords two"), ("private", "EDDF_APP", null, "secretwords one")], rows);

            unlocked.Look(run.Host.Hub.Latest);
            Assert.Equal(["EDDF_APP is calling you", "EDDF_TWR on 120.805", "SELCAL from EDGG_CTR"], toasts.Shown.Where(t => t.Kind == WayPoint.Core.Notifications.ToastKind.AtcMessage).Select(t => t.Title).Order());
            var pilots = Assert.Single(toasts.Shown, t => t.Kind == WayPoint.Core.Notifications.ToastKind.PilotMessage);
            Assert.Equal(("WPT102", "secretwords of a pilot"), (pilots.Title, pilots.Body));
            behind.Look(run.Host.Hub.Latest);
            var one = Assert.Single(locked.Shown, t => t.Kind == WayPoint.Core.Notifications.ToastKind.AtcMessage);
            Assert.Equal(("3 messages are waiting", "Unlock wayPoint to read them."), (one.Title, one.Body));

            // Locked, their number is all that is told.
            var pin = Pins.NewPin();
            Assert.Equal(PinResult.Ok, (await run.Host.Lock.SetAsync(pin, null, null)).Result);
            run.Host.Lock.LockAll();
            run.Source.Hand.Advance(WayPoint.Core.NetworkClient.PilotMessages.OfAny);
            run.VPilot.Say(new AtcSaid(MessageKind.Pilot, "WPT103", null, "secretwords while locked"));
            // The pilot's message read before the lock is none of them.
            await Until(() => Task.FromResult(run.Host.Lock.Status(null).MessagesWaiting == 4));
            Assert.DoesNotContain("while locked", JsonSerializer.Serialize(run.Host.Hub.Latest, WayPoint.Core.Session.Snapshot.Json));
            var status = await run.Host.Http.GetFromJsonAsync<JsonElement>("/api/lock");
            var refused = await run.Host.Http.PostAsync($"/api/flights/{run.Id}/messages/clear", null);
            Assert.Equal(System.Net.HttpStatusCode.Unauthorized, refused.StatusCode);
            Assert.DoesNotContain("secretwords", await refused.Content.ReadAsStringAsync() + status.GetRawText());
            await run.Host.Lock.RemoveAsync(pin);
            await Until(() => Task.FromResult(run.Host.Hub.Latest.Flight!.Alerts!.Any(a => a.Title == "WPT103")));
            unlocked.Look(run.Host.Hub.Latest);
            Assert.Equal(["WPT102", "WPT103"], toasts.Shown.Where(t => t.Kind == WayPoint.Core.Notifications.ToastKind.PilotMessage).Select(t => t.Title));

            await run.Host.Ok($"/api/flights/{run.Id}/messages/clear");
            Assert.False((await flight()).TryGetProperty("messages", out _));
            run.VPilot.Say(new AtcSaid(MessageKind.Private, "EDDF_APP", null, "secretwords three"));
            await Until(async () => (await flight()).TryGetProperty("messages", out _));

            Assert.Equal(["An ATC message arrived (private).", "An ATC message arrived (on frequency).", "An ATC message arrived (SELCAL).", "An ATC message arrived (private)."],
                run.Host.Log.Where(l => l.Contains("ATC message")));
            Assert.Equal(2, run.Host.Log.Count(l => l == "A message of another pilot arrived."));
            foreach (var word in new[] { "secretwords", "WPT102", "WPT103", "EDDF_APP", "EDDF_TWR", "EDGG_CTR", "120.805", "20805" })
                Assert.DoesNotContain(run.Host.Log, l => l.Contains(word));
        }
        foreach (var file in Directory.GetFiles(folder.Path, "*", SearchOption.AllDirectories))
            Assert.DoesNotContain("secretwords", System.Text.Encoding.Latin1.GetString(await File.ReadAllBytesAsync(file)));
        await using var again = await Run.Start(folder: folder);
        Assert.DoesNotContain("messages\"", (await again.Host.State()).GetRawText());
    }

    [Fact]
    public async Task An_older_plugin_is_said_in_the_setup()
    {
        await using var run = await Run.Start();
        run.VPilot.Version = 1;
        await run.Filed();
        await run.Turns(1);
        Assert.True((await run.Host.Http.GetFromJsonAsync<JsonElement>("/api/setup")).GetProperty("vPilot").GetProperty("older").GetBoolean());
        run.VPilot.Say(new AtcSaid(MessageKind.Private, "EDDF_APP", null, "hello"));
        await run.Turns(1);
        Assert.False((await run.Host.State()).GetProperty("flight").TryGetProperty("messages", out _));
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
