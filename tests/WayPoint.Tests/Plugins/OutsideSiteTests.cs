using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using WayPoint.App;
using WayPoint.Core.Booking;
using WayPoint.Core.Network;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Replay;
using WayPoint.Core.Weather;
using WayPoint.Plugins;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>K7: the sites a plugin declares, their limits, and the calls a plugin can make. Nothing here leaves the PC.</summary>
public sealed class OutsideSiteTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly ManualClock _clock = new();

    public void Dispose() => _folder.Dispose();

    private static PluginSite Site(string key, double gap = 15, params string[] hosts) =>
        new(key, $"Example {key}", TimeSpan.FromSeconds(gap), 1000, 9000, $"read {key}", "read") { Hosts = [.. hosts] };

    private static PluginManifest With(string id, params PluginSite[] sites) =>
        Manifested(id, PluginKind.Network, Capability.OutsideHttp, Capability.PageWindow) with { Sites = [.. sites] };

    private static Func<IPlugin>[] Made(params PluginManifest[] all) => [.. all.Select(m => (Func<IPlugin>)(() => new TestPlugin(m)))];

    private sealed class Server(Func<HttpRequestMessage, HttpResponseMessage>? answer = null) : HttpMessageHandler
    {
        public ConcurrentQueue<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Enqueue($"{request.Method} {request.RequestUri} {request.Headers.UserAgent}");
            return Task.FromResult(answer?.Invoke(request) ?? new(HttpStatusCode.OK) { Content = new StringContent("an answer") });
        }
    }

    /// <summary>What each of these plugins is handed, as the program hands it out.</summary>
    private Dictionary<string, IOutsideClient> Clients(Server server, params PluginManifest[] all)
    {
        var plugins = Made(all);
        var calls = new OutsideCalls(null, _clock, _ => { }, PluginRegistry.SitesDeclaredBy(plugins));
        var outside = PluginOutside.Through(new(new OutsideHandler(calls, _clock, server)), calls.Sites, "1.0.0");
        var parts = Services.HostParts(new FixtureLoopback(_folder.Path, () => TimeSpan.Zero), PluginPc.Invented(_folder.Path, _ => null), outside, PluginPages.Nothing);
        var hosts = new Dictionary<string, IPluginHost>();
        Registries.Start(all.Select(m => (Func<IPlugin>)(() => new TestPlugin(m, start: h => hosts[m.Id] = h))), _ => { }, parts);
        return hosts.ToDictionary(h => h.Key, h => h.Value.Get<IOutsideClient>());
    }

    // K7.1 to K7.4, X11: what the built-in plugins declare is what the limiter knew by itself.

    [Fact]
    public void The_sites_are_today_s_and_each_says_its_sentence_as_before()
    {
        Assert.Equal(OutsideSite.All.Order(), OutsideLimits.Sites.All.Select(s => s.Limit.Key).Order());
        var said = OutsideLimits.Sites.All.OrderBy(s => Array.IndexOf(OutsideSite.All, s.Limit.Key)).Select(s =>
            $"{s.Plugin ?? "wayPoint"}: {s.Limit.Key}, {s.Limit.Did}, {s.Limit.Again}{(s.Limit.ReadsAgain ? ", tries" : "")}");
        Assert.Equal(
        [
            "simbrief: SimBrief, read SimBrief, read", "simbrief: SimBriefPage, opened SimBrief, open it",
            "vatsim: VatsimStatus, read VATSIM, read, tries", "vatsim: VatsimFeed, read VATSIM, read, tries", "vatsim: VatsimAtis, read VATSIM, read, tries",
            "vatsim: VatsimMember, read VATSIM, read", "vatsim: VatsimEvents, read VATSIM's events, read", "vatsim: VatsimPage, opened myVATSIM, open it",
            "vamsys: VamsysPage, read vAMSYS, read", "vamsys: VamsysBooking, pressed Book, press", "vamsys: VamsysJumpseat, pressed Jumpseat, press",
            "fr24: Flightradar24, asked Flightradar24, ask", "adsblol: AdsbLol, asked adsb.lol, ask",
            "wayPoint: WayPoint, checked for a new version, check", "wayPoint: WayPointFile, checked for a new version, check",
            "forecast: RealWeather, read the forecast, read", "wayPoint: AppVersions, read the list of app versions, read",
            "wayPoint: AppProject, asked GitHub about the projects of your apps, ask",
        ], said);
        // The names the core still asks by.
        Assert.Equal((OutsideSite.SimBrief, OutsideSite.VatsimEvents, OutsideSite.VamsysBooking, OutsideSite.VamsysJumpseat),
            (SimBriefPlugged.Over(PluginOutside.Nothing).Site, "VatsimEvents", "VamsysBooking", "VamsysJumpseat"));
        Assert.Equal((RealWorldBudget.FreePerDay, NetworkPace.Round), (OutsideLimits.Of(OutsideSite.AdsbLol).PerDay, OutsideLimits.Of(OutsideSite.VatsimFeed).Gap));
        Assert.Equal(OutsideSite.RealWeather, OutsideLimits.Of(new Uri("https://aviationweather.gov/")));
        Assert.Equal(OutsideSite.VatsimEvents, OutsideLimits.Of(new Uri("https://my.vatsim.net/")));
        // A page is counted apart from the calls to the same host, and one with any other name is the airline's.
        Assert.Equal([OutsideSite.SimBriefPage, OutsideSite.SimBriefPage, OutsideSite.VatsimPage, OutsideSite.VamsysPage],
            new[] { "https://www.simbrief.com/", "https://dispatch.simbrief.com/", "https://my.vatsim.net/", "https://airline.example/" }
                .Select(a => OutsideLimits.Sites.OfPage(new(a))!.Limit.Key));
    }

    /// <summary>Risk 2: a file as 1.0.12 wrote it. Every site goes on from its count and its hold.</summary>
    [Fact]
    public void The_counts_and_holds_of_1_0_12_are_kept()
    {
        var file = Path.Combine(_folder.Path, OutsideCalls.FileName);
        string One(string site, int i) => $"\"{site}\":{{\"last\":\"2026-01-10T09:30:00+00:00\",\"hour\":\"2026-01-10T10:00:00+00:00\",\"inHour\":{i + 1},\"day\":\"2026-01-10T00:00:00+00:00\",\"inDay\":{i + 2},"
            + (site == OutsideSite.VatsimFeed ? "\"held\":\"2026-01-10T10:20:00+00:00\",\"refused\":2}" : "\"held\":null,\"refused\":0}");
        File.WriteAllText(file, $"{{{string.Join(',', OutsideSite.All.Select(One))}}}");
        OutsideCalls Calls() => new(file, _clock, l => Assert.DoesNotContain("could not be read", l), OutsideLimits.Sites);
        Assert.Equal(OutsideSite.All.Select((s, i) => (s, i + 2)), Calls().Today().Select(t => (t.Key, t.Value)));
        Assert.Equal("VATSIM asked wayPoint to wait. It tries again at 10:20Z.", Calls().Until(OutsideSite.VatsimFeed)!.Words);
        // The hour's count too: the booking's six are reached, and SimBrief's 30 are not.
        Assert.Equal("wayPoint has pressed Book 10 times this hour, which is its own limit. It can press again at 11:00Z.", Calls().Until(OutsideSite.VamsysBooking)!.Words);
        Assert.False(Calls().Take(OutsideSite.SimBrief).No);
        // A turn of one takes nothing from the others.
        Assert.Equal(OutsideSite.All.Select((s, i) => (s, s == OutsideSite.SimBrief ? 3 : i + 2)), Calls().Today().Select(t => (t.Key, t.Value)));
        // The next refusal doubles from where it was: 1, 2, then 4 minutes.
        _clock.SetWall(new(2026, 1, 10, 10, 20, 0, TimeSpan.Zero));
        Assert.Equal(_clock.GetUtcNow().AddMinutes(4), Calls().Answered(OutsideSite.VatsimFeed, 429)!.At);
    }

    [Fact]
    public void The_count_of_a_site_whose_plugin_is_not_there_is_kept_for_it()
    {
        var file = Path.Combine(_folder.Path, OutsideCalls.FileName);
        var (both, one) = (Made(With("one", Site("one", 15, "one.example")), With("two", Site("two", 15, "two.example"))), Made(With("one", Site("one", 15, "one.example"))));
        OutsideCalls Calls(Func<IPlugin>[] plugins) => new(file, _clock, _ => { }, PluginRegistry.SitesDeclaredBy(plugins));
        Calls(both).Take("two");
        var without = Calls(one);
        without.Take("one");
        Assert.True(without.Take("two").No);
        Assert.Null(without.Answered("two", 429));
        Assert.Equal(1, Calls(both).Today()["two"]);
    }

    /// <summary>The program as it is built, with the manifests of two services refused: what the core still asks by their keys.</summary>
    [Fact]
    public async Task With_a_refused_manifest_its_calls_are_refused_and_nothing_goes_out()
    {
        const string words = "wayPoint did not ask this service: its plugin is not in use.";
        var plugins = BuiltIn.All.Select(make => make().Manifest).Select(m => m.Id is "vamsys" or "simbrief" ? m with { Icon = "none" } : m).ToArray();
        var log = new ConcurrentQueue<string>();
        var calls = new OutsideCalls(null, _clock, log.Enqueue, PluginRegistry.SitesDeclaredBy(Made(plugins)));
        string[] keys = [OutsideSite.SimBrief, "VamsysBooking", "VamsysJumpseat"];
        for (var i = 0; i < 2; i++)
            foreach (var key in keys)
                Assert.Equal((words, words, OutsideWhy.NotDeclared), (calls.Until(key, pressed: true)!.Words, calls.Take(key).Hold!.Words, calls.Until(key)!.Why));
        Assert.Equal(keys.Select(k => $"{k}: not asked, no plugin in use declares it"), log);
        Assert.Empty(calls.Today());
        // The readers that stand on it: the plan and the airframes.
        var server = new Server();
        using var http = new HttpClient(new OutsideHandler(calls, _clock, server));
        var plans = SimBriefPlugged.Over(http, sites: calls.Sites);
        Assert.IsType<PlanAnswer.NoAnswer>(await plans.ReadLatestAsync(WayPoint.Core.Setup.PlannerId.Parse("example-pilot")!, default));
        var shelf = new WayPoint.Core.Aircraft.ProfileShelf(plans, _folder.Path, "simbrief", _clock, _ => { }, calls, plans.Site);
        Assert.Equal((false, words), ((await shelf.ReadAsync(default)).Answered, (await shelf.ReadAsync(default)).Held?.Words));
        Assert.Empty(server.Asked);
        // The others go on.
        Assert.False(calls.Take(OutsideSite.VatsimFeed).No);
    }

    // X10, risk 1.

    [Fact]
    public async Task A_plugin_gets_the_text_of_its_own_host_and_nothing_goes_with_the_call()
    {
        var server = new Server();
        var client = Clients(server, With("one", Site("one", 1, "api.one.example")))["one"];
        Assert.True((await client.GetAsync("https://api.one.example/a?b=c", default)).Is(out var text));
        Assert.Equal("an answer", text);
        Assert.Equal(["GET https://api.one.example/a?b=c wayPoint/1.0.0"], server.Asked);
        // An address and how long, and no more: nothing that names a method or a header, or that changes a gap or a count.
        Assert.Equal([nameof(IOutsideClient.GetAsync), nameof(IOutsideClient.GetWithKeyAsync), nameof(IOutsideClient.ReplyAsync), "get_CalledAs"], typeof(IOutsideClient).GetMethods().Select(m => m.Name));
        Assert.All(typeof(IOutsideClient).GetMethods().SelectMany(m => m.GetParameters()), p => Assert.Contains(p.ParameterType, new[] { typeof(string), typeof(CancellationToken), typeof(TimeSpan?) }));
        Assert.Equal("wayPoint-1.0.0", client.CalledAs);
        // On a fake run nothing is asked.
        Assert.Equal("nothing is asked on a fake run", (await PluginOutside.Nothing.For(With("one")).GetAsync("https://api.one.example/", default)).CantTell);
    }

    [Fact]
    public async Task A_400_is_an_answer_where_it_is_asked_for_and_no_other_refusal_is()
    {
        var status = HttpStatusCode.BadRequest;
        var server = new Server(_ => new(status) { Content = new StringContent("who?") });
        var client = Clients(server, With("one", Site("one", 1, "api.one.example")))["one"];
        Assert.True((await client.ReplyAsync("https://api.one.example/", default)).Is(out var reply));
        Assert.Equal(new OutsideReply(true, "who?"), reply);
        _clock.Advance(TimeSpan.FromSeconds(2));
        Assert.False((await client.GetAsync("https://api.one.example/", default)).Known);
        _clock.Advance(TimeSpan.FromSeconds(2));
        status = HttpStatusCode.NotFound;
        Assert.False((await client.ReplyAsync("https://api.one.example/", default)).Known);
        Assert.False((await client.ReplyAsync("https://elsewhere.example/", default)).Known);
        Assert.Equal(3, server.Asked.Count);
    }

    private sealed class Hangs : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task What_a_site_declared_is_the_longest_wait_whatever_the_plugin_asks_for()
    {
        var one = With("one", Site("one", 1, "api.one.example") with { LongestWait = TimeSpan.FromMilliseconds(200) });
        var client = PluginOutside.Through(new(new Hangs()), PluginRegistry.SitesDeclaredBy(Made(one)), "1.0.0").For(one);
        foreach (var within in new TimeSpan?[] { null, TimeSpan.FromMilliseconds(50), TimeSpan.FromSeconds(30) })
            Assert.False((await client.ReplyAsync("https://api.one.example/", default, within).WaitAsync(TimeSpan.FromSeconds(12))).Known);
    }

    [Fact]
    public void Without_a_planner_its_site_is_plainly_not_declared()
    {
        Assert.Equal(OutsideSites.NotDeclared, new WayPoint.Core.Plans.PlanReader(WayPoint.Core.Plans.PluginPlans.Of(null)).SiteOf(null));
        Assert.Null(OutsideLimits.Sites.Find(OutsideSites.NotDeclared));
        // Nor can a plugin declare it.
        Assert.NotNull(Registries.Start(Made(With("one", Site(OutsideSites.NotDeclared, 1, "api.one.example"))), _ => { }).All[0].Failed);
    }

    [Theory]
    [InlineData("https://elsewhere.example/")]
    [InlineData("https://api.two.example/")]
    [InlineData("https://API.TWO.EXAMPLE/")]
    [InlineData("https://one.example/")]
    [InlineData("https://sub.api.one.example/")]
    [InlineData("https://api.one.example.two.example/")]
    [InlineData("http://api.one.example/")]
    [InlineData("http://api.one.example:443/")]
    [InlineData("https://api.one.example./")]
    [InlineData("https://api.one.example:8443/")]
    [InlineData("https://user@api.one.example/")]
    [InlineData("https://user:word@api.one.example/")]
    [InlineData("https://api.one.example@api.two.example/")]
    [InlineData("https://api.one.example%2eelsewhere.example/")]
    [InlineData("https://page.one.example/")]
    [InlineData("https://github.com/crackbrain-ed/waypoint-efb/releases/latest/download/latest.json")]
    [InlineData("http://127.0.0.1:1/")]
    [InlineData("https://localhost/")]
    [InlineData("ftp://api.one.example/")]
    [InlineData("file:///C:/Example/marker")]
    [InlineData("//api.one.example/")]
    [InlineData("/a")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Any_other_address_is_refused_unasked(string? address)
    {
        var server = new Server();
        var one = With("one", Site("one", 1, "api.one.example"), Site("page", 1, "page.one.example") with { Use = SiteUse.Pages });
        var clients = Clients(server, one, With("two", Site("two", 1, "api.two.example")));
        Assert.Equal("not an address of a declared site", (await clients["one"].GetAsync(address!, default)).CantTell);
        Assert.Empty(server.Asked);
    }

    [Fact]
    public async Task One_host_in_other_letters_or_with_its_usual_port_has_the_same_turn()
    {
        var server = new Server();
        var client = Clients(server, With("one", Site("one", 60, "api.one.example")))["one"];
        Assert.True((await client.GetAsync("https://api.one.example/", default)).Known);
        foreach (var same in new[] { "HTTPS://API.One.Example/", "https://api.one.example:443/", " https://api.one.example/other" })
            Assert.Equal("wayPoint read one a moment ago. It can read again at 10:01Z.", (await client.GetAsync(same, default)).CantTell);
        Assert.Single(server.Asked);
    }

    /// <summary>Of a length not told beforehand, with what was read of it.</summary>
    private sealed class Long(long length) : Stream
    {
        public long Given;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var now = (int)Math.Min(count, length - Given);
            Array.Fill(buffer, (byte)'a', offset, now);
            Given += now;
            return now;
        }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task An_answer_above_its_site_s_length_is_not_taken_told_beforehand_or_found_on_the_way()
    {
        const int most = 100_000;
        Long body = null!;
        long? told = null;
        var server = new Server(_ =>
        {
            var answer = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body) };
            answer.Content.Headers.ContentLength = told;
            return answer;
        });
        var clients = Clients(server, With("one", Site("one", 1, "api.one.example") with { LongestAnswer = most }), With("two", Site("two", 1, "api.two.example")));
        async Task<string?> Said(string plugin, long length, bool tells)
        {
            (body, told) = (new(length), tells ? length : null);
            _clock.Advance(TimeSpan.FromSeconds(1));
            return (await clients[plugin].GetAsync($"https://api.{plugin}.example/", default)).CantTell;
        }
        Assert.Equal("too long", await Said("one", most + 1, tells: true));
        Assert.Equal(0, body.Given);
        Assert.Equal("too long", await Said("one", 50 * most, tells: false));
        Assert.InRange(body.Given, most, 2 * most);
        Assert.Null(await Said("one", most, tells: true));
        Assert.Null(await Said("one", most, tells: false));
        // The others keep the shared limit.
        Assert.Null(await Said("two", 50 * most, tells: true));
        Assert.Equal(["fr24: 8388608", "adsblol: 8388608", "forecast: 4194304"], OutsideLimits.Sites.All.Where(s => s.Limit.LongestAnswer is not null).Select(s => $"{s.Plugin}: {s.Limit.LongestAnswer}"));
    }

    [Theory]
    [InlineData("https://api.two.example/")]
    [InlineData("https://api.one.example/other")]
    [InlineData("http://api.one.example/")]
    public async Task A_redirect_is_not_followed(string to)
    {
        var server = new Server(_ => new(HttpStatusCode.Redirect) { Headers = { Location = new(to) } });
        var clients = Clients(server, With("one", Site("one", 1, "api.one.example")), With("two", Site("two", 1, "api.two.example")));
        Assert.Equal("status 302", (await clients["one"].GetAsync("https://api.one.example/", default)).CantTell);
        Assert.Single(server.Asked);
    }

    /// <summary>The program's own client does not follow one by itself either: seen on a server of the test's own on this PC.</summary>
    [Fact]
    public async Task The_client_of_the_plugins_follows_no_redirect_and_keeps_no_cookie()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var home = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
        var asked = Task.Run(async () =>
        {
            var all = new List<string>();
            for (var i = 0; i < 2; i++)
            {
                using var socket = await listener.AcceptTcpClientAsync();
                await using var stream = socket.GetStream();
                var bytes = new byte[4096];
                all.Add(Encoding.ASCII.GetString(bytes, 0, await stream.ReadAsync(bytes)));
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 302 Found\r\nLocation: {home}elsewhere\r\nSet-Cookie: who=example; Path=/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
            }
            return all;
        });
        using var http = PluginOutside.ClientOf(new(null, TimeProvider.System, _ => { }, OutsideLimits.Sites));
        for (var i = 0; i < 2; i++) Assert.Equal(HttpStatusCode.Redirect, (await http.GetAsync(home)).StatusCode);
        Assert.All(await asked, a => Assert.True(a.StartsWith("GET / ") && !a.Contains("Cookie"), a));
    }

    [Fact]
    public async Task A_refusal_and_an_answer_that_is_none_are_said_without_the_address()
    {
        var status = HttpStatusCode.NotFound;
        var server = new Server(_ => status == HttpStatusCode.OK ? throw new HttpRequestException("https://api.one.example/marker") : new(status));
        var client = Clients(server, With("one", Site("one", 1, "api.one.example")))["one"];
        async Task<string?> Said()
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            return (await client.GetAsync("https://api.one.example/marker", default)).CantTell;
        }
        Assert.Equal("status 404", await Said());
        status = HttpStatusCode.OK;
        Assert.Equal(nameof(HttpRequestException), await Said());
        status = HttpStatusCode.TooManyRequests;
        Assert.Equal("Example one asked wayPoint to wait. It can ask again at 10:02Z.", await Said());
        Assert.Equal("Example one asked wayPoint to wait. It can ask again at 10:02Z.", await Said());
        Assert.Equal(3, server.Asked.Count);
    }

    // X34, risk 5, K7.5.

    [Fact]
    public async Task Two_networks_are_each_read_at_their_own_pace()
    {
        var times = new Dictionary<string, List<TimeSpan>> { ["fast.example"] = [], ["slow.example"] = [] };
        var began = _clock.GetUtcNow();
        var server = new Server(r =>
        {
            times[r.RequestUri!.Host].Add(_clock.GetUtcNow() - began);
            return new(HttpStatusCode.OK) { Content = new StringContent("{}") };
        });
        var clients = Clients(server, With("fast", Site("fast", 15, "fast.example") with { ReadsAgain = true }), With("slow", Site("slow", 60, "slow.example") with { ReadsAgain = true }));
        // Each asks far too often. A wait that is let in at the last seconds of a gap goes out when the gap is over.
        List<Task> asked = [];
        for (var second = 0; second < 240; second++)
        {
            foreach (var id in new[] { "fast", "slow" }) if (second % 15 is 0 or 5) asked.Add(clients[id].GetAsync($"https://{id}.example/feed", default));
            _clock.Advance(TimeSpan.FromSeconds(1));
        }
        await Task.WhenAll(asked);
        Assert.Equal(Enumerable.Range(0, 16).Select(i => TimeSpan.FromSeconds(15 * i)), times["fast.example"]);
        Assert.Equal(Enumerable.Range(0, 4).Select(i => TimeSpan.FromSeconds(60 * i)), times["slow.example"]);
    }

    private sealed class Changing(PluginManifest first, PluginManifest then) : IPlugin
    {
        private int _asked;
        public PluginManifest Manifest => _asked++ == 0 ? first : then;
    }

    [Fact]
    public void A_site_without_a_gap_is_refused_and_none_changes_its_own_later()
    {
        var feed = Site("feed", 60, "feed.example") with { ReadsAgain = true };
        const string wrong = "it declares an outside site that is not valid";
        foreach (var gap in new[] { TimeSpan.Zero, TimeSpan.FromSeconds(-15), TimeSpan.FromMilliseconds(999), TimeSpan.MaxValue })
        {
            var plugins = Made(With("network", feed with { Gap = gap }));
            Assert.Equal(wrong, Registries.Start(plugins, _ => { }).All.Single().Failed);
            Assert.All(PluginRegistry.SitesDeclaredBy(plugins).All, s => Assert.Null(s.Plugin));
        }
        var sites = PluginRegistry.SitesDeclaredBy([() => new Changing(With("network", feed), With("network", feed with { Gap = TimeSpan.FromSeconds(1) }))]);
        Assert.Equal(TimeSpan.FromSeconds(60), sites["feed"].Limit.Gap);
        Assert.Equal(TimeSpan.FromSeconds(60), sites["feed"].Limit.Gap);
    }

    // X5, risk 3.

    [Fact]
    public void A_host_or_a_site_of_another_is_refused_and_so_are_wayPoint_s_own()
    {
        const string held = "it claims what another one holds", wrong = "it declares an outside site that is not valid";
        var pilots = Site("pilots") with { Use = SiteUse.PilotsPages };
        static PluginManifest Asks(PluginManifest m) => m with
        { Settings = [new("site", SettingKind.Account, "Site") { Saved = m.Id, Shapes = [new(ShapeKind.Address, 1, 300)] }] };
        (PluginManifest Manifest, string? Failed)[] all =
        [
            (Asks(With("one", Site("one", 15, "api.one.example"), pilots)), null),
            (With("two", Site("two", 15, "two.example", "api.one.example")), held),
            // For another use, only claimed, and under the same key in other letters.
            (With("three", Site("three", 15, "api.one.example") with { Use = SiteUse.Pages }), held),
            (With("four") with { Claims = [new(ClaimKind.Host, "api.one.example")] }, held),
            (With("five", Site("ONE", 15, "five.example")), held),
            // Every page that is nobody's belongs to one.
            (Asks(With("six", pilots with { Key = "other" })), held),
            (With("seven", Site("WayPoint", 15, "seven.example")), wrong), (With("eight", Site("waypointfile", 15, "eight.example")), wrong),
            (With("thirteen", Site("appVersions", 15, "thirteen.example")), wrong), (With("fourteen", Site("fourteen", 15, "raw.githubusercontent.com")), wrong),
            (With("nine", Site("nine", 15, "github.com")), wrong), (With("ten", Site("ten", 15, "objects.githubusercontent.com")), wrong),
            (With("eleven") with { Claims = [new(ClaimKind.Host, "github.com")] }, "it claims something that is not valid"),
            // What a refused one named is held by nobody.
            (With("twelve", Site("two", 15, "two.example")), null),
        ];
        var plugins = Made([.. all.Select(a => a.Manifest)]);
        Assert.Equal(all.Select(a => a.Failed), Registries.Start(plugins, _ => { }).All.Select(p => p.Failed));
        // The limiter has the same ones.
        Assert.Equal(["one: one", "one: pilots", "twelve: two", ": WayPoint", ": WayPointFile", ": AppVersions", ": AppProject"], PluginRegistry.SitesDeclaredBy(plugins).All.Select(s => $"{s.Plugin}: {s.Limit.Key}"));
    }

    [Fact]
    public void A_site_that_is_not_in_order_is_refused()
    {
        var good = Site("feed", 15, "feed.example");
        PluginManifest Of(params PluginSite[] sites) => With("network", sites);
        Assert.Null(ManifestCheck.Refuse(Of(good, good with { Key = "atis", PathPart = "atis" }, good with { Key = "page", Use = SiteUse.Pages }, good with { Key = "press", Use = SiteUse.Presses, Hosts = [] })));
        PluginSite[] wrong =
        [
            null!, good with { Key = "" }, good with { Key = "two words" }, good with { Key = "*" }, good with { Key = null! }, good with { Name = "" }, good with { Name = "Two\nlines" }, good with { Name = null! },
            good with { Did = "" }, good with { Did = "read\u202E" }, good with { Again = "" }, good with { Again = new string('a', 41) },
            good with { PerHour = 0 }, good with { PerDay = 0 }, good with { PerHour = -1 }, good with { PerDay = 999 }, good with { Use = (SiteUse)9 },
            good with { Hosts = [] }, good with { Hosts = null! }, good with { Hosts = [null!] }, good with { Hosts = [.. Enumerable.Range(0, 11).Select(i => $"h{i}.example")] },
            .. new[] { "", "https://feed.example", "Feed.example", "feed.example.", "feed.example:443", "user@feed.example", "feed.example/a", "*.example", "127.0.0.1", "[::1]", "localhost", "feed.example\n" }.Select(h => good with { Hosts = [h] }),
            good with { PathPart = "" }, good with { PathPart = "a/b" }, good with { Use = SiteUse.Pages, PathPart = "atis" }, good with { Use = SiteUse.Presses },
            good with { LongestAnswer = 0 }, good with { LongestAnswer = -1 }, good with { LongestAnswer = PluginOutside.MostBytes + 1 }, good with { Use = SiteUse.Pages, LongestAnswer = 1000 },
            good with { LongestWait = TimeSpan.Zero }, good with { LongestWait = PluginOutside.Limit + TimeSpan.FromSeconds(1) }, good with { Use = SiteUse.Pages, LongestWait = TimeSpan.FromSeconds(1) },
            // The pilot's address, where the pilot is asked for none.
            good with { Use = SiteUse.PilotsPages, Hosts = [] },
        ];
        Assert.All(wrong, s => Assert.Equal("it declares an outside site that is not valid", ManifestCheck.Refuse(Of(s))));
        Assert.Equal("it declares an outside site that is not valid", ManifestCheck.Refuse(Of() with { Sites = null! }));
        Assert.Equal("it declares an outside site that is not valid", ManifestCheck.Refuse(Of([.. Enumerable.Range(0, 11).Select(i => Site($"s{i}", 15, $"h{i}.example"))])));
        // Each use has its capability.
        Assert.Equal("it declares an outside site that is not valid", ManifestCheck.Refuse(Of(good) with { Capabilities = [Capability.PageWindow] }));
        Assert.Equal("it declares an outside site that is not valid", ManifestCheck.Refuse(Of(good with { Use = SiteUse.Pages }) with { Capabilities = [Capability.OutsideHttp] }));
        foreach (var second in new[] { good, good with { Key = "FEED", Hosts = ["other.example"] }, good with { Key = "other" }, good with { Hosts = ["other.example", "other.example"], Key = "other" } })
            Assert.Equal("it declares an outside site twice", ManifestCheck.Refuse(Of(good, second)));
    }

    [Fact]
    public void A_page_that_is_nobody_s_does_not_open()
    {
        var pages = new ScriptedPages();
        var calls = new OutsideCalls(null, _clock, _ => { }, PluginRegistry.SitesDeclaredBy(Made(With("one", Site("one", 1, "one.example") with { Use = SiteUse.Pages }))));
        using var gated = new OutsidePages(pages, calls, _clock);
        var ends = new List<PageEnd>();
        IPageWindow Open(string address) => gated.Open(new("A page", new(address), new([new(address)]), ""), ends.Add);
        Open("https://elsewhere.example/").Go(new("https://elsewhere.example/again"));
        Assert.Empty(pages.Windows);
        Assert.Equal([PageEnd.Limited], ends);
        // Who looks first is told the same.
        Assert.Equal("wayPoint did not ask this service: its plugin is not in use.", gated.Until(new("https://elsewhere.example/"))?.Words);
        Assert.Null(gated.Until(new("http://127.0.0.1:1/")));
        Open("https://one.example/");
        Assert.Single(pages.Windows);
        Assert.Equal(1, calls.Today()["one"]);
    }
}
