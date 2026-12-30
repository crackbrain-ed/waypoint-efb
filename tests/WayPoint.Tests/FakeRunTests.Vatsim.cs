using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using WayPoint.Core.Sim;
using WayPoint.Core.Network;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class VatsimRouteTests
{
    private const string Cid = "9000001";
    internal static readonly object OnVatsim = new { scenario = "simbriefVatsim", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", callsign = "XMP123", departureTime = "11:00" };

    internal static async Task SetUp(Host host, string id = Cid)
    {
        await host.Setup("scenarios", new { scenarios = new[] { "simbriefVatsim", "justFly" } });
        await host.Setup("tools", new { ticked = new[] { "msfs2024", "gsx", "any2gsx", "activeSky", "vpilot" } });
        await host.Setup("simbrief", new { value = "example-pilot", from = "firstRun" });
        await host.Setup("vatsim", new { value = id });
        await host.Setup("done", new { later = false });
        await host.Setup("vatsim/window", new { on = false });
        await host.Setup("vpilot/connect", new { on = false });
    }

    [Fact]
    public async Task The_setup_routes_save_skip_and_refuse_without_reading_vatsim_or_logging_the_id()
    {
        await using var host = await Host.Start(new QuietSource());
        var version = (await host.Ok("/api/setup/vatsim/skip", new
        {
            version = System.Text.Json.Nodes.JsonNode.Parse(await host.Http.GetStringAsync("/api/setup"))!["version"]!.GetValue<string>(),
        })).GetProperty("version").GetString();

        var (status, body) = await host.Post("/api/setup/vatsim", new { value = "abc", version });
        Assert.Equal((HttpStatusCode.BadRequest, "bad-vatsim-id"), (status, body.Code()));
        Assert.Equal("Digits only: the number you sign in to VATSIM with.", body.GetProperty("error").GetProperty("message").GetString());
        (status, body) = await host.Post("/api/setup/vatsim", new { value = Cid, version = "old" });
        Assert.Equal((HttpStatusCode.Conflict, "setup-changed"), (status, body.Code()));
        Assert.Contains("\"vatsim\":\"skipped\"", await host.Http.GetStringAsync("/api/setup"));

        // Without the ID an online Start is refused and nothing is stored.
        await host.Setup("simbrief", new { value = "example-pilot", from = "firstRun" });
        (status, body) = await host.Post("/api/flights", OnVatsim);
        Assert.Equal((HttpStatusCode.Conflict, "setup-needed"), (status, body.Code()));
        Assert.Equal(JsonValueKind.Null, (await host.State()).GetProperty("flight").ValueKind);

        await host.Setup("vatsim", new { value = Cid });
        Assert.Equal("saved", (await host.State()).GetProperty("setup").GetProperty("vatsim").GetString());
        Assert.DoesNotContain(Cid, (await host.State()).ToString());
        await host.PollNetwork();
        Assert.Empty(host.Vatsim.Reads);
        Assert.DoesNotContain(host.Log, line => line.Contains(Cid));
    }

    [Fact]
    public async Task The_filing_routes_open_the_plans_link_and_refuse_the_rest()
    {
        await using var host = await Host.Start(new QuietSource());
        await SetUp(host);
        var (status, body) = await host.Post("/api/flights/x/filing/open");
        Assert.Equal((HttpStatusCode.NotFound, "no-flight"), (status, body.Code()));
        (status, body) = await host.Post("/api/flights/x/filing/read");
        Assert.Equal((HttpStatusCode.NotFound, "no-flight"), (status, body.Code()));

        var id = (await host.Ok("/api/flights", OnVatsim)).GetProperty("flight").GetProperty("id").GetString()!;
        await host.Until(Calls.ReadIdle);
        (status, body) = await host.Post($"/api/flights/{id}/filing/open");
        Assert.Equal((HttpStatusCode.NotFound, "no-ask"), (status, body.Code()));
        await host.PlanMade(id);
        await host.Ok($"/api/flights/{id}/plan/read", new { reason = "made" });
        await host.Until(s => s.GetProperty("flight").Ask("submitFiling") == "current");

        await host.Ok($"/api/flights/{id}/filing/open");
        Assert.Equal("my.vatsim.net", host.Opener.Opened.Last().Host);
        Assert.DoesNotContain(host.Log, line => line.Contains("raw=invented"));
        using var read = await host.Http.PostAsync($"/api/flights/{id}/filing/read", null);
        Assert.Equal(HttpStatusCode.Accepted, read.StatusCode);
        Assert.DoesNotContain("my.vatsim.net", (await host.State()).ToString());

        await host.Ok($"/api/flights/{id}/asks/submitFiling/skip");
        (status, body) = await host.Post($"/api/flights/{id}/filing/open");
        Assert.Equal((HttpStatusCode.Conflict, "ask-closed"), (status, body.Code()));
    }

    [Fact]
    public async Task An_offline_flight_has_no_filing_to_check_and_reads_nothing()
    {
        await using var host = await Host.Start(new QuietSource());
        await SetUp(host);
        var id = (await host.Ok("/api/flights", Calls.Offline)).GetProperty("flight").GetProperty("id").GetString()!;
        var (status, body) = await host.Post($"/api/flights/{id}/filing/read");
        Assert.Equal((HttpStatusCode.Conflict, "not-online-flight"), (status, body.Code()));
        await host.PollNetwork();
        Assert.Empty(host.Vatsim.Reads);
    }
}

/// <summary>VATSIM by hand: what was asked, and a feed that answers when the test lets it.</summary>
internal sealed class HandVatsim : INetworkSource
{
    public System.Collections.Concurrent.ConcurrentQueue<string> Reads { get; } = new();
    public bool Refuse { get; set; }
    public TaskCompletionSource? Hold { get; set; }

    public async Task<NetworkRead<NetworkFeed>> ReadFeedAsync(Core.Setup.MemberId? id, CancellationToken ct)
    {
        Reads.Enqueue("feed");
        if (Hold is { } hold) await hold.Task.WaitAsync(ct);
        return Refuse ? new NetworkRead<NetworkFeed>.NoAnswer(NoAnswerReason.Refused)
            : new NetworkRead<NetworkFeed>.Got(new(DateTimeOffset.UtcNow, [new(Cid, "XAMPLE1", null, null, null)], [], []), DateTimeOffset.UtcNow);
    }

    public Task<NetworkRead<AtisList>> ReadAtisAsync(CancellationToken ct)
    {
        Reads.Enqueue("atis");
        return Task.FromResult<NetworkRead<AtisList>>(new NetworkRead<AtisList>.Got(new([]), DateTimeOffset.UtcNow));
    }

    public Task<NetworkRead<FilingList>> ReadFilingsAsync(Core.Setup.MemberId id, CancellationToken ct)
    {
        Reads.Enqueue("filings");
        return Task.FromResult<NetworkRead<FilingList>>(new NetworkRead<FilingList>.Got(new([]), DateTimeOffset.UtcNow));
    }

    private const string Cid = "9000001";
}

public sealed class VatsimWorkerTests
{
    [Fact]
    public async Task A_refused_feed_is_the_last_read_of_its_round()
    {
        var vatsim = new HandVatsim { Refuse = true };
        await using var host = await Host.Start(new QuietSource(), vatsim: vatsim);
        await VatsimRouteTests.SetUp(host);
        await host.Ok("/api/flights", VatsimRouteTests.OnVatsim);
        await host.PollNetwork();
        Assert.Equal(["feed"], vatsim.Reads.Distinct());
    }

    [Fact]
    public async Task A_round_under_way_is_given_up_by_a_cancel_and_the_next_flight_can_read()
    {
        var vatsim = new HandVatsim { Hold = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var source = new PumpedSource();
        await using var host = await Host.Start(source, vatsim: vatsim);
        await VatsimRouteTests.SetUp(host);
        var id = (await host.Ok("/api/flights", VatsimRouteTests.OnVatsim)).GetProperty("flight").GetProperty("id").GetString();
        var reading = host.PollNetwork();
        for (var tries = 0; vatsim.Reads.IsEmpty; tries++)
        {
            Assert.True(tries < 500, "nothing was read");
            await Task.Delay(10);
        }

        await host.Ok($"/api/flights/{id}/cancel");
        // The feed is held: only the cancel can end this round.
        await reading.WaitAsync(Hung);
        await Task.Delay(100);
        Assert.Equal(["feed"], vatsim.Reads);

        vatsim.Hold = null;
        await host.Ok("/api/flights", VatsimRouteTests.OnVatsim);
        source.Hand.Advance(NetworkPace.Round);
        for (var tries = 0; !vatsim.Reads.Contains("atis"); tries++)
        {
            Assert.True(tries < 100, "VATSIM was not read again");
            await host.PollNetwork();
            await Task.Delay(10);
        }
    }

    [Fact]
    public async Task An_answer_for_an_ID_changed_while_it_was_read_is_dropped()
    {
        var vatsim = new HandVatsim { Hold = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var host = await Host.Start(new QuietSource(), vatsim: vatsim);
        await VatsimRouteTests.SetUp(host);
        await host.Ok("/api/flights", VatsimRouteTests.OnVatsim);
        var reading = host.PollNetwork();
        // The worker's own tick may have started the read before this one.
        for (var tries = 0; vatsim.Reads.IsEmpty; tries++)
        {
            Assert.True(tries < 500, "nothing was read");
            await Task.Delay(10);
        }
        await host.Setup("vatsim", new { value = "9000002" });
        vatsim.Hold.SetResult();
        await reading;
        await Task.Delay(200);
        Assert.Equal("unknown", (await host.State()).GetProperty("flight").GetProperty("network").GetProperty("state").GetString());
    }
}

/// <summary>A sim the test writes into by hand, on a clock only the test moves.</summary>
internal sealed class PumpedSource : ISimSource
{
    private readonly TaskCompletionSource<ChannelWriter<SimSignal>> _sink = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ManualClock Hand { get; } = new();
    public SimSourceKind Kind => SimSourceKind.Replay;
    public TimeProvider Clock => Hand;
    public Task<ChannelWriter<SimSignal>> Sink => _sink.Task;
    /// <summary>It does not end when it is told to, as a call into the sim that never returns.</summary>
    public bool Hangs { get; set; }

    public async Task RunAsync(ChannelWriter<SimSignal> sink, CancellationToken ct)
    {
        _sink.TrySetResult(sink);
        try { await Task.Delay(Timeout.Infinite, ct); }
        catch (OperationCanceledException) when (Hangs) { await Task.Delay(Timeout.Infinite, CancellationToken.None); }
    }
}

public sealed class VatsimFlightTests
{
    [Fact]
    public async Task Example_flight_on_vatsim_from_Start_to_Done()
    {
        var source = new PumpedSource();
        var fixture = Example();
        source.Hand.Advance(fixture.StartUtc - source.Hand.GetUtcNow());
        await using var host = await Host.Start(source);
        await VatsimRouteTests.SetUp(host);
        var sink = await source.Sink;

        var signals = fixture.Signals().ToList();
        var last = signals.OfType<SimSampled>().Last();
        signals.AddRange(Enumerable.Range(1, (int)(3700 - (last.At - fixture.StartUtc).TotalSeconds))
            .Select(s => (SimSignal)(last with { At = last.At.AddSeconds(s) })));

        var seen = new HashSet<string>();
        JsonElement flight = default;
        string? id = null;
        string? asked = null;
        var seconds = 0;
        foreach (var signal in signals)
        {
            var ahead = signal.At - source.Hand.GetUtcNow();
            if (ahead > TimeSpan.Zero) source.Hand.Advance(ahead);
            sink.TryWrite(signal);
            if (signal is not SimSampled) continue;
            // The sample has to be in before anything else is asked of the worker.
            // Not Calls.Until: its pause between looks would make an hour of flight take minutes.
            await host.SampleIn(signal.At);
            seconds++;

            if (id is null)
            {
                if (seconds < 2) continue;
                id = (await host.Ok("/api/flights", new { scenario = "simbriefVatsim", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", callsign = "XMP123", departureTime = "11:00" }))
                    .GetProperty("flight").GetProperty("id").GetString();
                await host.Until(Calls.ReadIdle);
                // In the running program Any2GSX has answered within a second of Start, before the plan is picked.
                await host.PollLocal();
                await host.PlanMade(id!);
                Assert.Contains("\"title\":\"Generate the plan\"", (await host.State()).GetProperty("flight").GetRawText());
                await host.Ok($"/api/flights/{id}/plan/read", new { reason = "made" });
                await host.Until(s => s.GetProperty("flight").GetProperty("plan").ValueKind != JsonValueKind.Null);
                continue;
            }

            if (seconds % 5 == 0) await host.PollLocal();
            await host.PollNetwork();
            await host.Round();
            // Read as a page reads it whenever something of what is noted here changed, and twice a minute whatever changed.
            var latest = host.Latest.Flight!;
            var now = $"{string.Join(' ', latest.Asks!.Select(a => $"{a.Id} {a.State}"))} {latest.Network!.State} {latest.Network.Briefing} {latest.Network.Arrival?.Atis.State} {latest.Stages.Count > 0}";
            if (now == asked && seconds % 30 != 0) continue;
            asked = now;
            flight = (await host.State()).GetProperty("flight");
            foreach (var ask in flight.GetProperty("asks").EnumerateArray())
                seen.Add($"{ask.GetProperty("id").GetString()} {ask.GetProperty("state").GetString()}");
            var network = flight.GetProperty("network");
            seen.Add($"badge {network.GetProperty("state").GetString()}");
            if (network.GetProperty("briefing").GetBoolean()) seen.Add("briefing");
            if (flight.GetProperty("stages").GetArrayLength() > 0
                && network.GetProperty("arrival").GetProperty("atis").GetProperty("state").GetString() == "online")
                seen.Add("arrival atis");
            if (seen.Contains("disconnect seen")) break;
        }

        var wanted = new[]
        {
            "submitFiling current", "submitFiling seen", "connect current", "connect seen", "disconnect current", "disconnect seen",
            "badge notConnected", "badge online", "briefing", "arrival atis",
        };
        Assert.True(!wanted.Except(seen).Any(), $"missing {string.Join(", ", wanted.Except(seen))} at {seconds} s; seen {string.Join(", ", seen)}");
        Assert.Equal("completed", flight.GetProperty("status").GetString());
        Assert.Equal(
            ["tonights matches", "filing matches", "atOrigin matches", "callsign matches"],
            flight.GetProperty("checks").EnumerateArray().Select(c => $"{c.GetProperty("id").GetString()} {c.GetProperty("state").GetString()}"));

        var debrief = await host.Http.GetFromJsonAsync<JsonElement>($"/api/flights/{id}/debrief");
        Assert.Equal(JsonValueKind.String, debrief.GetProperty("figures").GetProperty("onBlocksAt").ValueKind);
        await host.Ok($"/api/flights/{id}/done");
        var reads = host.Vatsim.Reads.Count;
        source.Hand.Advance(TimeSpan.FromSeconds(120));
        await host.PollNetwork();
        Assert.Equal(reads, host.Vatsim.Reads.Count);
        // Filings are read only while one is awaited: a handful, never one a round.
        Assert.InRange(host.Vatsim.Reads.Count(r => r.Kind == "filings"), 1, 5);
        Assert.DoesNotContain(host.Log, line => line.Contains("9000001"));
    }
}

public sealed class VatsimHostRunTests
{
    /// <summary>At 60x only what does not depend on a 20 s window is looked at.</summary>
    [Fact]
    public async Task A_replay_at_60x_sees_the_filing_and_the_disconnect_and_stops_reading_at_Done()
    {
        // The replay and the worker's rounds on one quick clock: as many seconds of the flight between two rounds as in the program at 60x.
        var clock = new QuickClock();
        // It stands twice until the test has seen what the rounds are to find: the filing, made at 10:00:40 and no longer read for once the
        // first engine runs at 10:02:00, and the ask to disconnect, raised 10 min after parking while VATSIM still has the pilot, until 11:00:00.
        var source = new GatedSource(60, real: clock, stands: [110, 3590]);
        await using var host = await Host.Start(source, rounds: clock);
        await VatsimRouteTests.SetUp(host);
        var id = (await host.Ok("/api/flights", new { scenario = "simbriefVatsim", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", callsign = "XMP123", departureTime = "11:00" }))
            .GetProperty("flight").GetProperty("id").GetString()!;
        await host.Until(Calls.ReadIdle);
        await host.PlanMade(id);
        await host.Ok($"/api/flights/{id}/plan/read", new { reason = "made" });
        // The replay loads its flight 2 s in, which gives up a read still under way: the plan has to be there before.
        await host.Until(s => s.GetProperty("flight").GetProperty("plan").ValueKind != JsonValueKind.Null);
        source.Release();

        await host.SeenBeforeGoingOn(source, "the filing", s => s.GetProperty("flight").Ask("submitFiling") == "seen");
        await host.SeenBeforeGoingOn(source, "the ask to disconnect", s => s.GetProperty("flight").Ask("disconnect") != "none", 150);
        await host.Until(s => s.GetProperty("flight").Ask("disconnect") == "seen", 150);
        await host.Ok($"/api/flights/{id}/done");
        await QuickClock.Passes(0.5);
        var (reads, from) = (host.Vatsim.Reads.Count, source.Clock.GetUtcNow());
        await QuickClock.Passes(2.5);
        // However few rounds of the worker's own a busy PC let through: a read is due by now, and one more round makes none.
        Assert.True(source.Clock.GetUtcNow() - from >= NetworkPace.Round, "no read was due yet");
        await host.PollNetwork();
        Assert.Equal(reads, host.Vatsim.Reads.Count);
    }
}
