using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Booking;
using WayPoint.Core.Network;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using WayPoint.Plugins;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>K8: where the pilot signs in and the windows of a plugin, by declaration. No page is opened: the windows are scripted.</summary>
public sealed class SignInTests
{
    private const string Pilots = "airline.example";

    /// <summary>A plugin with a sign-in, and the windows it is handed.</summary>
    private sealed class Signs(PluginManifest manifest) : IPlugin, ISignInPage
    {
        public IPluginHost Host = null!;
        public IOwnPages Pages => Host.Get<IOwnPages>();
        public PluginManifest Manifest => manifest;
        public void Start(IPluginHost host) => Host = host;
        public Answer<SignInLook> Judge(SeenPage page) => Answer.Of(new SignInLook(true));
    }

    private static PluginManifest With(string id) => Manifested(id, PluginKind.Network, Capability.PageWindow) with
    {
        Sites = [new(id, $"Example {id}", TimeSpan.FromSeconds(1), 1000, 9000, $"opened {id}", "open it") { Use = SiteUse.Pages, Hosts = [$"{id}.example"] }],
        SignIn = new(id, $"Sign in to {id}", $"{id}.example", "/start", "look") { Hosts = [$"login.{id}.example"], ByPress = true },
    };

    private static PluginManifest AtThePilots(string id) => Manifested(id, PluginKind.Network, Capability.PageWindow) with
    {
        Settings = [new("site", SettingKind.Account, "Site") { Saved = id, Shapes = [new(ShapeKind.Address, 1, 300)] }],
        Sites = [new(id, $"Example {id}", TimeSpan.FromSeconds(1), 1000, 9000, $"opened {id}", "open it") { Use = SiteUse.PilotsPages }],
        SignIn = new(id, $"Sign in to {id}", null, "/start", "look"),
    };

    /// <summary>These plugins and their windows, as the program puts them together.</summary>
    private static (PluginRegistry Registry, PluginPages Pages, ScriptedPages Windows) Made(string? pilots, params IPlugin[] plugins)
    {
        var windows = new ScriptedPages();
        PluginRegistry registry = null!;
        var pages = new PluginPages(windows, () => registry) { PilotsHost = _ => pilots };
        var parts = Services.HostParts(new FixtureLoopback(Path.GetTempPath(), () => TimeSpan.Zero), PluginPc.Invented(Path.GetTempPath(), _ => null), PluginOutside.Nothing, pages);
        registry = Registries.Start(plugins.Select(p => (Func<IPlugin>)(() => p)), _ => { }, parts, new() { SimLoop = TimeSpan.FromSeconds(30) });
        return (registry, pages, windows);
    }

    private static PluginPages BuiltInPages(string pilots = Pilots)
    {
        var registry = Support.BuiltIns();
        return new(null, () => registry) { PilotsHost = _ => pilots };
    }

    public static TheoryData<string> Keys => [SessionSite.SimBrief, SessionSite.Vamsys, SessionSite.Vatsim];

    /// <summary>What a sign-in carries in its address, such as a code, is the pilot's session: the plugin gets the page and no more.</summary>
    [Fact]
    public async Task A_plugin_gets_the_page_s_address_without_its_query()
    {
        SeenPage? seen = null;
        var (_, pages, _) = Made(null, new Judges(With("one"), page => seen = page));
        await pages.SignIn("one")!.Judge(new(1, new("https://login.one.example/back?code=made-up-code&state=x#made-up-code"), "{}"));
        Assert.Equal(("https://login.one.example/back", "https://one.example/start"), (seen!.Address, seen.Start));
    }

    private sealed class Judges(PluginManifest manifest, Action<SeenPage> sees) : IPlugin, ISignInPage
    {
        public PluginManifest Manifest => manifest;
        public Answer<SignInLook> Judge(SeenPage page)
        {
            sees(page);
            return Answer.Of(new SignInLook(true));
        }
    }

    // X15, risk 1: a window stays with its plugin, and gives only what its script returned.

