using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Recording;
using WayPoint.Plugins;
using WayPoint.Plugins.RealFlights;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>K13: the sources of real flights as plugins, the pilot's key, and how long an answer is kept.</summary>
public sealed class RealFlightTests : IDisposable
{
    private const string Token = "tok-MARKERabcdefghijkl-WXYZ";
    private static readonly SecretKey Key = SecretKey.Parse(Token)!;
    private static readonly DateTimeOffset From = new(2026, 1, 10, 0, 0, 0, TimeSpan.Zero);
    private readonly TempFolder _folder = new();
    private readonly List<string> _log = [];

    public void Dispose() => _folder.Dispose();

    private sealed class Server(HttpStatusCode status = HttpStatusCode.OK, string body = "{\"data\":[]}", string? to = null) : HttpMessageHandler
    {
        public List<(Uri Address, string? Key, string? Body)> Asked { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Add((request.RequestUri!, request.Headers.Authorization?.ToString(), request.Content is null ? null : await request.Content.ReadAsStringAsync(ct)));
            var answer = new HttpResponseMessage(status) { Content = new StringContent(body) };
            if (to is not null) answer.Headers.Location = new(to);
            return answer;
        }
    }

    private RealHttp Over(HttpMessageHandler server) => new(new HttpClient(server), "1", log: _log.Add);

    /// <summary>A plugin in the place of one of the two, that does one thing whatever it is asked.</summary>
    private static PluginRegistry Instead(PluginManifest of, Func<string, object?> does, PluginLimits? limits = null) =>
        Started([Whatever.Make(of with { Routes = [] }, m => does(m.Name))], limits).Registry;

    private static RealReason Why<T>(RealRead<T> read) => Assert.IsType<RealRead<T>.NoAnswer>(read).Why;

    // Risk 2: where the key goes.

    [Theory]
    [InlineData("https://other.example/x")]
    [InlineData("//other.example/x")]
    [InlineData("@other.example/x")]
    [InlineData(":81/x")]
    [InlineData(".other.example/x")]
    [InlineData("\\\\other.example\\x")]
    [InlineData("/x y")]
    [InlineData("/x\r\nX-Other: 1")]
    [InlineData("/x#y")]
    [InlineData("")]
    [InlineData(null)]
    public async Task A_question_reaches_the_declared_host_or_nobody(string? path)
    {
        var server = new Server();
        var read = await Over(server).AskAsync(BuiltIn.KeyedFlights, new(path!) { WithKey = true }, Key, "example", default);
        Assert.All(server.Asked, a => Assert.Equal(("https", "fr24api.flightradar24.com", 443), (a.Address.Scheme, a.Address.Host, a.Address.Port)));
        if (path?.StartsWith("//") != true) Assert.Equal((RealReason.NotInUse, 0), (Why(read), server.Asked.Count));
    }

    [Fact]
    public async Task A_question_that_is_too_long_or_has_another_header_is_not_asked()
    {
        var server = new Server();
        OutsideQuestion good = new("/x") { WithKey = true };
        foreach (var bad in new[] { good with { Path = "/" + new string('x', RealLimits.LongestPath) }, good with { Posted = new string('x', RealLimits.LongestPost + 1) },
            good with { Accept = "a\r\nb" }, good with { AcceptVersion = new string('v', 65) } })
            Assert.Equal(RealReason.NotInUse, Why(await Over(server).AskAsync(BuiltIn.KeyedFlights, bad, Key, "example", default)));
        Assert.Empty(server.Asked);
    }

    [Fact]
    public async Task A_redirect_is_not_followed_and_the_key_is_in_no_line_and_no_answer()
    {
        var server = new Server(HttpStatusCode.Redirect, "echo " + Token, "https://other.example/" + Token);
        var read = await RealSources.Keyed(Over(server), _log.Add).UsageAsync(Key, default);
        Assert.Equal(RealReason.BadAnswer, Why(read));
        Assert.Equal("Bearer " + Token, Assert.Single(server.Asked).Key);
        Assert.Equal(["Flightradar24 usage: status 302"], _log);
        Assert.DoesNotContain("MARKER", read.ToString());
    }

    [Fact]
    public async Task The_key_goes_only_on_a_question_that_asks_for_it_of_a_plugin_that_may_have_one()
    {
        var server = new Server();
        // Handed a key, a plugin that declares no secret gets none; and nothing is asked without it either.
        Assert.Equal(RealReason.NotInUse, Why(await Over(server).AskAsync(BuiltIn.FreeFlights, new("/x") { WithKey = true }, Key, "example", default)));
        Assert.Equal(RealReason.NoKey, Why(await Over(server).AskAsync(BuiltIn.KeyedFlights, new("/x") { WithKey = true }, null, "example", default)));
        Assert.Empty(server.Asked);
        await Over(server).AskAsync(BuiltIn.KeyedFlights, new("/x"), Key, "example", default);
        await RealSources.Free(Over(server)).LiveAsync("WPT101", default);
        Assert.All(server.Asked, a => Assert.Null(a.Key));
    }

