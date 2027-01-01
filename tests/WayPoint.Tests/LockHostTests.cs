using WayPoint.Tests.Plugins;
using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using WayPoint.Core.Closing;
using WayPoint.Core.Lock;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Stages;
using WayPoint.Core.Replay;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public class LockHostTests
{
    private static readonly string Pin = Pins.NewPin();
    private static readonly string Other = Different(Pin);
    private static readonly string Third = Different(Pin, Other);
    private static readonly string Fourth = Different(Pin, Other, Third);
    private static string Different(params string[] used) { string p; do p = Pins.NewPin(); while (used.Contains(p)); return p; }

    private static async Task<HttpResponseMessage> Send(Host host, HttpMethod method, string path, string? token, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (token is not null) request.Headers.Add("X-WayPoint-Token", token);
        if (body is not null) request.Content = JsonContent.Create(body);
        return await host.Http.SendAsync(request);
    }

    internal static async Task<string> Unlock(Host host, string? pin = null)
    {
        pin ??= Pin;
        using var response = await Send(host, HttpMethod.Post, "/api/lock/unlock", null, new { pin });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
    }

    /// <summary>A host with a flight and a saved setup, then a PIN set and every screen locked.</summary>
    private static async Task<Host> Locked(ISimSource? source = null, TempFolder? folder = null, string webRoot = "none", int history = 0)
    {
        var host = await Host.Start(source ?? new InterruptedSource(), webRoot, folder: folder, history: history);
        await host.Setup("simbrief", new { value = "example-pilot", from = "firstRun" });
        await host.Setup("vatsim", new { value = NetFacts.Cid });
        await host.Until(s => s.GetProperty("flight").ValueKind != JsonValueKind.Null);
        Assert.Equal(PinResult.Ok, (await host.Lock.SetAsync(Pin, null, null)).Result);
        host.Lock.LockAll();
        return host;
    }

    private static async Task<(List<string> Texts, WebSocketCloseStatus? Close)> Drain(ClientWebSocket socket, Func<string, bool>? stopAt = null)
    {
        var texts = new List<string>();
        var buffer = new byte[65536];
        using var timeout = new CancellationTokenSource(Hung);
        while (true)
        {
            using var message = new MemoryStream();
            WebSocketReceiveResult part;
            do
            {
                part = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
                message.Write(buffer, 0, part.Count);
            } while (!part.EndOfMessage);
            if (part.MessageType == WebSocketMessageType.Close)
            {
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", timeout.Token);
                return (texts, socket.CloseStatus);
            }
            var text = Encoding.UTF8.GetString(message.ToArray());
            texts.Add(text);
            if (stopAt?.Invoke(text) == true) return (texts, null);
        }
    }

    private static async Task<ClientWebSocket> Open(Host host, string? token)
    {
        var socket = new ClientWebSocket();
        if (token is not null) { socket.Options.AddSubProtocol("waypoint"); socket.Options.AddSubProtocol(token); }
        await socket.ConnectAsync(new Uri($"ws://{host.Address.Authority}/ws"), CancellationToken.None);
        return socket;
    }

    private static bool IsLockMessage(string text) => text.StartsWith("{\"lock\"", StringComparison.Ordinal);

    /// <summary>What a scan of the fixture packages finds: every registration, known type, livery name and airline.</summary>
    private static List<string> Scanned()
    {
        var read = new WayPoint.Core.Aircraft.FixtureAircraft(Path.Combine(AppContext.BaseDirectory, "fixtures", "packages")).Read(CancellationToken.None);
        var table = Plugins.SimBriefPlugged.Types;
        var registrations = read.Liveries.Select(l => l.Registration).ToList();
        Assert.Equal(["X-EXMP", "X-EXMQ", "X-EXMR"], registrations.Order());
        var types = read.Liveries.Select(l => table.CodeFor(l.Model)).OfType<string>().Distinct().ToList();
        Assert.Contains("XTWN", types);
        var names = read.Liveries.SelectMany(l => new[] { l.Livery, l.Airline }).OfType<string>().Distinct().ToList();
        Assert.Contains("Example Airways 2026", names);
        return [.. registrations, .. types, .. names];
    }

    /// <summary>Every mapped route and method with no token, a made-up one and an expired one: refused, and no secret in any body.</summary>
    internal static async Task RefusedEverywhere(Host host, string? flightId, string expired, IReadOnlyCollection<string> secrets)
    {
        var open = new Dictionary<string, List<string?>>();
        foreach (var (pattern, methods) in host.Routes())
        {
            var path = pattern.Replace("{id}", flightId ?? "none").Replace("{ask}", "connect");
            foreach (var method in methods.Length == 0 ? ["GET"] : methods)
                foreach (var token in new string?[] { null, "made-up-token", expired })
                {
                    using var response = await Send(host, new HttpMethod(method), path, token, method == "POST" ? new { pin = "00000000" } : null);
                    var text = await response.Content.ReadAsStringAsync();
                    // Every body is searched, the open routes' too.
                    foreach (var secret in secrets) Assert.DoesNotContain(secret, text);
                    if (response.StatusCode != HttpStatusCode.Unauthorized)
                    {
                        var key = $"{method} {pattern}";
                        if (!open.TryGetValue(key, out var tokens)) open[key] = tokens = [];
                        tokens.Add(token);
                        continue;
                    }
                    Assert.Contains("\"code\":\"locked\"", text);
                }
        }
        // The tablet's small app may ask whether wayPoint runs, with an empty answer, and for its cards, which only the sim's pages get.
        Assert.Equal(["GET /api/lock", "GET /tablet/cards", "GET /tablet/here", "POST /api/lock/unlock"], open.Keys.Order(StringComparer.Ordinal).ToList());
        Assert.Empty(await host.Http.GetStringAsync("/tablet/here"));
        // An open route is open for every one of the three callers, never for one of them only.
        Assert.All(open.Values, tokens => Assert.Equal(3, tokens.Count));

        // Unmapped paths and HEAD are refused too.
        foreach (var (method, path) in new[] { ("GET", "/api/nothing-here"), ("POST", "/api/state/x"), ("HEAD", "/api/state"), ("HEAD", "/api/setup") })
        {
            using var response = await Send(host, new HttpMethod(method), path, null);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        // The status says exactly five things.
        var status = await host.Http.GetFromJsonAsync<JsonElement>("/api/lock");
        Assert.Equal(["asksWaiting", "here", "locked", "pinSet", "waitSeconds"], status.EnumerateObject().Select(p => p.Name).Order().ToArray());
        Assert.Equal("pc", status.GetProperty("here").GetString());
        Assert.True(status.GetProperty("locked").GetBoolean());
    }

    internal static async Task<string> Visible(Host host, string token, params string[] paths)
    {
        var visible = new StringBuilder();
        foreach (var path in paths)
        {
            using var shown = await Send(host, HttpMethod.Get, path, token);
            visible.Append(await shown.Content.ReadAsStringAsync());
        }
        return visible.ToString();
    }

    private static async Task<string> OfferText(Host host)
    {
        var state = await host.Until(s => s.TryGetProperty("offer", out var o) && o.ValueKind == JsonValueKind.Object && o.GetProperty("scan").GetString() == "read");
        return state.GetProperty("offer").GetRawText();
    }

    [Fact]
    public async Task Starting_goes_on_while_locked_and_only_the_ask_count_is_told()
    {
        var starter = new NotingStarter();
        var clock = new ManualClock();
        await using var host = await Host.Start(new QuietSource(), starting: new(new SteppedWatch(), starter, clock));
        await host.Setup("tools", new { ticked = new[] { "msfs2024", "activeSky" } });
        await host.Ok("/api/flights", new { scenario = "justFly", from = "XEXA" });
        Assert.Equal(PinResult.Ok, (await host.Lock.SetAsync(Pin, null, null)).Result);
        clock.Advance(TimeSpan.FromSeconds(1));
        await host.PollStarting();
        await host.StartsAnswered();
        Assert.Equal([ProgramId.ActiveSky], starter.Asked);
        using var state = await Send(host, HttpMethod.Get, "/api/state", null);
        Assert.Equal(HttpStatusCode.Unauthorized, state.StatusCode);
        Assert.DoesNotContain("starting", await state.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Closing_goes_on_while_locked_and_nothing_of_it_is_told()
    {
        var tools = new Tooling();
        tools.Closer.Answer = tool => new(CloseResult.LeftOpen, LeftOpen.StillOpen);
        await using var host = await Host.Start(new QuietSource(), closing: tools.Parts);
        await ClosingHostTests.On(host);
        await ClosingHostTests.Gone(host, tools);
        Assert.Equal(PinResult.Ok, (await host.Lock.SetAsync(Pin, null, null)).Result);
        string[] secrets = ["\"closing\"", "countdown", "secondsLeft", "leftOpen", "stillOpen", "activeSky", "ExampleTools"];
        // Control: unlocked, the view's fields and ids are there; the reason is, once a round is over. No path ever is.
        var token = await Unlock(host);
        var round = 0;
        async Task<string> Seen(params string[] paths)
        {
            var text = "";
            foreach (var path in paths)
            {
                using var response = await Send(host, HttpMethod.Get, path, token);
                text += await response.Content.ReadAsStringAsync();
            }
            return text;
        }
        var counting = await Seen("/api/state", "/api/setup");
        foreach (var secret in new[] { "\"closing\"", "countdown", "secondsLeft", "activeSky" }) Assert.Contains(secret, counting);
        Assert.DoesNotContain("ExampleTools", counting);
        round = JsonDocument.Parse(await Seen("/api/state")).RootElement.GetProperty("closing").GetProperty("round").GetInt32();
        var settings = File.ReadAllText(Path.Combine(host.DataFolder, "replay", "settings.json"));
        host.Lock.LockAll();

        foreach (var (path, body) in new (string, object)[]
        {
            ("/api/setup/closing", new { on = false }), ("/api/setup/closing/tool", new { id = "activeSky", close = false }),
            ("/api/closing/keep", new { round }), ("/api/closing/now", new { round }), ("/api/flights/f1/tonight", new { }),
            ("/api/flights/f1/end-question/send", new { }), ("/api/flights/f1/end-question/no-report", new { }), ("/api/flights/f1/end-question/later", new { }), ("/api/flights/f1/end-question/disconnect", new { }),
            ("/api/flights/f1/vpilot/stay", new { }), ("/api/setup/vpilot/disconnect-after", new { value = "after30" }),
            ("/api/flights/f1/end-correction", new { end = "arrived" }), ("/api/flights/f1/end-correction/undo", new { }),
        })
        {
            using var refused = await Send(host, HttpMethod.Post, path, null, body);
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        }
        Assert.Equal(settings, File.ReadAllText(Path.Combine(host.DataFolder, "replay", "settings.json")));
        var status = await host.Http.GetFromJsonAsync<JsonElement>("/api/lock");
        Assert.Equal(5, status.EnumerateObject().Count());

        await ClosingHostTests.Countdown(host, tools);
        Assert.NotEmpty(tools.Closer.Asked);
        token = await Unlock(host);
        var left = await Seen("/api/state");
        foreach (var secret in new[] { "leftOpen", "stillOpen" }) Assert.Contains(secret, left);
        Assert.DoesNotContain("ExampleTools", left);
        host.Lock.LockAll();
        var expired = await Unlock(host);
        host.LockClock.Advance(TimeSpan.FromMinutes(16));
        await RefusedEverywhere(host, null, expired, secrets);
    }

    [Fact]
    public async Task Every_mapped_route_is_refused_while_locked()
    {
        // A flight with a plan read: ICAO codes, callsign, registration and an open ask are all in the state.
        await using var host = await Host.Start(new QuietSource());
        await VatsimRouteTests.SetUp(host);
        var scanned = Scanned();
        var offered = await OfferText(host);
        var flight = (await host.Ok("/api/flights", VatsimRouteTests.OnVatsim))
            .GetProperty("flight").GetProperty("id").GetString()!;
        await host.Until(Calls.ReadIdle);
        await host.PlanMade(flight);
        await host.Ok($"/api/flights/{flight}/plan/read", new { reason = "made" });
        await host.Until(s => s.GetProperty("flight").Ask("submitFiling") == "current");
        Assert.Equal(PinResult.Ok, (await host.Lock.SetAsync(Pin, null, null)).Result);
        string[] secrets = [flight, "example-pilot", "9000001", "XEXA", "XEXB", "XAMPLE1", "XX-EXA", "X-EXMP", "XTWN", "XMP123", "11:00", .. scanned];
        // Control: every secret is really in what an unlocked caller gets, so a search for it can fail.
        var unlockedToken = await Unlock(host);
        var visible = offered + await Visible(host, unlockedToken, "/api/state", "/api/setup");
        foreach (var secret in secrets) Assert.Contains(secret, visible);
        // The flight's own values, so that the controls do not pass on the offer or the plan alone.
        using var openState = await Send(host, HttpMethod.Get, "/api/state", unlockedToken);
        var values = (await openState.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("flight").GetProperty("values");
        Assert.Equal("X-EXMP", values.GetProperty("registration").GetProperty("value").GetString());
        Assert.Equal("XTWN", values.GetProperty("aircraftType").GetProperty("value").GetString());
        Assert.Equal("XMP123", values.GetProperty("callsign").GetProperty("value").GetString());
        Assert.EndsWith("T11:00:00Z", values.GetProperty("departureTime").GetProperty("value").GetString());
        host.Lock.LockAll();
        // The ask is open, so the locked card counts it (and only the count, no title).
        var counted = await host.Http.GetFromJsonAsync<JsonElement>("/api/lock");
        Assert.True(counted.GetProperty("asksWaiting").GetInt32() >= 1);

        var expired = await Unlock(host);
        host.LockClock.Advance(TimeSpan.FromMinutes(16));
        await RefusedEverywhere(host, flight, expired, secrets);
        // The cancel route was among them: the flight is still there.
        Assert.Equal(flight, (await UnlockedState(host)).GetProperty("flight").GetProperty("id").GetString());
    }

    [Fact]
    public async Task The_logbook_is_refused_while_locked()
    {
        using var folder = new TempFolder();
        using (var store = QuickStore.Open(folder.Db))
        {
            DebriefSessionTests.Store(store, "a", 1, source: "replay");
            store.SavePlan("a", new("1", null, At(0), At(0), Plans.Text("matching.json")));
        }
        await using var host = await Host.Start(new QuietSource(), store: _ => QuickStore.Open(folder.Db));
        Assert.Equal(PinResult.Ok, (await host.Lock.SetAsync(Pin, null, null)).Result);
        string[] secrets = ["XEXA", "XX-EXA", "insights 1"];
        var token = await Unlock(host);
        var visible = await Visible(host, token, "/api/insights");
        foreach (var secret in secrets) Assert.Contains(secret, visible);
        host.Lock.LockAll();

        var expired = await Unlock(host);
        host.LockClock.Advance(TimeSpan.FromMinutes(16));
        await RefusedEverywhere(host, "a", expired, secrets);
    }

    [Fact]
    public async Task The_imported_history_is_refused_while_locked()
    {
        using var folder = new TempFolder();
        using (var store = QuickStore.Open(folder.Db))
            store.SaveImported("replay", "VATSIM", [new("s1", "XKHIS77", At(0), At(3600), "XKHA", "XKHB")], At(4000));
        await using var host = await Host.Start(new QuietSource(), store: _ => QuickStore.Open(folder.Db));
        await host.Setup("vatsim", new { value = NetFacts.Cid });
        Assert.Equal(PinResult.Ok, (await host.Lock.SetAsync(Pin, null, null)).Result);
        string[] secrets = ["XKHA", "XKHB"];
        var token = await Unlock(host);
        Assert.Contains("\"kept\":{", await Visible(host, token, "/api/history"));
        var visible = await Visible(host, token, "/api/insights");
        foreach (var secret in secrets) Assert.Contains(secret, visible);
        host.Lock.LockAll();

        var expired = await Unlock(host);
        host.LockClock.Advance(TimeSpan.FromMinutes(16));
        await RefusedEverywhere(host, null, expired, [.. secrets, "\"kept\""]);
    }

    [Fact]
    public async Task What_a_cancel_keeps_and_the_suggested_From_are_refused_while_locked()
    {
        using var folder = new TempFolder();
        // A finished flight with a stop position and nothing to compare it with: its typed To is the suggested From.
        using (var store = QuickStore.Open(folder.Db))
        {
            var at = new DateTimeOffset(2026, 1, 9, 18, 0, 0, TimeSpan.Zero);
            var flown = new StoredFlight
            {
                Id = "flown-before", Source = "replay", Status = FlightStatus.Completed, StartedAt = at, EndedAt = at.AddHours(2),
                Start = new StartInfo("justFly", "XEXA", "XQZW", at),
            };
            flown.State.Detector = new DetectorState { Latitude = 10, Longitude = 10, LastAt = flown.EndedAt, Stage = FlightStage.OnStand };
            store.Save(new FlightBatch(flown, [], [], []));
        }
        await using var host = await Host.Start(new QuietSource(), folder: folder);
        await VatsimRouteTests.SetUp(host);
        var offered = await host.Until(s => s.GetProperty("offer").ValueKind == JsonValueKind.Object
            && s.GetProperty("offer").GetProperty("from").ValueKind == JsonValueKind.Object);
        Assert.Equal("XQZW", offered.GetProperty("offer").GetProperty("from").GetProperty("icao").GetString());

        var id = (await host.Ok("/api/flights", new { scenario = "simbriefVatsim", from = "XKPA", to = "XKPB", registration = "XX-KPT",
            aircraftType = "XTWQ", callsign = "KPT77", departureTime = "13:37" })).GetProperty("flight").GetProperty("id").GetString()!;
        var kept = (await host.Ok($"/api/flights/{id}/cancel")).GetProperty("offer").GetProperty("kept").GetRawText();
        string[] secrets = ["XKPA", "XKPB", "XX-KPT", "XTWQ", "KPT77", "13:37", "XQZW"];
        Assert.Equal(PinResult.Ok, (await host.Lock.SetAsync(Pin, null, null)).Result);
        // Control: an unlocked caller reads every one of them.
        var state = (await UnlockedState(host)).GetRawText();
        foreach (var secret in secrets) Assert.Contains(secret, state);
        Assert.Contains("KPT77", kept);
        host.Lock.LockAll();
        var expired = await Unlock(host);
        host.LockClock.Advance(TimeSpan.FromMinutes(16));
        await RefusedEverywhere(host, id, expired, secrets);
    }

    [Fact]
    public async Task Every_airline_value_is_refused_while_locked_and_the_address_is_in_no_state()
    {
        // The clock stands at the fixture's start, so the fixture's plan is tonight's.
        var source = new PumpedSource();
        source.Hand.Advance(Example().StartUtc - source.Hand.GetUtcNow());
        await using var host = await Host.Start(source);
        await VamsysRunTests.SetUp(host);
        var flight = (await host.Dispatched(VamsysRunTests.Booking(), opens: true))
            .GetProperty("flight").GetProperty("id").GetString()!;
        await host.Until(Calls.ReadIdle);
        await host.Ok($"/api/flights/{flight}/plan/read", new { reason = "made" });
        await StartPegasusSeen(host, source, flight);
        Assert.Equal(PinResult.Ok, (await host.Lock.SetAsync(Pin, null, null)).Result);
        string[] secrets = AirlineSecrets;
        var token = await Unlock(host);
        var state = await Visible(host, token, "/api/state");
        foreach (var secret in secrets) Assert.Contains(secret, state);
        Assert.Contains("airline.example", await Visible(host, token, "/api/setup"));
        // The address is in no snapshot, nor on the live channel, even while unlocked.
        Assert.DoesNotContain("airline.example", state);
        using (var socket = await Open(host, token))
        {
            var (seen, _) = await Drain(socket, text => secrets.All(text.Contains));
            Assert.NotEmpty(seen);
            Assert.DoesNotContain(seen, text => text.Contains("airline.example"));
        }
        host.Lock.LockAll();
        var expired = await Unlock(host);
        host.LockClock.Advance(TimeSpan.FromMinutes(16));
        await RefusedEverywhere(host, flight, expired, [.. secrets, "airline.example"]);
    }

    private static readonly string[] AirlineSecrets =
    [
        "Book your flight in vAMSYS", "XEXA", "XEXB", "X-EXMP", "XTWN", "refreshPegasus", "Refresh Pegasus", "Your booking is ready.",
        "Start the flight in Pegasus", "Tracking started in Pegasus", "XAMPLE1", "Plan read, made",
    ];

    /// <summary>Loaded, then past the replay's 60 s, where its log first says the aircraft is on the ground.</summary>
    private static async Task StartPegasusSeen(Host host, PumpedSource source, string flight)
    {
        await host.Ok($"/api/flights/{flight}/asks/loadAtOrigin/skip");
        // The first look at the log returns nothing.
        await host.PollLocal();
        source.Hand.Advance(TimeSpan.FromSeconds(61));
        await host.PollLocal();
        await host.Until(s => s.GetProperty("flight").Ask("startPegasus") == "seen");
    }

    /// <summary>A logbook that ends at a third airport, XEXD: tonight's flight starts somewhere else.</summary>
    private static IFlightStore LogbookElsewhere(TempFolder folder)
    {
        var store = QuickStore.Open(folder.Db);
        var at = Plans.Read("differs.json", "vamsys-900001").Plan.Destination;
        var flight = new StoredFlight
        {
            Id = "last", Status = FlightStatus.Completed, Source = "replay", StartedAt = At(-700), EndedAt = At(-100), LastSavedAt = At(-100),
            State = new SavedState { Detector = new DetectorState { Latitude = at.Lat, Longitude = at.Lon, LastAt = At(-100), Stage = FlightStage.OnStand } },
            Start = new StartInfo(Tools.SimBriefOffline, "XEXC", "XEXD", At(-700)),
        };
        store.Save(new FlightBatch(flight, [], [], []));
        store.SavePlan("last", new PlanRecord("900000003", "wp-x", At(-800), At(-750), Plans.Text("differs.json", "vamsys-900001")));
        return store;
    }

    /// <summary>Booked with another registration and type than the plan's, after a jumpseat.</summary>
    private static async Task<string[]> Differs(Host host)
    {
        await VamsysRunTests.SetUp(host);
        var flight = (await host.Dispatched(new
        {
            scenario = "vamsysVatsim", from = "XEXA", to = "XEXB", registration = "X-EXMQ", aircraftType = "XABC", departureTime = "11:00",
        }, opens: true)).GetProperty("flight").GetProperty("id").GetString()!;
        await host.Until(Calls.ReadIdle);
        var state = await host.State();
        Assert.Contains("Jumpseat to XEXA first", state.ToString());
        Assert.Contains("XEXD", state.ToString());
        await host.Ok($"/api/flights/{flight}/plan/read", new { reason = "made" });
        await host.Until(s => s.GetProperty("flight").Ask("makePlan") == "seen");
        return ["Jumpseat to XEXA first", "XEXD", "plan has", "Your flight from XEXA is booked."];
    }

    [Fact]
    public async Task Every_value_of_an_airline_flight_that_differs_is_refused_while_locked()
    {
        await using var host = await Host.Start(VamsysRunTests.AtTheStart(), store: LogbookElsewhere);
        var secrets = await Differs(host);
        var flight = (await host.State()).GetProperty("flight").GetProperty("id").GetString()!;
        Assert.Equal(PinResult.Ok, (await host.Lock.SetAsync(Pin, null, null)).Result);
        var token = await Unlock(host);
        var visible = await Visible(host, token, "/api/state");
        foreach (var secret in secrets) Assert.Contains(secret, visible);
        host.Lock.LockAll();
        var expired = await Unlock(host);
        host.LockClock.Advance(TimeSpan.FromMinutes(16));
        await RefusedEverywhere(host, flight, expired, secrets);
    }

    [Fact]
    public async Task The_report_ask_is_refused_while_locked()
    {
        var source = VamsysRunTests.AtTheStart();
        await using var host = await Host.Start(source);
        await VamsysRunTests.SetUp(host);
        // On stand at about 2,835 s; the report is sent at 2,900 s, so the clock stops between.
        var flown = await VamsysRunTests.Fly(host, source, "vamsysVatsim", (_, seconds) => seconds >= 2870);
        Assert.Equal("current", flown.Flight.Ask("completePegasus"));
        const string secret = "Complete the flight in Pegasus";
        Assert.Equal(PinResult.Ok, (await host.Lock.SetAsync(Pin, null, null)).Result);
        var token = await Unlock(host);
        Assert.Contains(secret, await Visible(host, token, "/api/state"));
        using var socket = await Open(host, token);
        var (seen, _) = await Drain(socket, text => text.Contains(secret));
        Assert.Contains(seen, text => text.Contains(secret));
        host.Lock.LockAll();
        var (after, close) = await Drain(socket);
        Assert.Equal((WebSocketCloseStatus)4401, close);
        // A snapshot sent just before the lock is not the lock's to stop.
        var lockAt = after.FindIndex(IsLockMessage);
        Assert.True(lockAt >= 0);
        foreach (var text in after.Skip(lockAt)) Assert.DoesNotContain(secret, text);
        var expired = await Unlock(host);
        host.LockClock.Advance(TimeSpan.FromMinutes(16));
        await RefusedEverywhere(host, flown.Id, expired, [secret]);
    }

    [Fact]
    public async Task The_aircraft_list_is_refused_while_locked_on_Start()
    {
        await using var host = await Host.Start(new QuietSource());
        await VatsimRouteTests.SetUp(host);
        var scanned = Scanned();
        var offered = await OfferText(host);
        foreach (var secret in scanned) Assert.Contains(secret, offered);
        Assert.Equal(PinResult.Ok, (await host.Lock.SetAsync(Pin, null, null)).Result);
        var expired = await Unlock(host);
        host.Lock.LockAll();
        host.LockClock.Advance(TimeSpan.FromMinutes(16));
        await RefusedEverywhere(host, null, expired, scanned);
    }

    [Fact]
    public async Task An_ask_that_opens_while_locked_raises_the_count()
    {
        await using var host = await Host.Start(new QuietSource());
        await VatsimRouteTests.SetUp(host);
        // Locked before any flight exists: nothing waits yet.
        Assert.Equal(PinResult.Ok, (await host.Lock.SetAsync(Pin, null, null)).Result);
        host.Lock.LockAll();
        var before = (await host.Http.GetFromJsonAsync<JsonElement>("/api/lock")).GetProperty("asksWaiting").GetInt32();
        Assert.Equal(0, before);
        var token = await Unlock(host);
        using var started = await Send(host, HttpMethod.Post, "/api/flights", token, VatsimRouteTests.OnVatsim);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var id = (await started.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("flight").GetProperty("id").GetString();
        await Send(host, HttpMethod.Post, $"/api/flights/{id}/plan/open", token);
        await Send(host, HttpMethod.Post, $"/api/flights/{id}/plan/read", token, new { reason = "made" });
        // host.State() would be refused now, so the wait reads with the token.
        var open = false;
        for (var i = 0; i < 400 && !open; i++, await Task.Delay(50))
        {
            using var state = await Send(host, HttpMethod.Get, "/api/state", token);
            open = (await state.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("flight").Ask("submitFiling") == "current";
        }
        Assert.True(open, "the filing ask never opened");
        host.Lock.LockAll();
        var after = (await host.Http.GetFromJsonAsync<JsonElement>("/api/lock")).GetProperty("asksWaiting").GetInt32();
        Assert.True(after > before, $"{before} then {after}");
    }

    private static async Task<JsonElement> UnlockedState(Host host)
    {
        var token = await Unlock(host);
        using var response = await Send(host, HttpMethod.Get, "/api/state", token);
        host.Lock.LockAll();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task The_same_values_are_there_once_unlocked()
    {
        await using var host = await Locked();
        var token = await Unlock(host);
        using var state = await Send(host, HttpMethod.Get, "/api/state", token);
        var id = (await state.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("flight").GetProperty("id").GetString()!;
        using var setup = await Send(host, HttpMethod.Get, "/api/setup", token);
        var text = await setup.Content.ReadAsStringAsync();
        Assert.Contains("example-pilot", text);
        Assert.Contains(NetFacts.Cid, text);
        using var debrief = await Send(host, HttpMethod.Get, $"/api/flights/{id}/debrief", token);
        Assert.NotEqual(HttpStatusCode.Unauthorized, debrief.StatusCode);
    }

    [Fact]
    public async Task A_debriefs_scores_and_notes_are_refused_while_locked()
    {
        using var folder = new TempFolder();
        await using var host = await Locked(folder: folder, history: 1);
        const string id = "example-history-1";
        string[] secrets = ["draft 3", "gate1000.speed", "partsOnly", "inBand"];
        var token = await Unlock(host);
        using (var debrief = await Send(host, HttpMethod.Get, $"/api/flights/{id}/debrief", token))
        {
            var text = await debrief.Content.ReadAsStringAsync();
            foreach (var secret in secrets) Assert.Contains(secret, text);
        }
        host.Lock.LockAll();

        var expired = await Unlock(host);
        host.LockClock.Advance(TimeSpan.FromMinutes(16));
        await RefusedEverywhere(host, id, expired, secrets);
    }

    [Fact]
    public async Task Two_screens_have_their_own_tokens_and_lock_now_locks_one()
    {
        await using var host = await Locked();
        var one = await Unlock(host);
        var two = await Unlock(host);
        Assert.NotEqual(one, two);
        using (var now = await Send(host, HttpMethod.Post, "/api/lock/now", one))
            Assert.True((await now.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("locked").GetBoolean());
        using (var state = await Send(host, HttpMethod.Get, "/api/state", one)) Assert.Equal(HttpStatusCode.Unauthorized, state.StatusCode);
        using (var state = await Send(host, HttpMethod.Get, "/api/state", two)) Assert.Equal(HttpStatusCode.OK, state.StatusCode);
        Assert.True(host.Lock.LockAll());
        using (var state = await Send(host, HttpMethod.Get, "/api/state", two)) Assert.Equal(HttpStatusCode.Unauthorized, state.StatusCode);
    }

    [Fact]
    public async Task A_restart_on_the_same_store_starts_locked()
    {
        await using var host = await Locked();
        var token = await Unlock(host);
        var again = new PinLock(host.PinStore, new ManualClock(), () => 0);
        Assert.False(again.Allows(token));
        Assert.True(again.Status(null).Locked);
    }

    [Fact]
    public async Task Lock_now_without_a_PIN_is_refused()
    {
        await using var host = await Host.Start(new QuietSource());
        using var response = await Send(host, HttpMethod.Post, "/api/lock/now", null);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("no-pin", (await response.Content.ReadFromJsonAsync<JsonElement>()).Code());
    }

    [Fact]
    public async Task Wrong_PINs_answer_403_then_429_and_bad_text_400()
    {
        await using var host = await Locked();
        using (var bad = await Send(host, HttpMethod.Post, "/api/lock/unlock", null, new { pin = "12" }))
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        for (var i = 0; i < 5; i++)
        {
            using var wrong = await Send(host, HttpMethod.Post, "/api/lock/unlock", null, new { pin = "00000000" });
            var body = await wrong.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal((HttpStatusCode.Forbidden, "wrong-pin"), (wrong.StatusCode, body.Code()));
            Assert.Equal("Wrong PIN.", body.GetProperty("error").GetProperty("message").GetString());
            Assert.Equal(i == 4 ? 30 : 0, body.GetProperty("waitSeconds").GetInt32());
        }
        using var waiting = await Send(host, HttpMethod.Post, "/api/lock/unlock", null, new { pin = Pin });
        var wait = await waiting.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((HttpStatusCode.TooManyRequests, "pin-wait"), (waiting.StatusCode, wait.Code()));
        Assert.Equal("Wait 30 s, then try again.", wait.GetProperty("error").GetProperty("message").GetString());
        Assert.Equal(30, (await host.Http.GetFromJsonAsync<JsonElement>("/api/lock")).GetProperty("waitSeconds").GetInt32());
    }

    [Fact]
    public async Task The_settings_routes_set_change_and_remove()
    {
        await using var host = await Host.Start(new QuietSource());
        using var set = await Send(host, HttpMethod.Post, "/api/settings/pin", null, new { pin = Pin });
        var made = await set.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(15, made.GetProperty("lockAfterMinutes").GetInt32());
        var token = made.GetProperty("token").GetString()!;
        using (var again = await Send(host, HttpMethod.Get, "/api/settings/pin", null)) Assert.Equal(HttpStatusCode.Unauthorized, again.StatusCode);
        using (var noCurrent = await Send(host, HttpMethod.Post, "/api/settings/pin", token, new { pin = Other }))
            Assert.Equal(HttpStatusCode.BadRequest, noCurrent.StatusCode);
        using (var badMinutes = await Send(host, HttpMethod.Post, "/api/settings/lock-after", token, new { minutes = 7 }))
            Assert.Equal("bad-minutes", (await badMinutes.Content.ReadFromJsonAsync<JsonElement>()).Code());
        using (var minutes = await Send(host, HttpMethod.Post, "/api/settings/lock-after", token, new { minutes = 0 }))
            Assert.Equal(0, (await minutes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("lockAfterMinutes").GetInt32());
        host.PinStore.FailSave = true;
        using (var failed = await Send(host, HttpMethod.Post, "/api/settings/pin", token, new { pin = Other, current = Pin }))
        {
            var body = await failed.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal((HttpStatusCode.ServiceUnavailable, "pin-unavailable"), (failed.StatusCode, body.Code()));
            Assert.Equal("wayPoint can't save the PIN. Nothing was changed.", body.GetProperty("error").GetProperty("message").GetString());
        }
        host.PinStore.FailSave = false;
        using (var removed = await Send(host, HttpMethod.Post, "/api/settings/pin/remove", token, new { current = Pin }))
            Assert.False((await removed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("pinSet").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await host.Http.GetAsync("/api/state")).StatusCode);
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_locks_and_unlock_says_so()
    {
        await using var host = await Host.Start(new QuietSource());
        host.PinStore.State = PinFile.Unreadable;
        Assert.Equal(HttpStatusCode.OK, (await host.Http.GetAsync("/api/state")).StatusCode);
        var fresh = new PinLock(host.PinStore, new ManualClock(), () => 0);
        Assert.False(fresh.Allows(null));
        Assert.Equal(PinResult.Unavailable, (await fresh.UnlockAsync(Pin)).Result);
    }

    [Fact]
    public async Task A_socket_is_refused_with_401_while_locked_and_static_files_still_load()
    {
        using var web = new TempFolder();
        await File.WriteAllTextAsync(Path.Combine(web.Path, "index.html"), "<p>page</p>");
        await using var host = await Locked(webRoot: web.Path);
        var socket = new ClientWebSocket();
        var refused = await Assert.ThrowsAsync<WebSocketException>(() => socket.ConnectAsync(new Uri($"ws://{host.Address.Authority}/ws"), CancellationToken.None));
        Assert.Contains("401", refused.Message);
        using var wrong = new ClientWebSocket();
        wrong.Options.AddSubProtocol("waypoint");
        wrong.Options.AddSubProtocol("made-up");
        await Assert.ThrowsAsync<WebSocketException>(() => wrong.ConnectAsync(new Uri($"ws://{host.Address.Authority}/ws"), CancellationToken.None));
        Assert.Equal("<p>page</p>", await host.Http.GetStringAsync("/"));
    }

    [Fact]
    public async Task A_socket_hears_when_the_PIN_is_removed_and_without_a_PIN_no_lock_message_is_sent()
    {
        await using var host = await Host.Start(new QuietSource());
        using var plain = await Open(host, null);
        var (texts, _) = await Drain(plain, t => t.Contains("\"flight\""));
        Assert.DoesNotContain(texts, IsLockMessage);
        Assert.Null(plain.SubProtocol);
        Assert.Contains("\"flight\"", texts[0]);

        var made = await host.Lock.SetAsync(Pin, null, null);
        using var screen = await Open(host, made.Token);
        await Drain(screen, IsLockMessage);
        Assert.True(host.Lock.RemoveConfirmed());
        var (later, _) = await Drain(screen, text => text == """{"lock":{"locked":false,"pinSet":false}}""");
        Assert.NotEmpty(later);
    }

    [Theory]
    [InlineData("climb")]
    [InlineData("approach")]
    public async Task The_lock_runs_on_its_own_clock_in_every_stage(string stage)
    {
        // The flight stands in the stage, at 10:10 or 10:43, until the test is over: at this speed the approach alone lasts under 2 s.
        var source = stage == "approach" ? new GatedSource(120, from: 2400, stands: [2580]) : new GatedSource(120, stands: [600]);
        source.Release();
        await using var host = await Host.Start(source);
        var made = await host.Lock.SetAsync(Pin, null, null);
        var token = made.Token!;
        using var socket = await Open(host, token);
        var reached = false;
        for (var i = 0; i < 1500 && !reached; i++, await Task.Delay(20))
        {
            using var state = await Send(host, HttpMethod.Get, "/api/state", token);
            var flight = (await state.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("flight");
            reached = flight.ValueKind != JsonValueKind.Null && flight.GetProperty("stages").EnumerateArray().Any(x => x.GetProperty("id").GetString() == stage);
        }
        Assert.True(reached, $"the flight never reached {stage}");
        host.LockClock.Advance(TimeSpan.FromMinutes(15));
        using var locked = await Send(host, HttpMethod.Get, "/api/state", token);
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        var (texts, close) = await Drain(socket);
        Assert.Equal((WebSocketCloseStatus)4401, close);
        Assert.Contains(texts, IsLockMessage);
        Assert.Equal(stage, host.Latest.Flight!.Stages[^1].Id.ToString(), ignoreCase: true);
    }

    [Fact]
    public async Task Work_goes_on_while_locked_and_the_asks_are_counted_without_titles()
    {
        await using var host = await Host.Start(new ReplaySimSource(Example(), 120, TimeSpan.Zero));
        var made = await host.Lock.SetAsync(Pin, null, null);
        host.Lock.LockAll();
        // Time, not a count of looks: how long a look takes depends on the PC, how long the flight takes does not.
        var until = DateTime.UtcNow.AddSeconds(90);
        while (await UnlockedStage(host) != "onStand")
        {
            Assert.True(DateTime.UtcNow < until, "the flight never reached the stand");
            await Task.Delay(25);
        }
        var token = await Unlock(host);
        using var state = await Send(host, HttpMethod.Get, "/api/state", token);
        var flight = (await state.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("flight");
        Assert.Contains(flight.GetProperty("stages").EnumerateArray(), x => x.GetProperty("id").GetString() == "onStand");
        host.Lock.LockAll();
        var status = await host.Http.GetStringAsync("/api/lock");
        Assert.DoesNotContain("title", status);
        Assert.NotEqual(made.Token, token);
    }

    // Reads the stage with a short-lived token, so that the screen under test stays locked.
    private static async Task<string?> UnlockedStage(Host host)
    {
        var token = (await host.Lock.UnlockAsync(Pin)).Token;
        try
        {
            using var response = await Send(host, HttpMethod.Get, "/api/state", token);
            var flight = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("flight");
            // A flight just held has no stage yet.
            return flight.ValueKind == JsonValueKind.Null || flight.GetProperty("stages").GetArrayLength() == 0 ? null
                : flight.GetProperty("stages").EnumerateArray().Last().GetProperty("id").GetString();
        }
        finally { host.Lock.Lock(token); }
    }

    [Fact]
    public async Task Without_a_PIN_no_token_is_needed_and_the_first_message_is_a_snapshot()
    {
        await using var host = await Host.Start(new QuietSource());
        Assert.Equal(HttpStatusCode.OK, (await host.Http.GetAsync("/api/state")).StatusCode);
        var status = await host.Http.GetFromJsonAsync<JsonElement>("/api/lock");
        Assert.False(status.GetProperty("locked").GetBoolean());
        Assert.False(status.GetProperty("pinSet").GetBoolean());
        using var unlock = await Send(host, HttpMethod.Post, "/api/lock/unlock", null, new { pin = "" });
        Assert.Equal(JsonValueKind.Null, (await unlock.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").ValueKind);
        using var socket = await host.Socket();
        Assert.Contains("\"flight\"", (await Host.Read(socket)).ToString());
    }

    [Fact]
    public async Task Nothing_of_the_PIN_reaches_a_log_a_file_or_an_answer()
    {
        using var folder = new TempFolder();
        await using var host = await Host.Start(new QuietSource(), folder: folder);
        var answers = new StringBuilder();
        async Task<string?> Note(HttpResponseMessage response)
        {
            answers.Append(await response.Content.ReadAsStringAsync());
            return null;
        }
        var wrong = Third;
        var made = await host.Lock.SetAsync(Pin, null, null);
        var token = made.Token!;
        await Note(await Send(host, HttpMethod.Post, "/api/lock/unlock", null, new { pin = wrong }));
        using var unlocked = await Send(host, HttpMethod.Post, "/api/lock/unlock", null, new { pin = Pin });
        var second = (await unlocked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        await Note(await Send(host, HttpMethod.Post, "/api/settings/pin", second, new { pin = Fourth, current = Pin }));
        await Note(await Send(host, HttpMethod.Post, "/api/lock/now", second));
        await Note(await Send(host, HttpMethod.Get, "/api/lock", null));

        var text = new StringBuilder(string.Join('\n', host.Log));
        foreach (var file in Directory.EnumerateFiles(folder.Path, "*", SearchOption.AllDirectories).Where(f => Path.GetFileName(f) != "pin.dat"))
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.Latin1);
            text.Append(await reader.ReadToEndAsync());
        }
        text.Append(answers);
        var hash = host.PinStore.Record!.Pin;
        // The new token itself is the one thing an answer may carry.
        foreach (var secret in new[] { token, second }) Assert.DoesNotContain(secret, string.Join('\n', host.Log) + text.ToString().Replace("\"token\":\"" + second + "\"", ""));
        foreach (var secret in new[] { Pin, wrong, Fourth, Convert.ToBase64String(hash.Hash), Convert.ToHexString(hash.Hash),
                     Convert.ToHexString(hash.Hash).ToLowerInvariant(), Convert.ToBase64String(hash.Salt), Convert.ToHexString(hash.Salt) })
            Assert.DoesNotContain(secret, text.ToString());
    }

    /// <summary>Calls every route of the PC's listener with this token, its cookie too, and hands on each answer.</summary>
    private static async Task CallEverything(Host host, string? token, Func<string, HttpResponseMessage, Task> look)
    {
        foreach (var (method, path) in FramingHeaderTests.Routes(host).Select(r => (r.Method, r.Path)).Append(("GET", "/")).Append(("GET", "/tablet/")))
        {
            using var request = new HttpRequestMessage(new(method), path);
            if (token is not null) request.Headers.Add("X-WayPoint-Token", token);
            request.Headers.Add("Cookie", $"wp_device={token ?? "nope"}");
            if (method == "POST") request.Content = JsonContent.Create(new { });
            using var answer = await host.Http.SendAsync(request);
            await look($"{method} {path} {(int)answer.StatusCode}", answer);
        }
    }

    [Fact]
    public async Task No_answer_of_the_PCs_listener_sets_a_cookie()
    {
        await using var host = await FramingHeaderTests.Whole(Pin);
        var set = new List<string>();
        var seen = 0;
        Task Look(string what, HttpResponseMessage answer)
        {
            seen++;
            if (answer.Headers.Contains("Set-Cookie")) set.Add(what);
            return Task.CompletedTask;
        }
        // Locked, on a wrong PIN and on the right one, then with every route open; the last of them locks again.
        await CallEverything(host, null, Look);
        using (var wrong = await Send(host, HttpMethod.Post, "/api/lock/unlock", null, new { pin = Other })) await Look("wrong PIN", wrong);
        using var right = await Send(host, HttpMethod.Post, "/api/lock/unlock", null, new { pin = Pin });
        await Look("unlock", right);
        Assert.Equal(HttpStatusCode.OK, right.StatusCode);
        var token = (await right.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        var open = 0;
        await CallEverything(host, token, (what, answer) => { if (answer.IsSuccessStatusCode) open++; return Look(what, answer); });
        Assert.True(open > 30, $"{open} of {seen}");
        Assert.Equal([], set);
    }

    [Fact]
    public async Task No_answer_of_the_PCs_listener_holds_a_key_or_a_token()
    {
        await using var host = await FramingHeaderTests.Whole(Pin);
        // Marks for every secret the program keeps: the PIN, the key, the token of another screen and of a phone.
        var key = "tok-marker-abcdefghijklmnop-WXYZ";
        var other = await Unlock(host);
        using var setup = await Send(host, HttpMethod.Get, "/api/setup", other);
        var version = (await setup.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("version").GetString();
        using var saved = await Send(host, HttpMethod.Post, "/api/setup/fr24", other, new { token = key, version });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using var phone = await FramingHeaderTests.Phone(host, Pin);
        using var let = await phone.PostAsJsonAsync("/api/lock/unlock", new { pin = Pin });
        var device = (await let.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        var hash = host.PinStore.Record!.Pin;
        // Allowed by name: the screen's own token, once, in the answer to the PIN; and the key's last four characters.
        var own = await Unlock(host);
        string[] secrets = [Pin, key, other, own, device, Convert.ToBase64String(hash.Hash), Convert.ToBase64String(hash.Salt)];
        var held = new List<string>();
        var text = new StringBuilder();
        await CallEverything(host, own, async (what, answer) =>
        {
            var said = $"{answer.Headers}{await answer.Content.ReadAsStringAsync()}";
            text.Append(said);
            held.AddRange(secrets.Select((secret, i) => (secret, i)).Where(s => said.Contains(s.secret)).Select(s => $"{what}: secret {s.i}"));
        });
        held.AddRange(secrets.Where((await saved.Content.ReadAsStringAsync()).Contains).Select(_ => "saving the key"));
        // The key was really there: its last four are told.
        Assert.Contains("\"last4\":\"WXYZ\"", text.ToString());
        Assert.Equal([], held);
    }

    /// <summary>What a screen already connected hears of a lock: a class of its own, so these many run beside the rest.</summary>
    public sealed class OnTheLiveChannel
    {
        public static IEnumerable<object[]> Ways() =>
        [
            ["expiry"], ["lock-now"], ["lock-all"], ["pin-set-elsewhere"],
        ];

        /// <summary>Locks the screen holding <paramref name="token"/> by one of the <see cref="Ways"/>.</summary>
        private static async Task LockBy(Host host, string way, string token, string other)
        {
            switch (way)
            {
                case "expiry": host.LockClock.Advance(TimeSpan.FromMinutes(15)); break;
                case "lock-now": host.Lock.Lock(token); break;
                case "lock-all": host.Lock.LockAll(); break;
                default: Assert.Equal(PinResult.Ok, (await host.Lock.SetAsync(Other, Pin, other)).Result); break;
            }
        }

        public static IEnumerable<object[]> WaysAndStates() =>
            Ways().SelectMany(w => new[] { "Start", "flight open", "airline flight open", "airline flight that differs" }.Select(state => new[] { w[0], state }));

        [Theory]
        [MemberData(nameof(WaysAndStates))]
        public async Task Nothing_of_the_pick_or_the_aircraft_list_follows_a_lock_on_the_live_channel(string way, string state)
        {
            // The airline flight reads its plan before the PIN is set, so its asks and Pegasus state are open on the channel.
            var pumped = VamsysRunTests.AtTheStart();
            await using var host = await Host.Start(state.StartsWith("airline") ? pumped : new QuietSource(),
                store: state == "airline flight that differs" ? LogbookElsewhere : null);
            string[] secrets = [.. Scanned()];
            if (state == "airline flight open")
            {
                await VamsysRunTests.SetUp(host);
                var flight = (await host.Dispatched(VamsysRunTests.Booking(), opens: true)).GetProperty("flight").GetProperty("id").GetString()!;
                await host.Until(Calls.ReadIdle);
                await host.Ok($"/api/flights/{flight}/plan/read", new { reason = "made" });
                await StartPegasusSeen(host, pumped, flight);
                secrets = AirlineSecrets;
            }
            else if (state == "airline flight that differs")
            {
                secrets = await Differs(host);
            }
            else
            {
                await VatsimRouteTests.SetUp(host);
                if (state == "flight open")
                {
                        await host.Ok("/api/flights", VatsimRouteTests.OnVatsim);
                    secrets = ["X-EXMP", "XTWN", "XMP123", "XEXA", "XEXB"];
                }
                else await OfferText(host);
            }
            Assert.Equal(PinResult.Ok, (await host.Lock.SetAsync(Pin, null, null)).Result);
            var token = await Unlock(host);
            var other = await Unlock(host);
            using var socket = await Open(host, token);
            // Control: the channel really carries the values while unlocked.
            var (seen, _) = await Drain(socket, text => secrets.All(text.Contains));
            Assert.NotEmpty(seen);
            await LockBy(host, way, token, other);
            var (after, close) = await Drain(socket);
            Assert.Equal((WebSocketCloseStatus)4401, close);
            var lockAt = after.FindIndex(IsLockMessage);
            Assert.True(lockAt >= 0);
            Assert.Equal(lockAt, after.Count - 1);
            Assert.Equal("""{"lock":{"locked":true,"pinSet":true}}""", after[lockAt]);
            foreach (var text in after.Skip(lockAt))
                foreach (var secret in secrets) Assert.DoesNotContain(secret, text);
            // A new connection is refused with and without the old token.
            foreach (var old in new string?[] { null, token })
            {
                using var again = new ClientWebSocket();
                if (old is not null) { again.Options.AddSubProtocol("waypoint"); again.Options.AddSubProtocol(old); }
                var refused = await Assert.ThrowsAsync<WebSocketException>(() => again.ConnectAsync(new Uri($"ws://{host.Address.Authority}/ws"), CancellationToken.None));
                Assert.Contains("401", refused.Message);
            }
        }

        [Theory]
        [MemberData(nameof(Ways))]
        public async Task A_live_socket_is_told_locked_closes_with_4401_and_sends_nothing_more(string way)
        {
            await using var host = await Locked();
            var token = await Unlock(host);
            var other = await Unlock(host);
            using var socket = await Open(host, token);
            Assert.Equal("waypoint", socket.SubProtocol);
            var (first, _) = await Drain(socket, text => text.Contains("\"flight\""));
            Assert.Equal("""{"lock":{"locked":false,"pinSet":true}}""", first[0]);
            await LockBy(host, way, token, other);
            var (after, close) = await Drain(socket);
            Assert.Equal((WebSocketCloseStatus)4401, close);
            var lockAt = after.FindIndex(IsLockMessage);
            Assert.True(lockAt >= 0);
            Assert.Equal(lockAt, after.Count - 1);
            Assert.Equal("""{"lock":{"locked":true,"pinSet":true}}""", after[lockAt]);
        }
    }

    /// <summary>The tests in the real browser: they run in one of the lanes, as every test on the WebView2 runtime does.</summary>
    [Collection(WebView2Tests.Shown)]
    public sealed class InTheBrowser
    {
        [RuntimeFact]
        public async Task The_window_shows_the_lock_card_until_the_PIN_is_typed_and_again_after_a_lock()
        {
            await using var host = await Host.Start(new InterruptedSource(), Path.Combine(AppContext.BaseDirectory, "page"));
            // A finished first run, so the page behind the lock is the flight's own.
            await host.SetUp();
            await host.Until(s => s.GetProperty("flight").ValueKind != JsonValueKind.Null);
            Assert.Equal(PinResult.Ok, (await host.Lock.SetAsync(Pin, null, null)).Result);
            host.Lock.LockAll();
            using var rig = new DesktopRig();
            var window = await rig.Opened(host.Address);
            const string card = "!!document.querySelector('.wl-lock-card input')";
            const string flight = "/Resume flight/.test(document.body.textContent)";
            await DesktopRig.Page(window, card);
            Assert.Equal("false", await window.ScriptAsync(flight));
            // As typing: React reads the value from its own input event.
            await window.ScriptAsync("var i = document.querySelector('.wl-lock-card input');"
                + "Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set.call(i, '" + Pin + "');"
                + "i.dispatchEvent(new Event('input', { bubbles: true }))");
            await window.ScriptAsync("document.querySelector('.wl-lock-card [data-press=\"lock.unlock\"]').click()");
            await DesktopRig.Page(window, $"!({card}) && {flight}");
            host.Lock.LockAll();
            await DesktopRig.Page(window, $"{card} && !({flight})");
        }
    }
}
