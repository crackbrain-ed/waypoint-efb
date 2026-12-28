using System.Net.Http.Json;
using System.Net;
using System.Text.Json;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class VamsysRunTests
{
    internal static object Booking(string scenario = "vamsysVatsim") =>
        new { scenario, from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", callsign = "NOPE99", departureTime = "11:00" };

    /// <summary>The airline site, SimBrief and the VATSIM ID saved, and Pegasus ticked: without the tick no Pegasus ask is raised.</summary>
    internal static async Task SetUp(Host host, bool pegasus = true)
    {
        await host.Setup("scenarios", new { scenarios = new[] { "vamsysVatsim", "vamsysOffline", "justFly" } });
        await host.Setup("tools", new { ticked = pegasus ? new[] { "msfs2024", "gsx", "any2gsx", "activeSky", "vpilot", "pegasus" } : ["msfs2024", "gsx", "any2gsx", "activeSky", "vpilot"] });
        await host.Setup("simbrief", new { value = "example-pilot", from = "firstRun" });
        await host.Setup("vatsim", new { value = "9000001" });
        await host.Setup("airline", new { value = "airline.example" });
        await host.Setup("done", new { later = false });
        await host.Setup("vatsim/window", new { on = false });
        await host.Setup("vpilot/connect", new { on = false });
    }

    [Theory]
    [InlineData("vamsysVatsim")]
    [InlineData("vamsysOffline")]
    public async Task Start_opens_the_airline_page_once(string scenario)
    {
        await using var host = await Host.Start(new QuietSource());
        await SetUp(host);
        await host.Ok("/api/flights", Booking(scenario));
        Assert.Equal(["https://airline.example/"], host.Opener.Opened.Select(u => u.AbsoluteUri));
        Assert.True(host.Opener.LastWasAirline);
        Assert.Contains(host.Log, l => l == "Would open https://airline.example/");
        Assert.DoesNotContain("airline.example", (await host.State()).ToString());
    }

    [Fact]
    public async Task A_refused_start_opens_nothing()
    {
        await using var host = await Host.Start(new QuietSource());
        await SetUp(host);
        var (status, body) = await host.Post("/api/flights", new { scenario = "vamsysOffline", from = "bad", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00" });
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Empty(host.Opener.Opened);
        await host.Setup("airline/skip", new { });
        (status, body) = await host.Post("/api/flights", Booking());
        Assert.Equal((HttpStatusCode.Conflict, "setup-needed"), (status, body.Code()));
        Assert.Empty(host.Opener.Opened);
    }

    [Fact]
    public async Task The_booking_ask_names_the_flight_and_the_airline_plan_closes_it()
    {
        await using var host = await Host.Start(new QuietSource(), pages: new ScriptedPages());
        await SetUp(host);
        var id = (await host.Ok("/api/flights", Booking("vamsysOffline"))).GetProperty("flight").GetProperty("id").GetString()!;
        var state = await host.Until(Calls.ReadIdle);
        var ask = state.GetProperty("flight").GetProperty("asks").EnumerateArray().First(a => a.GetProperty("id").GetString() == "makePlan");
        Assert.Equal("Book your flight in vAMSYS", ask.GetProperty("title").GetString());
        Assert.StartsWith("Press Book it in vAMSYS. Pick your flight, set network Offline and SimBrief on, then press Create Booking there.", ask.GetProperty("line").GetString());
        // The callsign typed in the request is ignored.
        Assert.DoesNotContain("NOPE99", state.ToString());
    }

    [Fact]
    public async Task The_booking_ask_closes_when_the_airline_plan_is_made()
    {
        var source = new PumpedSource();
        source.Hand.Advance(Example().StartUtc - source.Hand.GetUtcNow());
        await using var host = await Host.Start(source);
        await SetUp(host);
        var id = (await host.Ok("/api/flights", Booking("vamsysOffline"))).GetProperty("flight").GetProperty("id").GetString()!;
        await host.Until(Calls.ReadIdle);
        await host.Ok($"/api/flights/{id}/plan/read", new { reason = "made" });
        var state = await host.Until(s => s.GetProperty("flight").Ask("makePlan") == "seen");
        Assert.NotEqual(JsonValueKind.Null, state.GetProperty("flight").GetProperty("plan").ValueKind);
    }

    [Fact]
    public async Task An_airline_start_keeps_the_remembered_callsign_in_the_file()
    {
        using var folder = new TempFolder();
        var replay = Path.Combine(folder.Path, "replay");
        Directory.CreateDirectory(replay);
        new WayPoint.Core.Aircraft.AircraftMemoryFile(replay, _ => { }).Update(new(new("Y-OTHR", "XTWN"), "ABC123", null));
        await using var host = await Host.Start(new QuietSource(), folder: folder);
        await SetUp(host);
        await host.Ok("/api/flights", Booking());
        var text = File.ReadAllText(Path.Combine(replay, "aircraft.json"));
        Assert.Contains("ABC123", text);
        Assert.DoesNotContain("NOPE99", text);
        Assert.Contains("X-EXMP", text);
    }

    [Fact]
    public async Task A_refused_airline_address_says_why_and_first_run_can_still_be_finished()
    {
        await using var host = await Host.Start(new QuietSource());
        await host.Setup("scenarios", new { scenarios = new[] { "vamsysVatsim", "justFly" } });
        var version = (await host.Http.GetFromJsonAsync<JsonElement>("/api/setup")).GetProperty("version").GetString();
        var (status, body) = await host.Post("/api/setup/airline", new { value = "nonsense", version });
        Assert.Equal((HttpStatusCode.BadRequest, "bad-airline-site"), (status, body.Code()));
        Assert.Equal("That is not a site address. Copy it from the address bar; it starts with https.", body.GetProperty("error").GetProperty("message").GetString());
        var setup = await host.Http.GetFromJsonAsync<JsonElement>("/api/setup");
        Assert.NotEqual("saved", setup.GetProperty("airline").GetString());
        await host.Setup("done", new { later = true });
    }

    [Fact]
    public async Task The_booking_page_and_the_filing_open_the_airline_site_over_http()
    {
        var source = new PumpedSource();
        source.Hand.Advance(Example().StartUtc - source.Hand.GetUtcNow());
        await using var host = await Host.Start(source);
        await SetUp(host);
        var id = (await host.Ok("/api/flights", Booking())).GetProperty("flight").GetProperty("id").GetString()!;
        await host.Until(Calls.ReadIdle);
        Assert.Single(host.Opener.Opened);
        await host.Ok($"/api/flights/{id}/plan/open");
        await host.Ok($"/api/flights/{id}/plan/read", new { reason = "made" });
        await host.Until(s => s.GetProperty("flight").Ask("submitFiling") == "current");
        await host.Ok($"/api/flights/{id}/filing/open");
        Assert.Equal(["https://airline.example/", "https://airline.example/", "https://airline.example/"], host.Opener.Opened.Select(u => u.AbsoluteUri));
    }

    /// <summary>Without a window for the booking the browser opens by a command queued behind Start: the answer to Start may come before it.</summary>
    private static async Task PageOpened(Host host)
    {
        for (var until = DateTime.UtcNow + Hung; host.Opener.Opened.Count == 0; await Task.Delay(10))
            if (DateTime.UtcNow > until) throw new TimeoutException($"The airline's page was not opened within {Hung.TotalSeconds:0} s of Start.");
    }

    internal sealed record Flown(string Id, JsonElement Flight, HashSet<string> Seen);

    /// <summary>
    /// The example flight fed one sample at a time, with Start after two seconds and "I've booked" right after it, until
    /// <paramref name="stop"/> says so from the asks seen ("id state") and the moment. "Refresh Pegasus" is closed by Done, unless wayPoint is at it.
    /// </summary>
    /// <param name="cruiseStep">From 300 to 2,700 s only every such sample is waited for, looked at and asked about; those between come in with it.</param>
    internal static async Task<Flown> Fly(Host host, PumpedSource source, string scenario, Func<HashSet<string>, double, bool> stop,
        Func<Task>? each = null, int cruiseStep = 1)
    {
        var fixture = Example();
        var sink = await source.Sink;
        var signals = fixture.Signals().ToList();
        var last = signals.OfType<SimSampled>().Last();
        signals.AddRange(Enumerable.Range(1, (int)(3700 - (last.At - fixture.StartUtc).TotalSeconds))
            .Select(s => (SimSignal)(last with { At = last.At.AddSeconds(s) })));

        var seen = new HashSet<string>();
        JsonElement flight = default;
        string? id = null;
        var seconds = 0;
        var doneRefresh = false;
        string? asked = null;
        var kept = new List<SimSignal>();
        foreach (var signal in signals)
        {
            var at = (signal.At - fixture.StartUtc).TotalSeconds;
            if (signal is SimSampled) seconds++;
            kept.Add(signal);
            if (cruiseStep > 1 && id is not null && at is > 300 and <= 2700 && (signal is not SimSampled || seconds % cruiseStep != 0)) continue;

            // The clock goes first: every sample of a step is then taken up at the same time, however busy the PC is.
            var ahead = signal.At - source.Hand.GetUtcNow();
            if (ahead > TimeSpan.Zero) source.Hand.Advance(ahead);
            foreach (var one in kept) sink.TryWrite(one);
            kept.Clear();
            if (signal is not SimSampled) continue;
            await host.SampleIn(signal.At);

            if (id is null)
            {
                if (seconds < 2) continue;
                id = (await host.Ok("/api/flights", Booking(scenario))).GetProperty("flight").GetProperty("id").GetString();
                await PageOpened(host);
                Assert.Single(host.Opener.Opened);
                await host.Until(Calls.ReadIdle);
                // Right after Start and before 100 s, or the tracking line is dropped.
                await host.PollLocal();
                await host.Ok($"/api/flights/{id}/plan/read", new { reason = "made" });
                await host.Until(s => s.GetProperty("flight").GetProperty("plan").ValueKind != JsonValueKind.Null);
                continue;
            }

            if (seconds % 5 == 0) await host.PollLocal();
            await host.PollNetwork();
            if (each is not null) await each();
            await host.Round();
            // The asks are read as a page reads them whenever one of them changed, and twice a minute whatever changed.
            var asks = string.Join(' ', host.Latest.Flight!.Asks!.Select(a => $"{a.Id} {a.State} {a.Window}"));
            if (asks == asked && seconds % 30 != 0)
            {
                if (stop(seen, at)) break;
                continue;
            }
            asked = asks;
            flight = (await host.State()).GetProperty("flight");
            foreach (var ask in flight.GetProperty("asks").EnumerateArray())
                seen.Add($"{ask.GetProperty("id").GetString()} {ask.GetProperty("state").GetString()}");
            // While wayPoint is at it itself the pilot has nothing to press, and it can close between this look and a press.
            if (!doneRefresh && flight.GetProperty("asks").EnumerateArray().Any(a => a.GetProperty("id").GetString() == "refreshPegasus"
                && a.GetProperty("state").GetString() == "current" && !(a.TryGetProperty("window", out var window) && window.GetString() == "working")))
            {
                await host.Ok($"/api/flights/{id}/asks/refreshPegasus/done");
                doneRefresh = true;
            }
            if (stop(seen, at)) break;
        }
        return new(id!, (await host.State()).GetProperty("flight"), seen);
    }

    internal static PumpedSource AtTheStart()
    {
        var source = new PumpedSource();
        source.Hand.Advance(Example().StartUtc - source.Hand.GetUtcNow());
        return source;
    }

    private static async Task Done(Host host, Flown flown)
    {
        Assert.False(flown.Flight.GetProperty("closed").GetBoolean());
        await host.Ok($"/api/flights/{flown.Id}/done");
        Assert.True((await host.State()).GetProperty("flight").GetProperty("closed").GetBoolean());
    }

    [Fact]
    public async Task Example_flight_on_vamsys_from_Start_to_Done()
    {
        var source = AtTheStart();
        await using var host = await Host.Start(source);
        await SetUp(host);

        var flown = await Fly(host, source, "vamsysVatsim", (asks, _) => asks.Contains("disconnect seen"));

        var wanted = new[]
        {
            "makePlan seen", "submitFiling seen", "startPegasus seen", "connect seen", "completePegasus seen", "disconnect seen",
            "refreshPegasus done",
        };
        Assert.True(!wanted.Except(flown.Seen).Any(), $"missing {string.Join(", ", wanted.Except(flown.Seen))}; seen {string.Join(", ", flown.Seen)}");
        Assert.Equal("completed", flown.Flight.GetProperty("status").GetString());
        Assert.Equal(
            ["tonights matches", "filing matches", "atOrigin matches", "aircraft matches", "callsign matches"],
            flown.Flight.GetProperty("checks").EnumerateArray().Select(c => $"{c.GetProperty("id").GetString()} {c.GetProperty("state").GetString()}"));
        await Done(host, flown);
    }

    [Fact]
    public async Task Example_flight_on_vamsys_offline_from_Start_to_Done()
    {
        var source = AtTheStart();
        await using var host = await Host.Start(source);
        await SetUp(host);

        var flown = await Fly(host, source, "vamsysOffline", (asks, _) => asks.Contains("completePegasus seen"));

        var wanted = new[] { "makePlan seen", "startPegasus seen", "completePegasus seen", "refreshPegasus done" };
        Assert.True(!wanted.Except(flown.Seen).Any(), $"missing {string.Join(", ", wanted.Except(flown.Seen))}; seen {string.Join(", ", flown.Seen)}");
        Assert.DoesNotContain(flown.Seen, a => a.Split(' ')[0] is "submitFiling" or "connect" or "disconnect");
        Assert.Equal("completed", flown.Flight.GetProperty("status").GetString());
        await Done(host, flown);
    }

    [Fact]
    public async Task A_flight_records_while_the_first_run_is_open_and_done_stores_it()
    {
        using var folder = new TempFolder();
        var source = AtTheStart();
        await using var host = await Host.Start(source, folder: folder);
        var sink = await source.Sink;
        foreach (var signal in Example().Signals())
        {
            if (signal.At > Example().StartUtc.AddSeconds(200)) break;
            var ahead = signal.At - source.Hand.GetUtcNow();
            if (ahead > TimeSpan.Zero) source.Hand.Advance(ahead);
            sink.TryWrite(signal);
        }
        var state = await host.Until(s => s.GetProperty("flight") is { ValueKind: JsonValueKind.Object } f && f.GetProperty("active").GetBoolean());
        var id = state.GetProperty("flight").GetProperty("id").GetString();
        Assert.False(state.GetProperty("setup").GetProperty("stored").GetBoolean());

        await host.Setup("done", new { later = true });

        var after = await host.Until(s => s.GetProperty("setup").GetProperty("stored").GetBoolean());
        Assert.Equal((id, true), (after.GetProperty("flight").GetProperty("id").GetString(), after.GetProperty("flight").GetProperty("active").GetBoolean()));
        Assert.True(new WayPoint.Core.Setup.JsonSettingsStore(Path.Combine(folder.Path, "replay"), _ => { }).Load()!.Stored);
    }
}