    // Risk 1, X14: a secret and its slot.

    private SecretSlots Slots => new(_folder.Path, new FakeProtector(), _log.Add);

    private static PluginManifest WithSecret(string id, string saved) => Manifested(id, PluginKind.Network, Capability.Secret) with
    {
        Settings = [new("key", SettingKind.Secret, "Key") { Saved = saved, Shapes = [new(ShapeKind.Token, 16, 1024)] }],
    };

    [Fact]
    public void A_plugin_has_its_own_slot_and_no_other()
    {
        var slots = Slots;
        var (a, b) = (slots.For(WithSecret("one", "oneKey"))!, slots.For(WithSecret("two", "twoKey"))!);
        Assert.True(b.Save(Key));
        Assert.Null(a.Load());
        Assert.True(a.Remove());
        Assert.Equal(Key, b.Load());
        // Beside wayPoint's own files, and whatever a plugin is called over none of them.
        Assert.Equal([@"keys\two.dat"], Directory.GetFiles(_folder.Path, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(_folder.Path, f)));
        Assert.True(slots.For(WithSecret("pin", "pinKey"))!.Save(Key));
        Assert.False(File.Exists(Path.Combine(_folder.Path, "pin.dat")));
        // A name that is not the plugin's own, whatever it looks like, and a plugin that may not have one.
        Assert.All(new[] { "twoKey", "two.dat", @"..\two", "" }, saved => Assert.Null(slots.For(WithSecret("three", saved))));
        Assert.Null(slots.For(WithSecret("two", "twoKey") with { Capabilities = [] }));
        Assert.Null(slots.For(Manifested("four", PluginKind.Network, Capability.Secret)));
        Assert.Empty(_log);
    }

    [Fact]
    public void A_key_that_the_wayPoint_before_saved_is_read()
    {
        // As 1.0.12 wrote it: this file, the key's own bytes, protected.
        File.WriteAllBytes(Path.Combine(_folder.Path, "fr24.dat"), new FakeProtector().Protect(Encoding.UTF8.GetBytes(Token)));
        Assert.Equal(Key, RealSources.Slot(_folder.Path, new FakeProtector(), _log.Add).Load());
        Assert.Empty(_log);
    }

    [Fact]
    public void No_member_a_plugin_can_reach_gives_a_secret()
    {
        var contracts = typeof(IPlugin).Assembly.GetTypes().Where(t => t.Namespace == typeof(IPlugin).Namespace).ToList();
        Assert.All(contracts.SelectMany(t => t.GetMembers()), m => Assert.DoesNotContain("SecretKey", m.ToString()));
        Assert.Empty(typeof(IOwnSecrets).GetMembers());
        Assert.Equal("…WXYZ", Key.ToString());
        Assert.Equal("{\"Last4\":\"WXYZ\"}", JsonSerializer.Serialize(Key));
    }

    // Risk 3 and a plugin that doesn't do its part: nothing is asked and nothing is counted.

    private async Task<(RealReason Keyed, RealReason Free, int Asked, int Counted)> With(Func<PluginManifest, PluginRegistry> plugins, string body = "{\"data\":[]}")
    {
        var server = new Server(body: body);
        using var store = FlightStore.Open(_folder.Db);
        var clock = new ManualClock();
        var calls = new RealWorldCalls(RealSources.Keyed(Over(server), _log.Add, plugins(BuiltIn.KeyedFlights)), RealSources.Free(Over(server), _log.Add, plugins(BuiltIn.FreeFlights)),
            new MemoryKeys(Key), new DirectRealStore(store), () => 2000, clock, _log.Add);
        var keyed = Why(await calls.LightAsync("XEXA", "XEXB", From, From.AddDays(1), default));
        var free = Why(await calls.FreeAsync("live", (s, ct) => s.LiveAsync("WPT101", ct), default));
        var now = clock.GetUtcNow();
        return (keyed, free, server.Asked.Count, store.CallsBetween("fr24", now.AddDays(-1), now.AddDays(1)) + store.CallsBetween("adsblol", now.AddDays(-1), now.AddDays(1)));
    }

    public static TheoryData<string> Broken => ["missing", "refused", "throws", "hangs", "says nothing", "says null"];