    [Theory]
    [InlineData("https://two.example/start")]
    [InlineData("https://login.two.example/start")]
    // The sign-in may lead there, but no window begins there.
    [InlineData("https://login.one.example/start")]
    [InlineData("https://one.example.two.example/start")]
    [InlineData("https://one.example./start")]
    [InlineData("https://name@one.example/start")]
    [InlineData("https://one.example:444/start")]
    [InlineData("http://one.example/start")]
    [InlineData("http://127.0.0.1:1/start")]
    [InlineData("https://airline.example/start")]
    [InlineData("file:///C:/Example")]
    [InlineData("/start")]
    public void A_window_for_an_address_that_is_not_the_plugin_s_is_refused(string address)
    {
        var one = new Signs(With("one"));
        var (_, _, windows) = Made(Pilots, one, new Signs(With("two")), new Signs(AtThePilots("three")));
        Assert.Equal("not an address of a declared page", one.Pages.Open(address, "look").CantTell);
        Assert.Empty(windows.Windows);
    }

    [Fact]
    public async Task A_plugin_s_own_window_shows_its_own_hosts_and_gives_its_script_s_answer()
    {
        const string look = """{"do":"look"}""";
        var one = new Signs(With("one"));
        var (_, _, windows) = Made(null, one);
        Assert.True(one.Pages.Open("https://one.example/any?a=b", "look").Is(out var window));
        var request = windows.Window.Request;
        Assert.Equal(("Example one · wayPoint", "https://one.example/any?a=b", "one"), (request.Title, request.Start.AbsoluteUri, request.Plugin));
        Assert.Equal([PageVerdict.Load, PageVerdict.Load, PageVerdict.Refuse], new[] { "https://one.example/x", "https://login.one.example/x", "https://two.example/x" }
            .Select(a => request.Rules.Page(new(a), clicked: false)));
        windows.Says = _ => new { said = 1 };
        Assert.True((await window.AskAsync(look, default)).Is(out var said));
        Assert.Equal("""{"said":1}""", said);
        windows.Window.Check = true;
        Assert.Equal("a security check stands before the page", (await window.AskAsync(look, default)).CantTell);
        window.Close();
        Assert.True(windows.Window.Closed);
        Assert.Equal("the window is gone", (await window.AskAsync(look, default)).CantTell);
    }

    [Fact]
    public void No_member_gives_a_cookie_a_header_or_the_profile_folder()
    {
        static IEnumerable<string> Of(Type type) => type.GetMethods().Select(m => $"{m.Name}({string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name))})").Order();
        Assert.Equal(["Open(String, String)"], Of(typeof(IOwnPages)));
        Assert.Equal(["AskAsync(String, CancellationToken)", "Close()"], Of(typeof(IOwnWindow)));
        Assert.Equal(typeof(Task<Answer<string>>), typeof(IOwnWindow).GetMethod("AskAsync")!.ReturnType);
        Assert.Equal(["Address", "Json", "SignInStep", "Start"], typeof(SeenPage).GetProperties().Select(p => p.Name).Order());
    }

    [Fact]
    public void The_pilot_s_address_is_for_the_one_plugin_that_has_those_pages_and_never_another_s_host()
    {
        var (two, three) = (new Signs(With("two")), new Signs(AtThePilots("three")));
        var (_, pages, _) = Made(Pilots, two, three);
        Assert.Equal("https://airline.example/start", pages.SignIn("three")!.Start.AbsoluteUri);
        Assert.False(two.Pages.Open("https://airline.example/start", "look").Known);
        // The pilot typed the address of a site that is another plugin's: its sign-in there is not this one's to see.
        foreach (var held in new[] { "two.example", "login.two.example" })
        {
            var (_, other, windows) = Made(held, two, three);
            Assert.Null(other.SignIn("three"));
            Assert.False(three.Pages.Open($"https://{held}/start", "look").Known);
            Assert.Empty(windows.Windows);
        }
        Assert.Null(Made(null, two, three).Pages.SignIn("three"));
    }

    [Fact]
    public void A_plugin_s_window_takes_a_turn_at_its_own_site_or_is_not_opened()
    {
        var calls = new OutsideCalls(null, new ManualClock(), _ => { }, OutsideLimits.Sites);
        var windows = new ScriptedPages();
        var gate = new OutsidePages(windows, calls, new ManualClock());
        List<PageEnd> ended = [];
        void Open(string plugin, string address) =>
            gate.Open(new("Example", new(address), new([new("https://my.vatsim.net")]), "") { Plugin = plugin }, ended.Add);
        Open("simbrief", "https://my.vatsim.net/pilots/flightplan");
        Open("vamsys", "https://my.vatsim.net/pilots/flightplan");
        Open("vatsim", "https://airline.example/");
        Open("nobody", "https://my.vatsim.net/pilots/flightplan");
        Assert.Equal((0, 4), (windows.Windows.Count, ended.Count(e => e == PageEnd.Limited)));
        Open("vatsim", "https://my.vatsim.net/pilots/flightplan");
        Assert.Equal((1, 4), (windows.Windows.Count, ended.Count));
    }

