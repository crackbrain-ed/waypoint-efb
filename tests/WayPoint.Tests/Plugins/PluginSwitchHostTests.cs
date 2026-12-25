using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Replay;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>The switch of every plugin on the running server: who may set it, what it saves, and what the page is told.</summary>
public sealed class PluginSwitchHostTests
{
    private const string Token = "11111111-2222-3333-4444-5555aaaabbbb|MarkerKeyThatIsNowhereWXYZ";
    private static readonly string[] Apps = ["gsx", "any2gsx", "activeSky", "vpilot", "pegasus"];
    private static readonly string[] Services = ["vamsys", "simbrief", "vatsim", "fr24", "adsblol", "forecast", "charts"];
    private static readonly string[] All = [.. Services, .. Support.Aircraft.All.Select(p => p.Id)];
    public static TheoryData<string> Switched => [.. All];

    private static async Task<(HttpStatusCode Status, string Body)> Send(HttpClient http, string id, string body, string? token = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/plugins/{id}/settings") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (token is not null) request.Headers.Add("X-WayPoint-Token", token);
        using var response = await http.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static string Body(object? value, string? version, string key = "use") => JsonSerializer.Serialize(new { key, value, version });

    /// <summary>As the page presses it: with the body the catalogue gave.</summary>
    internal static async Task Use(Host host, string id, bool on)
    {
        var use = (await Row(host, id))["use"]!;
        var body = use["with"]!.DeepClone().AsObject();
        body[use["field"]!.GetValue<string>()] = on;
        using var answer = await host.Http.PostAsync(use["route"]!.GetValue<string>(), JsonContent.Create(body));
        Assert.True(answer.IsSuccessStatusCode, await answer.Content.ReadAsStringAsync());
    }

    private static async Task<JsonNode> Row(Host host, string id) =>
        JsonNode.Parse(await host.Http.GetStringAsync("/api/plugins?with=page"))!["plugins"]!.AsArray().Single(p => p!["id"]!.GetValue<string>() == id)!;

    private static async Task<JsonNode> Snap(Host host) => JsonNode.Parse((await host.State()).GetRawText())!;

    private static async Task<JsonNode> Now(Host host, string id) => (await Snap(host))["plugins"]!.AsArray().Single(p => p!["id"]!.GetValue<string>() == id)!;

    private static string File(Host host) => Directory.GetFiles(host.DataFolder, "settings.json", SearchOption.AllDirectories).Single();
    private static byte[] Saved(Host host) => System.IO.File.ReadAllBytes(File(host));
    private static string? Code(string answer) => JsonNode.Parse(answer)!["error"]?["code"]?.GetValue<string>();
    private static Task Tick(Host host, params string[] off) => host.Setup("tools", new { ticked = Apps.Except(off).Append(ProgramId.Msfs2024) });

    /// <summary>Risk 1: a phone switches nothing, whatever it sends, and no page switches a program here.</summary>
    [Fact]
    public async Task A_device_switches_no_plugin_and_the_route_takes_no_program()
    {
        var (host, pc, phone, device) = await PhoneHostTests.Open();
        await using var _ = host;
        using var __ = phone;
        var before = Saved(host);
        var version = host.Setup.View().Version;
        foreach (var id in All.Concat(Apps))
            foreach (var on in new[] { false, true })
            {
                var (status, answer) = await Send(phone, id, Body(on, version), device);
                Assert.True(status == HttpStatusCode.Forbidden, $"{id}: {status} {answer}");
            }
        foreach (var id in Apps)
        {
            var (status, answer) = await Send(host.Http, id, Body(false, version), pc);
            Assert.Equal((HttpStatusCode.BadRequest, "unknown-setting"), (status, Code(answer)));
        }
        Assert.Equal(before, Saved(host));
        // The device sees how each stands and is given no press for it.
        using var ask = new HttpRequestMessage(HttpMethod.Get, "/api/plugins?with=page");
        ask.Headers.Add("X-WayPoint-Token", device);
        using var shown = await phone.SendAsync(ask);
        Assert.All(JsonNode.Parse(await shown.Content.ReadAsStringAsync())!["plugins"]!.AsArray(), p => Assert.Null(p!["use"]));
    }

    /// <summary>Risks 2 and 5: what is no plugin, no yes or no, or of a page that shows older settings saves nothing.</summary>
    [Fact]
    public async Task Only_a_yes_or_a_no_for_a_plugin_that_is_here_is_saved_and_only_with_the_shown_version()
    {
        await using var host = await Host.Start(new QuietSource());
        var old = host.Setup.View().Version;
        await host.Setup("simbrief", new { value = "example-pilot", from = "connections" });
        var (before, version) = (Saved(host), host.Setup.View().Version);
        foreach (var (id, body, code) in new[]
        {
            ("nobody", Body(false, version), "unknown-setting"), ("msfs2024", Body(false, version), "unknown-setting"), ("VATSIM", Body(false, version), "unknown-setting"),
            ("vatsim", Body("off", version), "bad-request"), ("vatsim", Body(0, version), "bad-request"), ("vatsim", Body(null, version), "bad-request"),
            ("vatsim", Body(new[] { false }, version), "bad-request"), ("vatsim", Body(false, version, "Use"), "unknown-setting"), ("vatsim", "{\"value\":false}", "bad-request"),
        })
        {
            var (status, answer) = await Send(host.Http, id, body);
            Assert.True((status, Code(answer)) == (HttpStatusCode.BadRequest, code), $"{id} {body}: {status} {answer}");
        }
        foreach (var stale in new[] { old, null, "" })
        {
            var (status, answer) = await Send(host.Http, "vatsim", Body(false, stale));
            Assert.True(status == HttpStatusCode.Conflict, $"{status} {answer}");
        }
        Assert.Equal(before, Saved(host));
        Assert.True((await Now(host, "vatsim"))["on"]!.GetValue<bool>());
    }

    /// <summary>Risk 6: a settings file of an earlier wayPoint has none of the new values.</summary>
    [Fact]
    public async Task An_older_settings_file_reads_all_on_with_its_ticks_and_its_Charts_button()
    {
        using var folder = new TempFolder();
        await using (var first = await Host.Start(new QuietSource(), folder: folder))
        {
            await Tick(first, "gsx", "pegasus");
            await first.Setup("charts", new { on = false });
            // Switched off and on again, it is as if it never was: the file is an older one's.
            await Use(first, "vatsim", false);
            Assert.Contains("\"pluginsOff\":[\"vatsim\"]", Compact(first));
            await Use(first, "vatsim", true);
            Assert.DoesNotContain("pluginsOff", Compact(first));
        }
        await using var host = await Host.Start(new QuietSource(), folder: folder);
        foreach (var id in All)
        {
            Assert.Null((await Row(host, id))["isOff"]);
            Assert.True((await Now(host, id))["on"]!.GetValue<bool>());
        }
        foreach (var id in Apps) Assert.Equal(id is not ("gsx" or "pegasus"), (await Row(host, id))["ticked"]!.GetValue<bool>());
        Assert.False(host.Setup.Settings.ChartsButton);

        static string Compact(Host host) => JsonNode.Parse(Saved(host))!.ToJsonString();
    }

    /// <summary>Risk 7: the account, the key and the sign-in of a plugin outlast its switch, byte for byte.</summary>
    [Theory]
    [MemberData(nameof(Switched))]
    public async Task Off_and_on_again_leaves_every_account_key_and_sign_in_as_it_was(string id)
    {
        await using var host = await Host.Start(new QuietSource());
        await VatsimRouteTests.SetUp(host);
        await host.Setup("airline", new { value = "https://airline.example" });
        await host.Setup("fr24", new { token = Token });
        await host.Command((s, _) => { s.SessionsSeen(new Dictionary<string, string> { [SessionSite.Vamsys] = "signedIn" }); return true; });
        var (before, sessions) = (Saved(host), (await Snap(host))["sessions"]!.ToJsonString());
        var settings = (await Row(host, id))["settings"]?.ToJsonString();
        await Use(host, id, false);
        var row = await Row(host, id);
        Assert.Equal(("off", true), (row["state"]!.GetValue<string>(), row["isOff"]!.GetValue<bool>()));
        Assert.False(string.IsNullOrWhiteSpace(row["whenOff"]!.GetValue<string>()));
        var said = await Now(host, id);
        Assert.Equal((false, row["whenOff"]!.GetValue<string>()), (said["on"]!.GetValue<bool>(), said["line"]!.GetValue<string>()));
        Assert.Equal((SecretKey.Parse(Token), sessions), (host.Keys.Key, (await Snap(host))["sessions"]!.ToJsonString()));
        Assert.Equal(settings, row["settings"]?.ToJsonString());
        await Use(host, id, true);
        Assert.Equal(before, Saved(host));
        Assert.Equal(SecretKey.Parse(Token), host.Keys.Key);
        row = await Row(host, id);
        Assert.Equal((null, null, settings), (row["isOff"], row["whenOff"], row["settings"]?.ToJsonString()));
    }

    /// <summary>What can't do without another keeps its own tick, and the way to fly says which of its plugins is off.</summary>
    [Theory]
    [InlineData("vatsim", "vpilot", "needs VATSIM", "simbriefVatsim,vamsysVatsim")]
    [InlineData("vamsys", "pegasus", "needs vAMSYS", "vamsysOffline,vamsysVatsim")]
    public async Task What_depends_on_a_plugin_that_is_off_says_what_it_needs_and_keeps_its_tick(string off, string its, string needs, string ways)
    {
        await using var host = await Host.Start(new QuietSource());
        await Tick(host);
        Assert.Null((await Snap(host))["needs"]);
        await Use(host, off, false);
        var row = await Row(host, its);
        Assert.Equal((true, true, needs), (row["ticked"]!.GetValue<bool>(), row["isOff"]!.GetValue<bool>(), row["reason"]!.GetValue<string>()));
        var said = await Now(host, its);
        Assert.Equal((false, needs), (said["on"]!.GetValue<bool>(), said["reason"]!.GetValue<string>()));
        Assert.True(host.Setup.Settings.Tools[its]);
        var needed = (await Snap(host))["needs"]!.AsObject();
        Assert.Equal(ways.Split(','), needed.Select(w => w.Key).Order());
        Assert.All(needed, w => Assert.Equal(off, Assert.Single(w.Value!.AsArray())!.GetValue<string>()));
        await Use(host, off, true);
        Assert.Null((await Snap(host))["needs"]);
        Assert.Equal((true, null), ((await Now(host, its))["on"]!.GetValue<bool>(), (await Now(host, its))["reason"]));
    }

    /// <summary>Risk 8: a plugin that has failed is switched off as any other, and on again.</summary>
    [Fact]
    public async Task A_failed_plugin_can_be_switched_off_and_on()
    {
        var (plugins, _) = Started([new TestPlugin(Manifested("gone", PluginKind.Network), _ => throw new InvalidOperationException("example"))]);
        for (var i = 0; i < 3; i++) plugins.Filling<IReadsSample>()[0].Ask(p => p.Height(Support.Ground()));
        await using var host = await Host.Start(new QuietSource(), plugins: plugins);

        Assert.Equal("failed", (await Row(host, "gone"))["state"]!.GetValue<string>());
        await Use(host, "gone", false);
        var row = await Row(host, "gone");
        Assert.Equal(("failed", true), (row["state"]!.GetValue<string>(), row["isOff"]!.GetValue<bool>()));
        Assert.False(plugins.MayUse("gone"));
        await Use(host, "gone", true);
        Assert.Null((await Row(host, "gone"))["isOff"]);
    }

    /// <summary>Risk 12: switched off and on again in a flight, the planner and the airline wait for the pilot's press.</summary>
    [Theory]
    [InlineData("simbrief", "simbriefVatsim")]
    [InlineData("vamsys", "vamsysVatsim")]
    [InlineData("simbrief", "vamsysVatsim")]
    public async Task Switched_on_again_the_planner_and_the_airline_ask_nothing_before_a_press(string id, string scenario)
    {
        var (source, pages) = (new PumpedSource(), new ScriptedPages());
        await using var host = await Host.Start(source, pages: pages, windows: pages.Clock);
        await host.Setup("scenarios", new { scenarios = new[] { "vamsysVatsim", "vamsysOffline", "simbriefVatsim", "simbriefOffline", "justFly" } });
        await VatsimRouteTests.SetUp(host);
        await host.Setup("airline", new { value = "airline.example" });
        await host.Setup("airline/window", new { on = true });
        var at = scenario.StartsWith("vamsys", StringComparison.Ordinal) ? (object)new { scenario, from = "", to = "" }
            : new { scenario, from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", callsign = "XMP123", departureTime = "11:00" };
        await host.Ok("/api/flights", at);
        await Pass(3);
        await Use(host, id, false);
        await Pass(2);
        // A window of wayPoint's own on what is off is closed: nothing was sent there.
        var title = id == "simbrief" ? "SimBrief" : "vAMSYS";
        Assert.All(pages.Windows.Where(w => w.Request.Title.Contains(title, StringComparison.Ordinal)), w => Assert.True(w.Closed));
        var (opened, asked, clicks) = (pages.Windows.Count, ((FixturePlans)host.SimBrief).Requests, pages.Windows.Sum(w => w.Clicks));
        await Use(host, id, true);
        await Pass(20);
        Assert.Equal((opened, asked, clicks), (pages.Windows.Count, ((FixturePlans)host.SimBrief).Requests, pages.Windows.Sum(w => w.Clicks)));
        Assert.Empty(host.Opener.Opened);
        Assert.Equal("open", (await host.State()).GetProperty("flight").GetProperty("status").GetString());

        async Task Pass(int minutes)
        {
            for (var i = 0; i < minutes; i++)
            {
                source.Hand.Advance(TimeSpan.FromMinutes(1));
                pages.Clock.Advance(Core.Plans.PlanWindow.Every);
                await host.PollLocal();
                await host.PollNetwork();
                await host.Rounds();
                await host.State();
            }
        }
    }

    /// <summary>
    /// Risk 9: wayPoint pressed Submit, and before the log said anything the airline was switched off or the tracker lost its tick. The log is
    /// read to its answer; the window is neither looked at nor pressed in, also once all is on again.
    /// </summary>
    [Theory]
    [InlineData("vamsys")]
    [InlineData("pegasus")]
    public async Task A_report_already_submitted_is_read_to_its_answer_after_the_switch(string id)
    {
        await using var run = await HandledRun.Start();
        // Nobody reads the log between the press and the switch.
        var hold = false;
        run.Window.Pressing = () => hold = run.Window.Attempts.Count == 2;
        await run.Fly(() => hold);
        Assert.Equal(2, run.Pressed.Count);
        Assert.Equal(("current", 0), ((await run.Ask("completePegasus")).GetProperty("state").GetString(), await run.Host.Command((s, _) => s.TrackerLogNow()!.Sent)));
        await Set(false);
        var (looks, attempts) = (run.Window.Looks, run.Window.Attempts.Count);
        Assert.Equal("wayPoint pressed Submit in Pegasus for this flight. Look there before you press anything.", (await run.Ask("completePegasus")).GetProperty("line").GetString());
        await run.Run(10);
        var ask = await run.Ask("completePegasus");
        Assert.Equal(("seen", "Pegasus started sending your report"), (ask.GetProperty("state").GetString(), ask.GetProperty("fact").GetString()));
        // Read to its answer and no further.
        Assert.Null(await run.Host.Command((s, _) => s.TrackerWatch()));
        await Set(true);
        await run.Run(10);
        Assert.Equal((looks, attempts), (run.Window.Looks, run.Window.Attempts.Count));

        Task Set(bool on) => id == "pegasus" ? Tick(run.Host, on ? [] : [id]) : Use(run.Host, id, on);
    }

    /// <summary>Without a Submit of wayPoint's nothing of a tracker that is out is read.</summary>
    [Theory]
    [InlineData("vamsys")]
    [InlineData("pegasus")]
    public async Task Without_a_submit_of_wayPoints_the_log_is_not_read_after_the_switch(string id)
    {
        await using var run = await HandledRun.Start(submit: false);
        await run.Fly(() => run.Pressed.Count == 1);
        await (id == "pegasus" ? Tick(run.Host, id) : Use(run.Host, id, false));
        run.Log.Gate = new(true);
        await run.Run(5);
        Assert.False(run.Log.Reading.IsSet);
        Assert.Null(await run.Host.Command((s, _) => s.TrackerWatch()));
    }

    /// <summary>With the network off the flight has no place on its map, also while what was read last is fresh.</summary>
    [Fact]
    public async Task With_the_network_off_the_flight_is_not_shown_on_its_map()
    {
        await using var run = await PinnedRun.Start(PinnedRun.Everything);
        foreach (var tool in Support.Programs.All) run.Programs.Runs(tool, true);
        var tried = false;
        await PinnedFlightTests.Fly(run, Tools.SimBriefVatsim, Support.Example(), until: 900, each: async _ =>
        {
            if (tried || (await run.State())["flight"]?["network"]?["canTrack"]?.GetValue<bool>() != true) return;
            tried = true;
            var use = (await run.Get("/api/plugins?with=page"))["plugins"]!.AsArray().Single(p => p!["id"]!.GetValue<string>() == "vatsim")!["use"]!;
            var body = use["with"]!.DeepClone().AsObject();
            body[use["field"]!.GetValue<string>()] = false;
            await run.Post(use["route"]!.GetValue<string>(), body);
            Assert.NotEqual(true, (await run.State())["flight"]!["network"]?["canTrack"]?.GetValue<bool>());
            Assert.Equal((409, "not-online"), await run.Refused($"/api/flights/{run.FlightId}/network/track"));
        });
        Assert.True(tried);
    }

    /// <summary>With the planner off wayPoint still books, by the one choice in <see cref="SwitchedOffRules"/>, and says that it reads no plan.</summary>
    [Fact]
    public async Task With_the_planner_off_the_booking_goes_on_and_the_plan_is_the_pilots()
    {
        Assert.True(new SwitchedOffRules().BooksWithoutPlanner);
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true);
        await host.SetUp();
        await host.Setup("airline", new { value = "airline.example" });
        await host.Setup("airline/window", new { on = true });
        await Use(host, "simbrief", false);
        await host.Ok("/api/flights", new { scenario = "vamsysOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00" });
        await host.Until(s => pages.Windows.Count == 1 && Plan(s).TryGetProperty("window", out var w) && w.GetString() == "working");
        await Use(host, "simbrief", true);
        await Use(host, "simbrief", false);
        for (var i = 0; i < 5; i++) await host.State();
        Assert.False(pages.Window.Closed);
        var id = (await host.State()).GetProperty("flight").GetProperty("id").GetString()!;
        Assert.True(await host.Command((s, now) => s.Booked(id, "9000001", now)));
        // Booked by wayPoint, and the press that goes on without a plan is there.
        Assert.Contains("Booked. SimBrief is switched off, so wayPoint reads no plan. Press I've booked it to go on.", Plan(await host.State()).GetProperty("line").GetString());
        Assert.True(Plan(await host.State()).GetProperty("reads").GetBoolean());
        // The pilot's word is taken, nothing is read, and the flight goes on.
        var asked = ((FixturePlans)host.SimBrief).Requests;
        await host.Ok($"/api/flights/{id}/plan/read", new { reason = "made" });
        Assert.Equal(("done", asked), (Plan(await host.State()).GetProperty("state").GetString(), ((FixturePlans)host.SimBrief).Requests));

        static JsonElement Plan(JsonElement state) => state.GetProperty("flight").GetProperty("asks").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "makePlan");
    }