    [Theory]
    [MemberData(nameof(Broken))]
    public async Task Without_a_question_from_the_plugin_nothing_is_asked_and_nothing_is_counted(string how)
    {
        using var never = new ManualResetEventSlim();
        var said = await With(of => how switch
        {
            "missing" => Started([]).Registry,
            "refused" => Started([Whatever.Make(of with { Routes = [], Contract = PluginManifest.CurrentContract + 1 }, _ => throw new InvalidOperationException(Token))]).Registry,
            "throws" => Instead(of, _ => throw new InvalidOperationException(Token)),
            "hangs" => Instead(of, _ => { never.Wait(); return null; }, new() { Elsewhere = TimeSpan.FromMilliseconds(100) }),
            "says nothing" => Instead(of, _ => Answer.CantTell<OutsideQuestion>("example")),
            _ => Instead(of, _ => null),
        });
        never.Set();
        Assert.Equal((RealReason.NotInUse, RealReason.NotInUse, 0, 0), said);
        Assert.All(_log, line => Assert.DoesNotContain("MARKER", line));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_flight_asked_for_while_the_plugin_was_refused_is_looked_up_once_it_is_back(bool withKey)
    {
        const string body = """{"data":[{"fr24_id":"id1","flight":"XX1","orig_icao":"XEXA","dest_icao":"XEXB","datetime_takeoff":"2026-01-10T10:12:00Z"}]}""";
        var server = new Server(body: withKey ? body : "[]");
        using var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules);
        var (real, clock) = (new DirectRealStore(store), new ManualClock());
        TwinFinder Finder(Func<PluginManifest, PluginRegistry?> plugins) => new(new(RealSources.Keyed(Over(server), _log.Add, plugins(BuiltIn.KeyedFlights)),
            RealSources.Free(Over(server), _log.Add, plugins(BuiltIn.FreeFlights)), new MemoryKeys(withKey ? Key : null), real, () => 2000, clock, _log.Add), real, clock);
        var ask = new TwinAsk("a", "XEXA", "XEXB", new(2026, 1, 10, 10, 0, 0, TimeSpan.Zero), "WPT101", null, null);
        int Counted() => new[] { "fr24", "adsblol" }.Sum(s => store.CallsBetween(s, clock.GetUtcNow().AddDays(-1), clock.GetUtcNow().AddDays(1)));

        Assert.True((await Finder(of => Instead(of with { Version = "" }, _ => null)).FindAsync(ask, default)).NotInUse);
        Assert.Null(store.LoadTwin("a"));
        Assert.Equal((0, 0), (server.Asked.Count, Counted()));

        var found = await Finder(_ => null).FindAsync(ask, default);
        Assert.Equal((false, withKey ? "found" : "none"), (found.NotInUse, found.Record.Outcome));
        Assert.Equal((found.Record.Outcome, false, 0), (store.LoadTwin("a")!.Outcome, store.LoadTwin("a")!.RetryUsed, store.LoadTwin("a")!.FullTries));
        Assert.Equal((1, 1), (server.Asked.Count, Counted()));
    }

    /// <summary>X14: a call that fails with the key in its own words says nothing of it.</summary>
    [Fact]
    public async Task The_key_is_in_no_line_and_no_answer_of_a_call_that_threw()
    {
        using var store = FlightStore.Open(_folder.Db);
        var calls = new RealWorldCalls(RealSources.Keyed(Over(new Throws()), _log.Add), RealSources.Free(Over(new Throws()), _log.Add), new MemoryKeys(Key), new DirectRealStore(store),
            () => 2000, new ManualClock(), _log.Add);
        var read = await calls.LightAsync("XEXA", "XEXB", From, From.AddDays(1), default);
        Assert.Equal(RealReason.Unreachable, Why(read));
        Assert.Equal(["Flightradar24 light: Unreachable"], _log);
        Assert.DoesNotContain("MARKER", read.ToString());
    }