    [Fact]
    public void A_plugin_that_is_refused_or_failed_gets_no_window_and_nothing_throws()
    {
        var one = new Signs(With("one"));
        var (registry, pages, windows) = Made(null, one, new Signs(With("two") with { SignIn = With("two").SignIn! with { Site = "one" } }));
        Assert.Equal([null, "it claims what another one holds"], registry.All.Select(p => p.Failed));
        Assert.Equal("Sign in to one · wayPoint", pages.SignIn("one")!.Title);
        var own = one.Pages;
        // It asks for what it did not declare, and is out from then on.
        Assert.Throws<ServiceRefusedException>(() => one.Host.Get<IOutsideClient>());
        Assert.Null(pages.SignIn("one"));
        Assert.Null(pages.SignIn("two"));
        Assert.Equal("not an address of a declared page", own.Open("https://one.example/start", "look").CantTell);
        Assert.Empty(windows.Windows);
    }

    // X16, risk 2: a script is a text that was built in.

    [Fact]
    public void Every_script_is_the_core_s_own_words_and_a_file_built_into_the_plugins()
    {
        var plugins = typeof(BuiltIn).Assembly;
        var files = plugins.GetManifestResourceNames().Where(f => f.EndsWith(".js", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["WayPoint.Plugins.SimBrief.planning.js", "WayPoint.Plugins.SimBrief.signIn.js", "WayPoint.Plugins.Vamsys.booking.js", "WayPoint.Plugins.Vamsys.events.js", "WayPoint.Plugins.Vamsys.jumpseat.js", "WayPoint.Plugins.Vamsys.list.js", "WayPoint.Plugins.Vamsys.signIn.js", "WayPoint.Plugins.Vamsys.switch.js", "WayPoint.Plugins.Vatsim.filing.js", "WayPoint.Plugins.Vatsim.signIn.js"], files);
        // The planning page's, the lists' and the filing form's own presses have their tests: PlanningPluginTests, AirlinePagesTests, AirlinePressScriptTests, and one below.
        foreach (var (site, file) in new[] { SessionSite.SimBrief, SessionSite.Vamsys, SessionSite.Vatsim }.Zip(files.Where(f => f.EndsWith(".signIn.js", StringComparison.Ordinal))))
        {
            using var text = new StreamReader(plugins.GetManifestResourceStream(file)!);
            var script = text.ReadToEnd();
            // Whoever the pilot is, the script is the same.
            foreach (var pilots in new[] { Pilots, "other.example" })
                Assert.Equal("function (command) {\n" + PageSigns.Robot + PageSigns.SignIn + script + "\n}", BuiltInPages(pilots).SignIn(site)!.Script);
            Assert.Equal("""{"do":"look"}""", BuiltInPages().SignIn(site)!.Look);
            // It reads and does nothing on the page: no press, no value set, nothing kept or sent.
            Assert.DoesNotMatch(@"\.click\(|dispatchEvent|\.submit\(|cookie|localStorage|sessionStorage|fetch\(|XMLHttp|\beval\b|new Function|innerHTML|\.value\s*=[^=]", script);
        }
    }

    [Theory]
    [InlineData("other")]
    [InlineData("../look")]
    [InlineData("SimBrief.signIn")]
    [InlineData("Look")]
    [InlineData("look.js")]
    [InlineData("function () { }")]
    [InlineData("")]
    public void A_name_that_is_no_file_of_the_plugin_s_own_folder_gives_no_window(string script)
    {
        var one = new Signs(With("one"));
        var (_, _, windows) = Made(null, one);
        Assert.Equal("no such script", one.Pages.Open("https://one.example/start", script).CantTell);
        Assert.Empty(windows.Windows);
    }

    [Fact]
    public async Task A_command_is_a_value_and_never_a_part_of_the_script()
    {
        var one = new Signs(With("one"));
        var asked = new Asked();
        PluginRegistry registry = null!;
        var pages = new PluginPages(asked, () => registry);
        registry = Registries.Start([() => one], _ => { }, (plugin, _) => pages.For(plugin));
        Assert.True(one.Pages.Open("https://one.example/start", "look").Is(out var window));
        foreach (var no in new[] { "", "command)", "{}); alert(1); ({}", "function () { }", "{\"do\":\"look\"} x" })
            Assert.Equal("the command is not JSON", (await window.AskAsync(no, default)).CantTell);
        Assert.Empty(asked.Commands);
        await window.AskAsync("{ \"a\": \"</script>\" }", default);
        Assert.Equal("""{"a":"\u003C/script\u003E"}""", Assert.Single(asked.Commands));
    }

    private sealed class Asked : IPageWindowHost, IPageWindow
    {
        public List<string> Commands { get; } = [];
        public Func<bool> MayShow { get; set; } = () => true;
        public IPageWindow Open(PageRequest request, Action<PageEnd> ended) => this;
        public Task<PageAnswer?> AskAsync(string command, bool acts, int? document = null)
        {
            Commands.Add(command);
            return Task.FromResult<PageAnswer?>(null);
        }
        public void Go(Uri address) { }
        public void Front() { }
        public void Hide() { }
        public void Close() { }
        public void Dispose() { }
    }

    private static JsonObject Look(string site) => site switch
    {
        SessionSite.SimBrief => new() { ["ready"] = true, ["signIn"] = false, ["robot"] = false, ["buttons"] = 1, ["airframes"] = new JsonArray(new JsonObject { ["value"] = "77_7", ["text"] = "My own twin" }) },
        SessionSite.Vamsys => new() { ["ready"] = true, ["signIn"] = false, ["robot"] = false, ["path"] = "/phoenix/flight-center/routes", ["additionalBooking"] = false, ["listRead"] = true, ["from"] = null, ["aircraft"] = null },
        _ => new() { ["ready"] = true, ["signIn"] = false, ["robot"] = false, ["buttons"] = 1 },
    };

    [Theory]
    [MemberData(nameof(Keys))]
    public async Task An_answer_with_a_wrong_type_or_without_a_part_says_nothing(string site)
    {
        var page = BuiltInPages().SignIn(site)!;
        async Task<SessionState?> Says(string? json) => (await page.Judge(new(1, page.Start, json))).State;
        Assert.Equal(SessionState.SignedIn, await Says(Look(site).ToJsonString()));
        foreach (var name in Look(site).Select(p => p.Key).ToList())
        {
            foreach (var wrong in new[] { "\"x\"", "1.5", "{}", "[1]" })
            {
                // A text is what these two are.
                if (wrong == "\"x\"" && name is "from" or "aircraft") continue;
                var changed = Look(site);
                changed[name] = JsonNode.Parse(wrong);
                Assert.Null(await Says(changed.ToJsonString()));
            }
            if (name == "airframes") continue;
            var without = Look(site);
            without.Remove(name);
            Assert.Null(await Says(without.ToJsonString()));
        }
        foreach (var json in new[] { null, "", "null", "[]", "1", "\"signedIn\"", "{", "{}" }) Assert.Null(await Says(json));
    }

    [Theory]
    [InlineData("/phoenix/notams", false, true, SessionState.SignedIn)]
    [InlineData("/phoenix/flight-center/routes", true, false, SessionState.SignedIn)]
    [InlineData("/phoenix/notams", false, false, null)]
    public async Task Notices_the_pilot_must_read_are_shown_to_one_who_is_signed_in(string path, bool said, bool listed, SessionState? expected)
    {
        var page = BuiltInPages().SignIn(SessionSite.Vamsys)!;
        var look = Look(SessionSite.Vamsys);
        (look["path"], look["listRead"], look["notices"]) = (path, false, new JsonObject { ["said"] = said, ["listed"] = listed, ["unread"] = null });
        Assert.Equal(expected, (await page.Judge(new(1, new(page.Start, path), look.ToJsonString()))).State);
    }

    // K8.1: each judges as the core's own steps do, for every page a window may come to.

    private static readonly bool[] Both = [false, true];

    private static async Task Same(string site, IReadOnlyList<string> addresses, IEnumerable<(string Json, Func<Uri, Uri, SessionState?> Core)> looks)
    {
        var page = BuiltInPages().SignIn(site)!;
        HashSet<string> seen = [];
        foreach (var (json, core) in looks)
            foreach (var address in addresses.Select(a => new Uri(page.Start, a)))
            {
                var expected = core(address, page.Start);
                seen.Add($"{expected}");
                Assert.True(expected == (await page.Judge(new(1, address, json))).State, $"{address} {json}");
            }
        Assert.Equal(["", "SignedIn", "SignedOut"], seen.Order());
    }

    private static readonly string[] Steps = ["/two-factor-challenge", "/forgot-password", "/"];

    [Fact]
    public Task SimBrief_s_page_is_judged_as_before() => Same(SessionSite.SimBrief,
        ["/options/custom", "/options/custom?orig=XEXA", "/briefing/latest", "https://www.simbrief.com/options/custom", "https://identity.api.navigraph.com/login", .. Steps],
        from ready in Both from signIn in Both from robot in Both from buttons in new[] { 0, 1, 2 }
        let json = JsonSerializer.Serialize(new { ready, signIn, robot, buttons, origin = 1.5, fields = new { }, airframes = Array.Empty<object>() })
        select (json, (Func<Uri, Uri, SessionState?>)((a, start) => PlanPageScript.Session(PlanPageScript.Parse(json)!, a, start))));

    [Fact]
    public Task VATSIM_s_page_is_judged_as_before() => Same(SessionSite.Vatsim,
        ["/pilots/flightplan", "/pilots/flightplan?raw=x", "/pilots", "https://auth.vatsim.net/pilots/flightplan", .. Steps],
        from ready in Both from signIn in Both from robot in Both from buttons in new[] { 0, 1, 2 }
        let json = JsonSerializer.Serialize(new { ready, signIn, robot, buttons, origin = 1.5, errors = 0, usable = 0, fields = new { } })
        select (json, (Func<Uri, Uri, SessionState?>)((a, start) => FilingSteps.Session(FilingPageScript.Parse(json)!, a, start, VatsimForm.SignInHosts))));

    [Fact]
    public Task VAMSYS_s_pages_are_judged_as_before()
    {
        string[] pages = ["/phoenix/flight-center/routes", "/phoenix/flight-center/routes/", "/phoenix/flight-center/dispatch/12/34", "/phoenix/flight-center/dispatch/12",
            "/phoenix/flight-center/dispatch/12/34/", "/phoenix/flight-center/booking", "/phoenix/flight-center/booking/A-12", "/phoenix/flight-center/booking/a/b",
            "/phoenix/flight-center/booking/" + new string('a', 33), "/select", "/select/", "/phoenix", "https://vamsys.io/select", .. Steps];
        return Same(SessionSite.Vamsys, pages,
            from ready in Both from signIn in Both from robot in Both from additional in Both from list in Both from text in new string?[] { null, "XEXA" }
            from path in pages.Select(p => new Uri(new("https://airline.example"), p).AbsolutePath).Distinct()
            let json = JsonSerializer.Serialize(new BookingLook(ready, 1, path, signIn, additional, list, [], 0, false, text, null, null, 0, null, null, null, [], null, false, false, 0, [], robot), JsonSerializerOptions.Web)
            select (json, (Func<Uri, Uri, SessionState?>)((a, _) => BookingSteps.Session(BookingPageScript.Parse(json)!, a, VamsysPages.Paths))));
    }

    /// <summary>A page's answer is read up to a limit; a longer one is neither parsed nor handed to a plugin.</summary>
    [Fact]
    public async Task An_answer_over_the_limit_says_nothing_and_one_at_it_is_read()
    {
        const int most = 64 * 1024;
        const string look = """{"do":"look"}""";
        static string Long(string json, int length) => json + new string(' ', length - json.Length);
        foreach (var site in new[] { SessionSite.SimBrief, SessionSite.Vamsys, SessionSite.Vatsim })
        {
            var page = BuiltInPages().SignIn(site)!;
            Assert.Equal(SessionState.SignedIn, (await page.Judge(new(1, page.Start, Long(Look(site).ToJsonString(), most)))).State);
            Assert.Null((await page.Judge(new(1, page.Start, Long(Look(site).ToJsonString(), most + 1)))).State);
        }
        var one = new Signs(With("one"));
        var (_, _, windows) = Made(null, one);
        Assert.True(one.Pages.Open("https://one.example/start", "look").Is(out var window));
        // {"said":""} is eleven characters.
        windows.Says = _ => new { said = new string('x', most - 11) };
        Assert.True((await window.AskAsync(look, default)).Is(out var whole));
        Assert.Equal(most, whole!.Length);
        windows.Says = _ => new { said = new string('x', most - 10) };
        Assert.Equal("the page's answer is too long", (await window.AskAsync(look, default)).CantTell);
    }

    /// <summary>As many airframes as are read, each as long as the page's script lets it be, written out with every letter escaped.</summary>
    [Fact]
    public async Task The_longest_list_of_airframes_is_read_and_what_is_over_is_cut()
    {
        var registry = Support.BuiltIns();
        List<PageOption> listed = [];
        var page = new PluginPages(null, () => registry, listed: (_, all) => listed = [.. all]).SignIn(SessionSite.SimBrief)!;
        async Task<int> Read(int count, string value, string text)
        {
            var look = Look(SessionSite.SimBrief);
            look["airframes"] = new JsonArray([.. Enumerable.Range(0, count).Select(_ => (JsonNode)new JsonObject { ["value"] = value, ["text"] = text })]);
            var json = look.ToJsonString();
            Assert.Equal(SessionState.SignedIn, (await page.Judge(new(1, page.Start, json))).State);
            return json.Length;
        }
        // A real one: 100 with a number for a value and a name as long as is shown.
        Assert.True(await Read(100, "1234567_1234567890123", new string('x', 60)) < 16 * 1024);
        Assert.Equal(100, listed.Count);
        await Read(100, new string('7', 41), new string('é', 60));
        Assert.Equal((100, new string('é', 60)), (listed.Count, listed[0].Text));
        await Read(150, new string('7', 300), "My own twin");
        Assert.Equal((100, new string('7', 41)), (listed.Count, listed[0].Value));
    }

    // K8.3: the airframes come from the page of the plugin that lists them.

    [Fact]
    public async Task The_airframes_a_page_lists_are_handed_on_with_its_site_and_the_window_waits_for_them()
    {
        var registry = Support.BuiltIns();
        List<(string Site, string Listed)> listed = [];
        var pages = new PluginPages(null, () => registry, listed: (site, all) => listed.AddRange(all.Select(a => (site, $"{a.Value}: {a.Text}"))));
        var page = pages.SignIn(SessionSite.SimBrief)!;
        var look = Look(SessionSite.SimBrief);
        look["airframes"] = new JsonArray();
        Assert.Equal((SessionState.SignedIn, true), await page.Judge(new(1, page.Start, look.ToJsonString())));
        Assert.Empty(listed);
        look["airframes"] = new JsonArray(new JsonObject { ["value"] = "77_7", ["text"] = "My\u0007 own " + new string('x', 80) });
        Assert.Equal((SessionState.SignedIn, false), await page.Judge(new(1, page.Start, look.ToJsonString())));
        Assert.Equal((SessionSite.SimBrief, "77_7: My own " + new string('x', 52) + "…"), Assert.Single(listed));
    }

    // Risk 4: the rule for look-alikes holds for every declared site.

    [Theory]
    [MemberData(nameof(Keys))]
    public void An_address_made_to_look_like_a_declared_one_is_refused(string site)
    {
        var rules = BuiltInPages().SignIn(site)!.Rules;
        var manifest = Support.BuiltIns().All.Select(p => p.Manifest!).Single(m => m.SignIn?.Site == site);
        var hosts = manifest.Sites.Where(s => s.Use == SiteUse.Pages).SelectMany(s => s.Hosts).Concat(manifest.SignIn!.Hosts).Append(manifest.SignIn.Host ?? Pilots).Distinct().ToList();
        Assert.True(hosts.Count > 1);
        foreach (var host in hosts)
        {
            Assert.Equal(PageVerdict.Load, rules.Page(new($"https://{host}/x"), clicked: false));
            foreach (var like in new[] { $"https://{host}.example.com/", $"https://{host}./", $"https://name@{host}/", $"http://{host}/", $"https://{host}:444/" })
                Assert.Equal(PageVerdict.Refuse, rules.Page(new(like), clicked: true));
        }
        // No other site's page loads there; a link the pilot clicked goes to their browser.
        foreach (var other in new[] { "my.vatsim.net", "dispatch.simbrief.com", "airline.example", "example.com" }.Except(hosts))
            Assert.Equal((PageVerdict.Refuse, PageVerdict.Browser), (rules.Page(new($"https://{other}/"), clicked: false), rules.Page(new($"https://{other}/"), clicked: true)));
    }

    // K8.2, risk 5: each state arrives under its own key.

    [Fact]
    public async Task Three_sites_with_three_states_say_them_under_their_own_keys()
    {
        var registry = Support.BuiltIns();
        var windows = new ScriptedPages();
        var clock = new ManualClock();
        var sessions = new SiteSessions(windows, clock, new PluginPages(windows, () => registry) { PilotsHost = _ => Pilots }.SignIn);
        string Json() => JsonSerializer.Serialize(sessions.View(), WayPoint.Core.Session.Snapshot.Json);
        Assert.Equal("null", Json());
        windows.Says = address =>
        {
            var look = Look(address.Host switch { "my.vatsim.net" => SessionSite.Vatsim, Pilots => SessionSite.Vamsys, _ => SessionSite.SimBrief });
            if (address.Host == Pilots) look["signIn"] = true;
            // Neither signed in nor out.
            if (address.Host == "dispatch.simbrief.com") look["buttons"] = 0;
            return look;
        };
        foreach (var site in new[] { SessionSite.Vatsim, SessionSite.Vamsys, SessionSite.SimBrief }) sessions.Check(site, now: true);
        Assert.Equal("""{"simbrief":"checking","vamsys":"checking","vatsim":"checking"}""", Json());
        foreach (var site in new[] { SessionSite.SimBrief, SessionSite.Vamsys, SessionSite.Vatsim }) await sessions.LookAsync(site);
        Assert.Equal("""{"simbrief":"checking","vamsys":"signedOut","vatsim":"signedIn"}""", Json());
        clock.Advance(TimeSpan.FromSeconds(31));
        await sessions.LookAsync(SessionSite.SimBrief);
        Assert.Equal("""{"simbrief":"cantTell","vamsys":"signedOut","vatsim":"signedIn"}""", Json());
        sessions.Forget(SessionSite.Vamsys);
        Assert.Equal("""{"simbrief":"cantTell","vatsim":"signedIn"}""", Json());
        // With no page to open, no window comes and it says so.
        var told = 0;
        sessions.Changed = () => told++;
        sessions.SignIn("example");
        Assert.True(told > 0);
        Assert.Equal((3, """{"example":"cantTell","simbrief":"cantTell","vatsim":"signedIn"}"""), (windows.Windows.Count, Json()));
    }

    // K8.1: what a manifest may declare.

    [Fact]
    public void A_sign_in_that_is_not_in_order_leaves_the_plugin_out()
    {
        Assert.Null(ManifestCheck.Refuse(With("one")));
        Assert.Null(ManifestCheck.Refuse(AtThePilots("one")));
        var good = With("one").SignIn!;
        PluginSignIn[] refused =
        [
            // Another's host, a host of the sign-in alone, and the pilot's address without having those pages.
            good with { Host = "two.example" }, good with { Host = "login.one.example" }, good with { Host = null },
            good with { Site = "two words" }, good with { Title = "" }, good with { Title = "a\nb" },
            good with { Path = "start" }, good with { Path = "/start?a=b" }, good with { Path = "/../start" },
            good with { Script = "../look" }, good with { Script = "return 1;" }, good with { Hosts = ["https://login.example"] }, good with { Hosts = ["github.com"] },
        ];
        Assert.All(refused, s => Assert.Equal("it declares a sign-in that is not valid", ManifestCheck.Refuse(With("one") with { SignIn = s })));
        // Without the capability of the windows there is none.
        Assert.Equal("it declares a sign-in that is not valid", ManifestCheck.Refuse(Manifested("one", PluginKind.Network) with { SignIn = good }));
        // Its key and the hosts it leads to are its own.
        var two = With("two");
        foreach (var other in new[] { two with { SignIn = two.SignIn! with { Site = "one" } }, two with { SignIn = two.SignIn! with { Hosts = ["login.one.example"] } } })
            Assert.Equal([null, "it claims what another one holds"], Started([new Signs(With("one")), new Signs(other)]).Registry.All.Select(p => p.Failed));
    }
}

/// <summary>The looks of the plugins beside the core's own scripts, on the made-up pages, in a real window.</summary>
[Collection(WebView2Tests.Lists)]
public sealed class SignInLookTests : IDisposable
{
    private readonly TempFolder _folder = new(browser: true);
    private readonly UiThread _ui = new();