    /// <summary>Risks 3 and 9: a booking at work and not pressed ends with the airline.</summary>
    [Fact]
    public async Task A_booking_not_pressed_yet_is_the_pilots_after_the_switch()
    {
        const string id = "vamsys";
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true);
        await host.SetUp();
        await host.Setup("airline", new { value = "airline.example" });
        await host.Setup("airline/window", new { on = true });
        await host.Ok("/api/flights", new { scenario = "vamsysOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00" });
        await host.Until(_ => pages.Windows.Count == 1 && Working(host));
        await Use(host, id, false);
        await host.Until(s => pages.Window.Closed && !Works(s));
        await Use(host, id, true);
        for (var i = 0; i < 10; i++) await host.State();
        Assert.False(Works(await host.State()));
        Assert.Equal((1, 0), (pages.Windows.Count, pages.Windows.Sum(w => w.Clicks)));

        static bool Working(Host host) => Works(host.State().GetAwaiter().GetResult());
        static bool Works(JsonElement state) => state.GetProperty("flight").GetProperty("asks").EnumerateArray()
            .Any(a => a.GetProperty("id").GetString() == "makePlan" && a.TryGetProperty("window", out var w) && w.GetString() is "working" or "waiting");
    }

    /// <summary>
    /// Risk 9: the filing was sent when its network was switched off. The window's answer to it is read and kept: once the network is on
    /// again the ask says that it can't tell, and no longer that wayPoint waits. Nothing is sent again.
    /// </summary>
    [Fact]
    public async Task A_filing_already_sent_is_read_to_its_answer_after_the_switch()
    {
        await using var run = await Sent();
        var window = run.Pages.Window;
        var pressed = run.Record!.PressedAt;
        await Use(run.Host, "vatsim", false);
        await run.Host.Command((_, _) => true);
        Assert.False(window.Closed);
        // The time a press has to be proved goes by with the network off: that is the window's answer.
        run.Clock!.Advance(new Core.Network.FilingLimits().Confirm + TimeSpan.FromSeconds(1));
        await run.Host.Filing.LookAsync();
        await run.Host.Command((_, _) => true);
        await Use(run.Host, "vatsim", true);
        var ask = FilingWindowHostTests.Run.Filing(await run.Host.State());
        Assert.Equal(("stopped", "Can't tell if the plan was filed. Press Look at myVATSIM to see."), (ask.GetProperty("window").GetString(), ask.GetProperty("line").GetString()));
        await run.Quiet();
        await run.Feed();
        await run.Quiet();
        Assert.Equal((1, pressed), (run.Pages.Windows.Sum(w => w.Clicks), run.Record!.PressedAt));
        Assert.Single(run.Pages.Windows, w => w.Request.Start.Query.Length > 0);
    }

    /// <summary>Sent, and then the network off: it can never be seen. The ask promises nothing, offers no window and takes the pilot's Done.</summary>
    [Fact]
    public async Task A_filing_already_sent_is_closed_by_the_pilots_Done_while_the_network_is_off()
    {
        await using var run = await Sent();
        await Use(run.Host, "vatsim", false);
        var ask = FilingWindowHostTests.Run.Filing(await run.Host.State());
        Assert.Equal("wayPoint pressed File Plan. VATSIM is switched off, so it can't see whether the plan was filed. Look at myVATSIM in your browser, then press Done.", ask.GetProperty("line").GetString());
        Assert.Equal(("done", true, true), (ask.GetProperty("kind").GetString(), ask.GetProperty("canDone").GetBoolean(), ask.GetProperty("mayBeFiled").GetBoolean()));
        foreach (var name in new[] { "window", "open" }) Assert.False(ask.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null, name);
        await run.Host.Ok($"/api/flights/{run.Id}/asks/submitFiling/done");
        Assert.Equal("done", FilingWindowHostTests.Run.Filing(await run.Host.State()).GetProperty("state").GetString());
        Assert.Equal(1, run.Pages.Windows.Sum(w => w.Clicks));
    }

    /// <summary>A filing pressed in the window, whose own clock stands.</summary>
    private static async Task<FilingWindowHostTests.Run> Sent()
    {
        var run = await FilingWindowHostTests.Run.Start(clock: new ManualClock());
        await run.Planned();
        await run.Feed();
        await run.Until(() => run.Pages.Windows.Count == 1);
        for (var i = 0; run.Clicks == 0; i++)
        {
            Assert.True(i < 200, "the filing was never pressed");
            run.Clock!.Advance(Core.Network.FilingWindow.Every);
            await run.Host.Filing.LookAsync();
        }
        return run;
    }

    /// <summary>Risk 3: not pressed yet, its window goes with the switch and the press is never made, also once it is on again.</summary>
    [Fact]
    public async Task A_filing_not_sent_yet_is_the_pilots_after_the_switch()
    {
        await using var run = await FilingWindowHostTests.Run.Start();
        await run.Planned();
        run.Pages.Shown["route"] = null;
        await run.Feed();
        await run.Until(() => run.Pages.Windows.Count == 1);
        var window = run.Pages.Window;
        window.SignIn = true;
        await run.Ask(a => a.TryGetProperty("window", out var w) && w.GetString() == "waiting");
        await Use(run.Host, "vatsim", false);
        await run.Host.Command((_, _) => true);
        await run.Until(() => window.Closed);
        await Use(run.Host, "vatsim", true);
        await run.Feed();
        await run.Quiet();
        Assert.Equal((0, null), (run.Pages.Windows.Sum(w => w.Clicks), run.Record!.PressedAt));
        // Endable as ever.
        Assert.Equal(Core.Session.CommandResult.Ok, (await run.Host.Cancel(run.Id)).Result);
    }
}