    /// <summary>
    /// K26 risk 3: that a key is saved while its plugin is out is told to who is told it by the setup, as in 1.0.12, and to nobody else:
    /// not to a locked page or a stranger. A phone never takes it away.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_kept_key_is_told_to_nobody_the_setup_does_not_tell_it(bool saved)
    {
        var registry = Registries.Start(BuiltIn.All.Where(make => make().Manifest.Id != "fr24"), _log.Add);
        var slot = RealSources.Slot(_folder.Path, new FakeProtector(), _log.Add);
        if (saved) Assert.True(slot.Save(Key));
        RealWorldService real = null!;
        await using var host = await Host.Start(new QuietSource(), pin: FramingHeaderTests.Pin, plugins: registry, parted: parts =>
        {
            var answers = new SavedAnswers(Path.Combine(AppContext.BaseDirectory, "fixtures"));
            var store = new WorkerRealStore(parts.Worker, TimeProvider.System);
            var calls = new RealWorldCalls(RealSources.Keyed(answers, _log.Add, registry), RealSources.Free(answers, _log.Add, registry), slot, store, () => 2000, TimeProvider.System, _log.Add);
            real = new(calls, new TwinFinder(calls, store, TimeProvider.System), store, parts.Worker, parts.Setup!, slot, new(_folder.Db, TimeProvider.System), TimeProvider.System, _log.Add);
            parts.Setup!.RealWorld = real.View;
            return parts with { RealWorld = real };
        });
        await using var _ = real;
        const string catalogue = "/api/plugins?with=page", remove = "/api/setup/fr24/remove";
        async Task Shut(HttpClient http)
        {
            foreach (var path in new[] { catalogue, "/api/setup" })
            {
                using var answer = await http.GetAsync(path);
                Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode);
                var text = await answer.Content.ReadAsStringAsync();
                Assert.All(new[] { "fr24", "Flightradar24", "kept", "hasKey" }, word => Assert.DoesNotContain(word, text));
            }
            using var press = await http.PostAsJsonAsync(remove, new { version = host.Setup.View().Version });
            Assert.False(press.IsSuccessStatusCode);
        }
        await Shut(host.Http);
        using var phone = await FramingHeaderTests.Phone(host);
        await Shut(phone);
        await FramingHeaderTests.Unlock(phone);