    public void Dispose()
    {
        _ui.Dispose();
        _folder.Dispose();
    }

    /// <summary>A list whose rows name their fields themselves, an empty one with a form's route, and a page with neither.</summary>
    private static readonly Dictionary<string, string> More = new()
    {
        ["rows"] = "<!doctype html><title>x</title><div role=table><div role=row><span aria-label=To>XEXB</span></div></div><a href='/phoenix/flight-center/booking'>View Booking</a>",
        ["empty"] = "<!doctype html><title>x</title><table><tr><th>From<th>To</table><p>FB1 · XEXA → XEXB · 1,000 kg payload</p>",
        ["none"] = "<!doctype html><title>x</title><table><tr><th>Name<tr><td>A</table><select aria-label=Aircraft><option>X-EXMP</select>",
    };

    [RuntimeFact]
    public async Task Each_look_sees_on_every_made_up_page_what_the_core_s_script_sees()
    {
        var registry = Support.BuiltIns();
        var own = new PluginPages(null, () => registry) { PilotsHost = _ => "airline.example" };
        (string Script, string Folder, string Core, string Command)[] all =
        [
            (own.SignIn(SessionSite.SimBrief)!.Script, "simbrief-page", PlanPageScript.Source, PlanPageScript.Look([])),
            (SimBriefPlugged.Script, "simbrief-page", PlanPageScript.Source, PlanPageScript.Look(SimBriefAddress.Names)),
            (own.SignIn(SessionSite.Vatsim)!.Script, "vatsim-page", FilingPageScript.Source, FilingPageScript.Look()),
            (own.Filing(VatsimForm.On, new("https://my.vatsim.net/pilots/flightplan"))!.Script, "vatsim-page", FilingPageScript.Source, FilingPageScript.Look()),
            (own.SignIn(SessionSite.Vamsys)!.Script, "vamsys-page", BookingPageScript.Source, BookingCommand.LookOnly),
        ];
        var fixtures = Path.Combine(AppContext.BaseDirectory, "fixtures");
        await using var pages = await LocalPages.Start(path => path.Split('/') is [var folder, var file]
            ? More.GetValueOrDefault(file) ?? File.ReadAllText(Path.Combine(fixtures, folder, file + ".html")) : "<!doctype html>");
        using var host = new WebViewPageHost(_folder.Path, _ui.Post, new RecordingUrlOpener(), localOnly: true);
        foreach (var (looks, folder, core, command) in all)
        {
            var script = $"function (command) {{ return {{ own: ({looks})(command), core: ({core})(command) }}; }}";
            var files = Directory.GetFiles(Path.Combine(fixtures, folder), "*.html").Select(f => Path.GetFileNameWithoutExtension(f)!).Concat(More.Keys).ToList();
            foreach (var file in files)
            {
                var address = new Uri(pages.Origin, $"{folder}/{file}");
                var window = host.Open(new("Test", address, new PageRules([pages.Origin]), script), _ => { });
                var until = DateTime.UtcNow + Support.Hung;
                PageAnswer? answer;
                while ((answer = await window.AskAsync(command, false))?.Json is null || answer.Address != address)
                {
                    Assert.True(DateTime.UtcNow < until, $"{folder}/{file} answers");
                    await Task.Delay(50);
                }
                var said = JsonNode.Parse(answer.Json)!;
                foreach (var (name, value) in said["own"]!.AsObject())
                    Assert.True(JsonNode.DeepEquals(value, said["core"]![name]), $"{folder}/{file}: {name} is {value?.ToJsonString()} and was {said["core"]![name]?.ToJsonString()}");
                window.Close();
            }
        }
    }
}