        // Paired and unlocked: the setup says that there is a key, and its ending. The catalogue says no more than that there is one.
        var account = (await phone.GetFromJsonAsync<JsonElement>("/api/setup")).GetProperty("realWorld");
        Assert.Equal(saved, account.GetProperty("hasKey").GetBoolean());
        var said = await phone.GetStringAsync(catalogue);
        Assert.DoesNotContain(Token[^4..], said);
        var page = JsonDocument.Parse(said).RootElement.GetProperty("page");
        Assert.Equal(saved, page.TryGetProperty("kept", out var kept));
        if (saved) Assert.False(Assert.Single(kept.EnumerateArray()).GetProperty("canChange").GetBoolean());
        using (var press = await phone.PostAsJsonAsync(remove, new { version = host.Setup.View().Version }))
            Assert.Equal(HttpStatusCode.Forbidden, press.StatusCode);
        Assert.Equal(saved ? Key : null, slot.Load());
    }

    private sealed class Throws : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => throw new HttpRequestException(request.Headers.ToString(), new InvalidOperationException(Token));
    }

    /// <summary>With Flightradar24's plugin out of use its key can still be taken away, and the other source's flight compared.</summary>
    [Theory]
    [InlineData("refused")]
    [InlineData("failed")]
    [InlineData("missing")]
    public async Task The_key_can_be_removed_and_a_free_flight_compared_while_the_other_plugin_is_out(string how)
    {
        var (refused, missing) = (how == "refused", how == "missing");
        var registry = Registries.Start(BuiltIn.All.Where(make => !missing || make().Manifest.Id != "fr24").Select(make => (Func<IPlugin>)(() => make() is { Manifest.Id: "fr24" } p
            ? refused ? Whatever.Make(p.Manifest with { Version = "" }, _ => null) : p : make())), _log.Add);
        if (how == "failed") registry.Find("fr24")!.Fail("an example");
        var slot = RealSources.Slot(_folder.Path, new FakeProtector(), _log.Add);
        Assert.True(slot.Save(Key));
        RealWorldService real = null!;
        await using var host = await Host.Start(new QuietSource(), plugins: registry, store: f =>
        {
            var store = FlightStore.Open(f.Db, rules: RealSources.Rules);
            DebriefSessionTests.Store(store, "byKey", 1);
            DebriefSessionTests.Store(store, "free", 2);
            var now = DateTimeOffset.UtcNow;
            store.SaveTwin("byKey", new(now, "fr24", "found", null, "XX1", "XTWN", new(2026, 1, 9), "XEXA-XEXB", false, false, true, 1, null));
            store.SaveReal("byKey", "fr24", "light", RealRows.Text("fr24", new RealFlightSummary("id1", "XX1", null, null, null, "XEXA", "XEXB", From, null, null, null, null, null)), null, now);
            store.SaveTwin("free", new(now, "adsblol", "route", null, "XAMPLE1", "XTWN", new(2026, 1, 9), "XEXA-XEXB", false, true, false, 0, null));
            store.SaveReal("free", "adsblol", "adsblol-live", """{"Hex":"4b1815","Callsign":"XAMPLE1","Type":"XTWN"}""", RealSources.Credit, now);
            return store;
        }, parted: parts =>
        {
            var answers = new SavedAnswers(Path.Combine(AppContext.BaseDirectory, "fixtures"));
            var store = new WorkerRealStore(parts.Worker, TimeProvider.System);
            var calls = new RealWorldCalls(RealSources.Keyed(answers, _log.Add, registry), RealSources.Free(answers, _log.Add, registry), slot, store, () => 2000, TimeProvider.System, _log.Add);
            real = new(calls, new TwinFinder(calls, store, TimeProvider.System), store, parts.Worker, parts.Setup!, slot, new(_folder.Db, TimeProvider.System), TimeProvider.System, _log.Add);
            parts.Setup!.RealWorld = real.View;
            return parts with { RealWorld = real };
        });
        await using var _ = real;

        Assert.Equal(HttpStatusCode.OK, (await host.Post("/api/flights/free/real/compare", new { })).Status);
        var (status, body) = await host.Post("/api/flights/byKey/real/compare", new { });
        Assert.Equal((HttpStatusCode.Conflict, "not-in-use", registry.Find("fr24")?.Trouble ?? WayPoint.App.PluginRoutes.NotInUse), (status, body.Code(), body.GetProperty("error").GetProperty("message").GetString()));
        // A new key is not taken: of a plugin that is missing there is not even the path.
        using (var save = await host.Http.PostAsJsonAsync("/api/setup/fr24", new { token = Token, version = host.Setup.View().Version }))
            Assert.Equal(how switch { "missing" or "refused" => HttpStatusCode.NotFound, _ => HttpStatusCode.Conflict }, save.StatusCode);

        // The guards are the same: this PC, its own page, and the setup the page showed.
        const string remove = "/api/setup/fr24/remove";
        Assert.Contains(remove, host.PcOnlyRoutes());
        using (var foreign = new HttpRequestMessage(HttpMethod.Post, remove) { Content = JsonContent.Create(new { version = host.Setup.View().Version }) })
        {
            foreign.Headers.Add("Origin", "http://evil.example");
            Assert.Equal(HttpStatusCode.Forbidden, (await host.Http.SendAsync(foreign)).StatusCode);
        }
        Assert.Equal("setup-changed", (await host.Post(remove, new { version = "stale" })).Body.Code());
        Assert.Equal(Key, slot.Load());
        // The page has the press whatever became of the plugin, with nothing of the key.
        async Task<(JsonElement Plugins, JsonElement? Kept)> Shown()
        {
            var text = await host.Http.GetStringAsync("/api/plugins?with=page");
            Assert.DoesNotContain(Token, text);
            if (how != "failed") Assert.DoesNotContain(Token[^4..], text);
            var root = JsonDocument.Parse(text).RootElement;
            return (root.GetProperty("plugins"), root.GetProperty("page").TryGetProperty("kept", out var kept) ? kept : null);
        }
        JsonElement? Remove(JsonElement plugins) => plugins.EnumerateArray().FirstOrDefault(p => p.GetProperty("id").GetString() == "fr24") is { ValueKind: JsonValueKind.Object } row
            && row.TryGetProperty("settings", out var of) ? of.EnumerateArray().Single(s => s.GetProperty("key").GetString() == "key").TryGetProperty("remove", out var press) ? press : null : null;
        var before = await Shown();
        if (how == "failed") Assert.Equal(remove, Remove(before.Plugins)!.Value.GetProperty("route").GetString());
        else Assert.Equal($$"""[{"id":"fr24","name":"Flightradar24","label":"Flightradar24 API token","remove":{"route":"{{remove}}"},"canChange":true}]""", before.Kept!.Value.GetRawText());
        File.WriteAllText(Path.Combine(_folder.Path, "other.dat"), "stays");
        string Rest() => JsonSerializer.Serialize(host.Setup.Settings) + string.Join('|', Directory.EnumerateFiles(_folder.Path).Select(Path.GetFileName).Where(f => f != "fr24.dat").Order());
        var rest = Rest();
        Assert.Equal(HttpStatusCode.OK, (await host.Post(remove, new { version = host.Setup.View().Version })).Status);
        Assert.False(File.Exists(Path.Combine(_folder.Path, "fr24.dat")));
        // Nothing else went, and the press went with the key. No line of the log has any of it.
        Assert.Equal(rest, Rest());
        var after = await Shown();
        Assert.Null(after.Kept);
        Assert.Null(Remove(after.Plugins));
        Assert.All(_log.Concat(host.Log), line => Assert.DoesNotContain(Token[^4..], line));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_answer_the_plugin_cannot_read_is_a_bad_answer(bool throws)
    {
        var said = await With(of => Instead(of, m => m.StartsWith("Ask") ? Answer.Of(new OutsideQuestion("/x")) : throws ? throw new InvalidOperationException(Token)
            : m == "ReadFlights" ? Answer.CantTell<ImmutableList<RealFlightSummary>>("example") : Answer.CantTell<ImmutableList<RealLive>>("example")));
        // Asked once each. The free source's call counts against its day, as an unread answer always did.
        Assert.Equal((RealReason.BadAnswer, RealReason.BadAnswer, 2, 1), said);
        Assert.Contains("Flightradar24 light: answer not read", _log);
        Assert.Contains("adsb.lol live: answer not read", _log);
        Assert.All(_log, line => Assert.DoesNotContain("MARKER", line));
    }

    [Fact]
    public async Task What_a_plugin_reads_is_held_to_the_limits()
    {
        RealFlightSummary good = new("id1", "XX1", "XXA1", "XTWN", "X-EXMP", "XEXA", "XEXB", From, null, "16", "34", 100, 200);
        var longer = new string('x', RealLimits.LongestId + 1);
        object? said = null;
        var keyed = RealSources.Keyed(Over(new Server()), null, Instead(BuiltIn.KeyedFlights, m => m.StartsWith("Ask") ? Answer.Of(new OutsideQuestion("/x")) : said));
        async Task<IReadOnlyList<RealFlightSummary>> Flights(params RealFlightSummary[] all)
        {
            said = Answer.Of(all.ToImmutableList());
            return ((RealRead<IReadOnlyList<RealFlightSummary>>.Got)await keyed.LightAsync(Key, "XEXA", "XEXB", From, From.AddDays(1), 10, default)).Value;
        }
        Assert.Equal([good], await Flights(good, good with { Id = longer }, good with { Id = "" }, good with { Origin = null! }, null!));
        Assert.Equal([good with { Flight = null, DistanceKm = null, FlightTimeSeconds = null, RunwayLanded = null }],
            await Flights(good with { Flight = longer, DistanceKm = double.NaN, FlightTimeSeconds = -1, RunwayLanded = "3\n4" }));
        Assert.Equal(RealLimits.MostFlights, (await Flights([.. Enumerable.Repeat(good, RealLimits.MostFlights + 1)])).Count);

        RealTrackPoint point = new(From, 1, 2, 3000, 200);
        said = Answer.Of(ImmutableList.Create(point, point with { Lat = 91 }, point with { Lon = double.PositiveInfinity }, point with { AltitudeFt = int.MaxValue, GroundSpeedKt = -1 }));
        Assert.Equal([point, point with { AltitudeFt = null, GroundSpeedKt = null }], ((RealRead<IReadOnlyList<RealTrackPoint>>.Got)await keyed.TrackAsync(Key, "id1", default)).Value);
        said = Answer.Of(ImmutableList.CreateRange(Enumerable.Repeat(point, RealLimits.MostPoints + 1)));
        Assert.Equal(RealReason.BadAnswer, Why(await keyed.TrackAsync(Key, "id1", default)));
        // The credits decide what may still be asked: a number that can't be is none.
        said = Answer.Of(new RealUsage(-5));
        Assert.Null(((RealRead<CreditUsage>.Got)await keyed.UsageAsync(Key, default)).Value.CreditsLast30Days);
    }

    // Risks 4, 6 and 7: how long, and which fields.

    [Fact]
    public void The_two_sources_declare_what_the_flight_file_has_always_kept_them_for()
    {
        Assert.Equal((30, "number,type,day", (string?)null), (BuiltIn.KeyedFlights.Keeps!.Days, string.Join(',', BuiltIn.KeyedFlights.Keeps.Cleared), BuiltIn.KeyedFlights.Keeps.Credit));
        Assert.Equal((30, "", "Data: adsb.lol (ODbL)"), (BuiltIn.FreeFlights.Keeps!.Days, string.Join(',', BuiltIn.FreeFlights.Keeps.Cleared), BuiltIn.FreeFlights.Keeps.Credit));
        Assert.Equal(("fr24", "adsblol"), (BuiltIn.KeyedFlights.Id, BuiltIn.FreeFlights.Id));
        Assert.Equal((RealWorldBudget.FreePerDay, TimeSpan.FromSeconds(10), 8 * 1024 * 1024), (BuiltIn.FreeFlights.Sites[0].PerDay, BuiltIn.FreeFlights.Sites[0].LongestWait, BuiltIn.FreeFlights.Sites[0].LongestAnswer));
        Assert.Equal((null, TimeSpan.FromSeconds(15), 8 * 1024 * 1024), (BuiltIn.KeyedFlights.Sites[0].LongestWait, PluginOutside.Limit, BuiltIn.KeyedFlights.Sites[0].LongestAnswer));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(366)]
    [InlineData(30, "number")]
    [InlineData(30, "day", "day")]
    [InlineData(30, "day", "route")]
    [InlineData(30, "day", "Number")]
    [InlineData(30, "day", "$.Type', NULL); DROP TABLE real_twins; --")]
    public void A_keeping_that_is_not_in_order_is_refused_at_the_start_and_counts_as_the_strictest(int days, params string[] fields)
    {
        var manifest = BuiltIn.FreeFlights with { Keeps = new(days) { Cleared = [.. fields] } };
        var registry = Instead(manifest, _ => null);
        Assert.Equal("it declares how long its answers are kept in a way that is not valid", registry.All[0].Failed);
        Assert.Empty(registry.Filling<IRealFlights>());
        var rule = new RealAnswerRules([manifest]).For("adsblol");
        Assert.Equal((30, "number,type,day"), (rule.Days, string.Join(',', rule.Cleared)));
    }

    private sealed class KeepsNothingSaid : IPlugin, IKnowsRoutes
    {
        public PluginManifest Manifest { get; } = BuiltIn.FreeFlights with { Keeps = null };
        public Answer<OutsideQuestion> AskTrack(string id) => throw new NotSupportedException();
        public Answer<ImmutableList<RealTrackPoint>> ReadTrack(string answer) => throw new NotSupportedException();
        public Answer<OutsideQuestion> AskRoute(string callsign, double? lat, double? lng) => throw new NotSupportedException();
        public Answer<RealRoute> ReadRoute(string answer, string callsign) => throw new NotSupportedException();
        public Answer<OutsideQuestion> AskLive(string callsign) => throw new NotSupportedException();
        public Answer<ImmutableList<RealLive>> ReadLive(string answer) => throw new NotSupportedException();
    }

    [Fact]
    public void A_source_that_says_no_days_is_refused_at_the_start() =>
        Assert.Equal("it does not say how long its answers are kept", Started([new KeepsNothingSaid()]).Registry.All[0].Failed);

    [Fact]
    public void An_id_that_would_be_part_of_a_statement_is_refused_and_one_in_the_file_is_only_a_value()
    {
        const string hostile = "x'; DROP TABLE real_twins; --";
        Assert.NotNull(Instead(BuiltIn.FreeFlights with { Id = hostile }, _ => null).All[0].Failed);

        var now = Support.At(0).AddDays(400);
        using var store = FlightStore.Open(_folder.Db, rules: RealSources.Rules);
        Keep(store, "hostile", hostile, now.AddDays(-31));
        Keep(store, "young", "fr24", now.AddDays(-29));
        Assert.True(store.PurgeReal(now) > 0);
        // A source that nobody declares: by the strictest rule.
        Assert.Equal((null, null, null, "XEXA-XEXB"), Twin(store, "hostile"));
        Assert.Null(store.LoadReal("hostile", "light"));
        Assert.Equal(("WPT101", "XTWN", new DateOnly(2026, 1, 9), "XEXA-XEXB"), Twin(store, "young"));
        Assert.NotNull(store.LoadReal("young", "light"));
    }

    private static void Keep(IFlightStore store, string id, string source, DateTimeOffset received)
    {
        store.Save(new(new StoredFlight { Id = id, Source = "real", StartedAt = Support.At(0), EndedAt = Support.At(3), Status = FlightStatus.Completed }, [], [], []));
        store.SaveTwin(id, new(received, source, "found", null, "WPT101", "XTWN", new(2026, 1, 9), "XEXA-XEXB", false, false, true, 1, null));
        store.SaveReal(id, source, "light", """{"Flight":"WPT101"}""", null, received);
    }

    private static (string?, string?, DateOnly?, string?) Twin(IFlightStore store, string id) => store.LoadTwin(id) is { } t ? (t.Number, t.Type, t.Day, t.Route) : default;

    /// <summary>The duty to clear is not the plugin's: with both of them out of use, and even with no rule at all, what is due goes.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_is_stored_is_cleared_when_the_plugin_is_refused_or_gone(bool declared)
    {
        var refused = Instead(BuiltIn.KeyedFlights with { Contract = PluginManifest.CurrentContract + 1 }, _ => null);
        Assert.NotNull(refused.All[0].Failed);
        Assert.Empty(refused.Filling<IRealFlights>());
        var now = Support.At(0).AddDays(400);
        using var store = FlightStore.Open(_folder.Db, rules: declared ? RealSources.Rules : null);
        Keep(store, "due", "fr24", now.AddDays(-30));
        Keep(store, "young", "fr24", now.AddDays(-29));
        store.PurgeReal(now);
        Assert.Equal((null, null, null, "XEXA-XEXB"), Twin(store, "due"));
        Assert.Null(store.LoadReal("due", "light"));
        Assert.Equal("WPT101", store.LoadTwin("young")!.Number);
        // A backup holds nothing of it, whatever its age.
        var backup = new StoreBackup(_folder.Db, new ManualClock(), _ => null, rules: declared ? RealSources.Rules : null);
        Assert.Equal(BackupResult.Made, backup.Make(() => false));
        using var copy = FlightStore.Open(Path.Combine(backup.Folder, backup.List().Single().Name), copyFirst: false);
        Assert.Equal((null, null, null, "XEXA-XEXB"), Twin(copy, "young"));
        Assert.Null(copy.LoadReal("young", "light"));
    }

    [Fact]
    public void Each_source_is_cleared_after_its_own_days()
    {
        var now = Support.At(0).AddDays(400);
        using var store = FlightStore.Open(_folder.Db, rules: new([BuiltIn.KeyedFlights with { Keeps = new(7) { Cleared = ["day", "type"] } }, BuiltIn.FreeFlights]));
        Keep(store, "a", "fr24", now.AddDays(-8));
        Keep(store, "b", "adsblol", now.AddDays(-8));
        Keep(store, "c", "adsblol", now.AddDays(-31));
        store.PurgeReal(now);
        Assert.Equal(("WPT101", null, null, "XEXA-XEXB"), Twin(store, "a"));
        Assert.Equal((false, true, false), (store.LoadReal("a", "light") is not null, store.LoadReal("b", "light") is not null, store.LoadReal("c", "light") is not null));
        // Its raw rows go; what the look-up says stays.
        Assert.Equal(("WPT101", "XTWN", new DateOnly(2026, 1, 9), "XEXA-XEXB"), Twin(store, "c"));
    }

    // K13.6: the rows as they have always been.

    [Fact]
    public void A_row_has_the_names_an_older_wayPoint_gave_it()
    {
        // Each field filled, as 1.0.12 wrote them.
        const string body = """{"Fr24Id":"id1","Flight":"XX1","Callsign":"XXA1","Type":"XTWN","Registration":"X-EXMP","Origin":"XEXA","Destination":"XEXB","TakeOff":"2026-01-10T10:12:00+00:00","Landed":"2026-01-10T11:44:30+00:00","RunwayTakeOff":"16","RunwayLanded":"34","DistanceKm":812.5,"FlightTimeSeconds":5550}""";
        RealFlightSummary flight = new("id1", "XX1", "XXA1", "XTWN", "X-EXMP", "XEXA", "XEXB", From.AddMinutes(612), From.AddMinutes(704.5), "16", "34", 812.5, 5550);
        Assert.Equal(body, RealRows.Text("fr24", flight));
        void Same<T>(string source, T value, string written) where T : class
        {
            Assert.Equal(written, RealRows.Text(source, value));
            Assert.Equal(value, RealRows.Read<T>(new RealRow(source, "example", written, null, From)));
        }
        Same("adsblol", new RealRoute("WPT101", "XEXA", "XEXB"), """{"Callsign":"WPT101","Origin":"XEXA","Destination":"XEXB"}""");
        Same("adsblol", new RealLive("abc123", "WPT101", "XTWN"), """{"Hex":"abc123","Callsign":"WPT101","Type":"XTWN"}""");
        foreach (var source in new[] { "fr24", "adsblol" })
            Same(source, new RealTrackPoint(From, 1.5, -2.25, 3000, 200), """{"At":"2026-01-10T00:00:00+00:00","Lat":1.5,"Lon":-2.25,"AltitudeFt":3000,"GroundSpeedKt":200}""");
        using var store = FlightStore.Open(_folder.Db);
        Keep(store, "a", "fr24", Support.At(0));
        store.SaveReal("a", "fr24", "light", body, null, Support.At(0));
        Assert.Equal(flight, RealRows.Read<RealFlightSummary>(store.LoadReal("a", "light")));
        Assert.Equal(["adsblol-route", "adsblol-live", "adsblol-trace"], new[] { RealRows.Route, RealRows.Live, RealRows.Trace }.Select(w => RealRows.Free("adsblol", w)));
    }
}
