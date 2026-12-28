using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Plugins.PluginOffFlightTests;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// The example flight with a plugin switched off, before it or in it, while wayPoint does all it can by itself. What is off is asked
/// nothing, started never and pressed nowhere; its steps are the pilot's; and the switch itself does nothing to anyone.
/// </summary>
public sealed class PluginOffFlightTests
{
    internal static readonly string[] Apps = ["gsx", "any2gsx", "activeSky", "vpilot", "pegasus"];
    internal static readonly string[] All = ["vamsys", "simbrief", "vatsim", "fr24", "adsblol", "forecast", "charts", .. Apps];
    /// <summary>Those without a step of the flight.</summary>
    internal static readonly string[] Quiet = ["fr24", "adsblol", "forecast", "charts", "gsx", "any2gsx", "activeSky"];

    internal static SetupSettings ByItself => PinnedRun.Everything with
    {
        HandleTracker = true, SubmitReport = true, FileForMe = true, ConnectForMe = true, BookForMe = true, MakePlan = true,
    };

    internal static SetupSettings Without(params string[] ids) => ByItself with
    {
        Tools = ByItself.Tools.ToDictionary(t => t.Key, t => !ids.Contains(t.Key)), PluginsOff = ids.Except(Apps).ToList() is { Count: > 0 } off ? off : null,
    };

    /// <summary>With a key for the real flights, so that their source is asked too. It is invented.</summary>
    internal static Task<PinnedRun> Start(SetupSettings settings, PinnedHands hands) =>
        PinnedRun.Start(settings, new MemoryKeys(WayPoint.Core.Plugins.SecretKey.Parse(PinnedSetupTests.Key)), hands);

    /// <summary>The steps that would be done with this plugin.</summary>
    internal static string[] Steps(string id) => id switch
    {
        "vamsys" => ["makePlan", "refreshPegasus", "startPegasus", "completePegasus"], "pegasus" => ["refreshPegasus", "startPegasus", "completePegasus"],
        "simbrief" => ["makePlan"], "vatsim" => ["submitFiling", "connect", "disconnect"], "vpilot" => ["connect", "disconnect"], _ => [],
    };

    /// <summary>What would be asked of a program or a page for this plugin.</summary>
    internal static string[] Doing(string id) => id switch
    {
        "vamsys" or "pegasus" => ["Pegasus:"], "vatsim" => ["myVATSIM:", "vPilot:"], "vpilot" => ["vPilot:"], _ => [],
    };

    internal static IReadOnlyList<string> HostsOf(PinnedRun run, string id) => run.Plugins[0].Find(id)!.Manifest!.Sites.SelectMany(s => s.Hosts).Distinct().ToList();

    /// <summary>What was asked, opened, started, pressed or shown of one plugin in a flight: the same count for all on and for each off.</summary>
    internal static int Used(PinnedRun run, string id, IEnumerable<string> asked, IEnumerable<string> states)
    {
        var hosts = HostsOf(run, id);
        var name = run.Plugins[0].Find(id)!.Name;
        return run.Outside.Sent.Count(s => hosts.Any(h => s.Contains($"//{h}", StringComparison.Ordinal)))
            + run.Programs.Started.Count(p => p == id) + run.Local.Count(p => p == id)
            + asked.Count(a => Doing(id).Any(d => a.StartsWith(d, StringComparison.Ordinal)))
            + run.Pages.Windows.Count(w => w.Request.Title.Contains(name, StringComparison.Ordinal))
            + (Shows(id) is { } shown ? states.Count(s => s.Contains(shown, StringComparison.Ordinal)) : 0);
    }

    /// <summary>What stands in the state only with this plugin, for those that ask nobody.</summary>
    private static string? Shows(string id) => id switch { "charts" => "navigraph", "gsx" => " in GSX", _ => null };

    /// <summary>wayPoint is at work on this step, or about to be. An activity may say that the step is the pilot's.</summary>
    internal static bool ByWayPoint(JsonNode ask) => ask["countdown"] is not null || ask["activity"] is { } activity && activity["at"]!.GetValue<string>() != "yours" || ask["window"]?.GetValue<string>() is "working" or "waiting";

    /// <summary>The state is read each second where the steps are, and now and then on the way.</summary>
    private static bool LookedAt(int second) => second is < 90 or > 2820 || second % 60 == 0;

    /// <summary>The flight second by second, whatever is missing for it.</summary>
    internal static async Task Fly(PinnedRun run, int until, Func<int, Task>? each = null)
    {
        var flight = Support.Example();
        var all = flight.Signals().ToList();
        var last = all.OfType<SimSampled>().Last();
        for (var at = last.At.AddSeconds(1); at <= flight.StartUtc.AddSeconds(until); at = at.AddSeconds(1)) all.Add(last with { At = at });
        foreach (var second in all.Where(s => s.At <= flight.StartUtc.AddSeconds(until)).GroupBy(s => (int)Math.Ceiling((s.At - flight.StartUtc).TotalSeconds)))
        {
            await run.Feed(second.Select(s => s is SimSampled sampled
                ? sampled with { Sample = sampled.Sample with { AtcAirline = sampled.Sample.AtcAirline is null ? null : "WPT", AtcFlightNumber = sampled.Sample.AtcFlightNumber is null ? null : "101" } } : s),
                flight.StartUtc.AddSeconds(second.Key));
            if (second.Key == 3)
            {
                run.FlightId = (await run.Post("/api/flights", new { scenario = Tools.VamsysVatsim, from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", callsign = "WPT101", departureTime = "11:00" }))
                    ["flight"]!["id"]!.GetValue<string>();
                await run.Until(s => s["flight"]!["planRead"]!["state"]!.GetValue<string>() == "idle", "The first look");
                run.Outside.Made = true;
                // The pilot's press; with the planner off it is their own word that it is made.
                await run.Post($"/api/flights/{run.FlightId}/plan/read", new { reason = "made" });
                await run.Until(s => s["flight"]!["planRead"]!["state"]!.GetValue<string>() == "idle"
                    && (s["flight"]!["plan"] is not null || !s["plugins"]!.AsArray().Single(p => p!["id"]!.GetValue<string>() == "simbrief")!["on"]!.GetValue<bool>()), "The plan");
            }
            // Nothing is decided by the second on the way: every sample goes in, and wayPoint's rounds come every fifteenth.
            if (second.Key is > 120 and < 2700 && second.Key % 15 != 0) continue;
            await run.Second(second.Key);
            if (each is not null) await each(second.Key);
        }
    }

    /// <summary>One flight to the end, with what was asked of the programs and pages, the states on the way, and the pilot's press to compare.</summary>
    internal static async Task<(List<string> Asked, List<string> States)> Whole(PinnedRun run, PinnedHands hands, int until, Action<int, JsonNode> look)
    {
        List<string> asked = [], states = [];
        await Fly(run, until, async second =>
        {
            asked.AddRange(hands.Asked());
            if (!LookedAt(second)) return;
            var state = await run.State();
            states.Add(state.ToJsonString());
            look(second, state);
        });
        await run.Refused($"/api/flights/{run.FlightId}/real/compare");
        // The flight goes on without it, and can be ended.
        Assert.NotNull((await run.State())["flight"]);
        return (asked, states);
    }

    internal static IEnumerable<JsonNode> AsksOf(JsonNode state) => (state["flight"]?["asks"]?.AsArray() ?? []).Select(a => a!);

    internal static JsonNode UseOf(JsonNode state, string id) => state["plugins"]!.AsArray().Single(p => p!["id"]!.GetValue<string>() == id)!;

    /// <summary>The source without a key is asked only where there is no key: it has a flight of its own, on and off.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_free_source_is_asked_without_a_key_and_not_while_it_is_off(bool off)
    {
        var hands = new PinnedHands("handled");
        await using var run = await PinnedRun.Start(off ? Without("adsblol") : ByItself, hands: hands);
        var (asked, states) = await Whole(run, hands, 60, (_, _) => { });
        Assert.Equal(!off, Used(run, "adsblol", asked, states) > 0);
    }

    /// <summary>A profile that is built in has a switch too: off, the type is read as one that none of them knows.</summary>
    [Fact]
    public async Task With_its_profile_off_a_type_is_read_by_the_general_reading()
    {
        var its = Support.Aircraft.Facts("A320", null).Matched[0].Profile.Id;
        Assert.Equal("1+F", await FlapAt("A320", null));
        var general = await FlapAt("XTWN", null);
        Assert.NotEqual("1+F", general);
        Assert.Equal(general, await FlapAt("A320", its));

        static async Task<string?> FlapAt(string type, string? off)
        {
            await using var run = await PinnedRun.Start(PinnedRun.Everything with { PluginsOff = off is null ? null : [off] });
            string? name = null;
            await PinnedFlightTests.Fly(run, Tools.JustFly, Support.Example(), type, 300, async second =>
            {
                if (second == 300) name = (await run.State())["values"]!["flapName"]?["value"]?.GetValue<string>();
            });
            return name;
        }
    }

    /// <summary>
    /// So that a count of nothing means something: with all on, each is used, by the same count, and the steps are wayPoint's. The source
    /// without a key has its own flight above.
    /// </summary>
    [Fact]
    public async Task With_all_on_every_plugin_is_used_and_every_step_is_wayPoints()
    {
        var hands = new PinnedHands("handled");
        await using var run = await Start(ByItself, hands);
        HashSet<string> worked = [];
        var (asked, states) = await Whole(run, hands, 2880, (_, state) => worked.UnionWith(AsksOf(state).Where(ByWayPoint).Select(a => a["id"]!.GetValue<string>())));
        Assert.Empty(All.Except(["adsblol"]).Where(id => Used(run, id, asked, states) == 0));
        Assert.Superset(new HashSet<string> { "submitFiling", "connect", "refreshPegasus" }, worked);
        Assert.Null((await run.State())["needs"]);
    }

    /// <summary>Risks 4 and 10, for those without a step of the flight: all in one flight, each looked at by itself.</summary>
    [Fact]
    public async Task Off_before_the_flight_those_without_a_step_are_asked_nothing_each()
    {
        var hands = new PinnedHands("handled");
        await using var run = await Start(Without(Quiet), hands);
        var (asked, states) = await Whole(run, hands, 2880, (_, state) => Assert.All(Quiet, id => Assert.False(UseOf(state, id)["on"]!.GetValue<bool>())));
        Assert.All(Quiet, id => Assert.Equal((id, 0), (id, Used(run, id, asked, states))));
        // The others are used as ever.
        Assert.All(All.Except(Quiet), id => Assert.True(Used(run, id, asked, states) > 0, id));
    }
}

/// <summary>A plugin with steps of its own switched off before the flight: the steps are the pilot's, and their word counts.</summary>
public sealed class PluginOffBeforeTests
{
    /// <summary>Risks 4 and 10, and what the pages say to it: no sentence has wayPoint do what the plugin was for.</summary>
    [Theory]
    [InlineData("vamsys")]
    [InlineData("simbrief")]
    [InlineData("vatsim")]
    [InlineData("vpilot")]
    [InlineData("pegasus")]
    public async Task Off_before_the_flight_it_is_asked_nothing_and_its_steps_are_the_pilots(string id)
    {
        var hands = new PinnedHands("handled");
        await using var run = await Start(Without(id), hands);
        var (asked, states) = await Whole(run, hands, 2880, (second, state) =>
        {
            var use = UseOf(state, id);
            Assert.False(use["on"]!.GetValue<bool>());
            Assert.Equal(Apps.Contains(id), use["unticked"]?.GetValue<bool>() == true);
            // A client that was not ticked is not started; whether wayPoint connects it is a switch of its own.
            if (id == "vpilot") return;
            foreach (var ask in AsksOf(state))
            {
                var its = ask["id"]!.GetValue<string>();
                // With the planner off wayPoint still books. Only the plan is the pilot's.
                if (Steps(id).Contains(its) && !(id == "simbrief" && new SwitchedOffRules().BooksWithoutPlanner)) Assert.False(ByWayPoint(ask), $"{second}: {ask.ToJsonString()}");
                if (ask["closedAt"] is null) Assert.Empty(SwitchedOffWords.Promised(id, ask["line"]!.GetValue<string>()));
            }
        });
        if (id == "vpilot") Assert.DoesNotContain(id, run.Programs.Started);
        else Assert.Equal(0, Used(run, id, asked, states));
        if (id == "vamsys") Assert.DoesNotContain("pegasus", run.Programs.Started);
        if (id == "vatsim") Assert.DoesNotContain("vpilot", run.Programs.Started);
    }

    private static async Task<PinnedRun> Dispatched(string way, Action<SwitchedOffRules>? choose = null, bool books = false)
    {
        var run = await PinnedRun.Start(PinnedRun.Everything with { PluginsOff = ["simbrief"], BookForMe = books, MakePlan = false });
        if (choose is not null) foreach (var plugins in run.Plugins) choose(plugins.Rules);
        run.FlightId = (await run.Post("/api/flights", new { scenario = way, from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", callsign = "WPT101", departureTime = "11:00" }))
            ["flight"]!["id"]!.GetValue<string>();
        await run.Pass(5);
        return run;
    }

    private static async Task<(bool Held, bool Skipped, int Started, string Plan)> Stands(PinnedRun run)
    {
        await run.Pass(5);
        var state = await run.State();
        var starting = state["flight"]!["starting"]!;
        return (starting["held"]?.GetValue<bool>() == true, starting["skipped"]?.GetValue<bool>() == true, run.Programs.Started.Count,
            AsksOf(state).Single(a => a["id"]!.GetValue<string>() == "makePlan")["state"]!.GetValue<string>());
    }

    /// <summary>
    /// "I've generated it" and "I've booked it" with the planner off, on the route and behind the gate of all that goes outside: the pilot's
    /// word counts as the step done, the flight's programs start without another press, and the planner is asked nothing.
    /// </summary>
    [Theory]
    [InlineData("simbriefOffline")]
    [InlineData("simbriefVatsim")]
    [InlineData("vamsysOffline")]
    [InlineData("vamsysVatsim")]
    public async Task With_the_planner_off_the_pilots_own_word_starts_the_programs(string way)
    {
        await using var run = await Dispatched(way);
        Assert.Equal((true, false, 0), (await Stands(run)) is var (held, skipped, started, _) ? (held, skipped, started) : default);
        await run.Post($"/api/flights/{run.FlightId}/plan/read", new { reason = "made" });
        var after = await Stands(run);
        Assert.Equal((false, false, "done"), (after.Held, after.Skipped, after.Plan));
        Assert.True(after.Started > 0);
        Assert.DoesNotContain(run.Outside.Sent, s => HostsOf(run, "simbrief").Any(h => s.Contains($"//{h}", StringComparison.Ordinal)));
        // Said once, it is over: a second press changes nothing.
        Assert.Equal(409, (await run.Refused($"/api/flights/{run.FlightId}/plan/read", new { reason = "made" })).Status);
    }

    /// <summary>A real skip stays a skip, and with the other choice the pilot's word waits for one more press as well.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_skip_waits_for_one_more_press_and_so_does_the_pilots_word_by_the_other_choice(bool skip)
    {
        await using var run = await Dispatched("vamsysOffline", skip ? null : rules => rules.OwnWordIsDone = false);
        if (skip) await run.Post($"/api/flights/{run.FlightId}/asks/makePlan/skip");
        else await run.Post($"/api/flights/{run.FlightId}/plan/read", new { reason = "made" });
        Assert.Equal((true, true, 0, skip ? "skipped" : "done"), await Stands(run));
        await run.Post($"/api/flights/{run.FlightId}/starting/anyway");
        Assert.True((await Stands(run)).Started > 0);
    }

    /// <summary>The other side of the choice on booking: with the planner off the booking is the pilot's, its window only looks, and the lines say so.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task With_the_planner_off_the_booking_is_whose_the_one_choice_says(bool books)
    {
        await using var run = await Dispatched("vamsysOffline", rules => rules.BooksWithoutPlanner = books, books: true);
        var state = await run.State();
        var ask = AsksOf(state).Single(a => a["id"]!.GetValue<string>() == "makePlan");
        Assert.Equal(books ? "working" : "stopped", ask["window"]!.GetValue<string>());
        Assert.Equal(!books, ask["line"]!.GetValue<string>().StartsWith("Press Book it in vAMSYS.", StringComparison.Ordinal));
    }

    /// <summary>
    /// With the network off the pilot's Done on the filing counts as the filing: the programs start. The connection is asked for after it and
    /// closes by Done as well.
    /// </summary>
    [Fact]
    public async Task With_the_network_off_Done_on_the_filing_starts_the_programs_and_Done_on_the_connection_closes_it()
    {
        var hands = new PinnedHands("handled");
        await using var run = await Start(Without("vatsim"), hands);
        int? filed = null, connected = null;
        await Fly(run, 60, async second =>
        {
            var asks = AsksOf(await run.State()).ToDictionary(a => a["id"]!.GetValue<string>());
            if (filed is null && asks.TryGetValue("submitFiling", out var filing))
            {
                // The booking stands first: all that is missing is the filing.
                var starting = (await run.State())["flight"]!["starting"]!;
                Assert.Equal((true, "filing", false, 0), (starting["held"]!.GetValue<bool>(), starting["heldFor"]!.GetValue<string>(), starting["skipped"]?.GetValue<bool>() == true, run.Programs.Started.Count));
                Assert.Equal((true, "done"), (filing["canDone"]!.GetValue<bool>(), filing["kind"]!.GetValue<string>()));
                await run.Post($"/api/flights/{run.FlightId}/asks/submitFiling/done");
                filed = second;
            }
            else if (filed is not null && connected is null && asks.TryGetValue("connect", out var connect) && connect["closedAt"] is null)
            {
                Assert.True(connect["canDone"]!.GetValue<bool>());
                await run.Post($"/api/flights/{run.FlightId}/asks/connect/done");
                connected = second;
            }
        });
        Assert.NotNull(filed);
        Assert.NotNull(connected);
        var state = await run.State();
        Assert.Equal(["done", "done"], new[] { "submitFiling", "connect" }.Select(id => AsksOf(state).Single(a => a["id"]!.GetValue<string>() == id)["state"]!.GetValue<string>()));
        Assert.NotEqual(true, state["flight"]!["starting"]!["held"]?.GetValue<bool>());
        Assert.NotEmpty(run.Programs.Started);
        Assert.DoesNotContain("vpilot", run.Programs.Started);
    }
}

/// <summary>A plugin switched off in the flight and on again.</summary>
public sealed class PluginOffInFlightTests
{
    /// <summary>
    /// Risks 3 and 9: in the countdowns of the client and the tracker, and with the filing sent and not answered yet. By the switches alone
    /// nobody is asked, pressed, disconnected or closed.
    /// </summary>
    private static async Task Switched(string[] ids, int at, int until)
    {
        var hands = new PinnedHands("handled");
        await using var run = await Start(ByItself with { BookForMe = false, MakePlan = false }, hands);
        foreach (var tool in Support.Programs.All) run.Programs.Runs(tool, true);
        List<string> after = [];
        var switched = 0;
        await Fly(run, until, async second =>
        {
            if (second > at) after.AddRange(hands.Asked());
            else hands.Asked();
            if (second != at) return;
            var before = await run.State();
            if (at == Counting) Assert.Superset(new HashSet<string> { "connect", "refreshPegasus" }, AsksOf(before).Where(ByWayPoint).Select(a => a["id"]!.GetValue<string>()).ToHashSet());
            foreach (var id in ids)
            {
                var did = Did();
                await Switch(run, id, false);
                var off = await run.State();
                Assert.False(UseOf(off, id)["on"]!.GetValue<bool>());
                foreach (var ask in AsksOf(off).Where(a => Steps(id).Contains(a["id"]!.GetValue<string>()) && a["id"]!.GetValue<string>() != "submitFiling"))
                    Assert.False(ByWayPoint(ask), ask.ToJsonString());
                await Switch(run, id, true);
                Assert.True(UseOf(await run.State(), id)["on"]!.GetValue<bool>());
                Assert.Empty(hands.Asked());
                Assert.Equal((id, did), (id, Did()));
                switched++;
            }
            Assert.Equal(before["flight"]!["status"]!.GetValue<string>(), (await run.State())["flight"]!["status"]!.GetValue<string>());
        });
        Assert.Equal(ids.Length, switched);
        Assert.DoesNotContain(after, a => ids.SelectMany(Doing).Any(d => a.StartsWith(d, StringComparison.Ordinal)));
        Assert.True(hands.Pages.Windows.Sum(w => w.Clicks) <= 1);
        Assert.Empty(run.Programs.Closed);

        (int, int, int, int, int) Did() => (run.Programs.Closed.Count, run.Programs.Started.Count, run.Outside.Asked.Count, run.Pages.Windows.Count, hands.Pages.Windows.Sum(w => w.Clicks));
    }

    [Fact]
    public Task Those_without_a_step_switched_off_in_the_flight_do_nothing_to_anyone() => Switched([.. Quiet, "simbrief"], Counting, 60);

    /// <summary>The whole flight, as each has a step at its end that must not come back.</summary>
    [Theory]
    [InlineData("vamsys")]
    [InlineData("vatsim")]
    [InlineData("vpilot")]
    [InlineData("pegasus")]
    public Task Switched_off_in_a_countdown_and_on_again_no_step_comes_back(string id) => Switched([id], Counting, 2900);

    [Theory]
    [InlineData("vamsys")]
    [InlineData("vatsim")]
    [InlineData("vpilot")]
    [InlineData("pegasus")]
    [InlineData("simbrief")]
    public Task Switched_off_with_the_filing_sent_nothing_is_done_to_anyone(string id) => Switched([id], Filing, 60);

    private const int Counting = 20, Filing = 7;

    private static async Task Switch(PinnedRun run, string id, bool on)
    {
        if (Apps.Contains(id)) await run.Setup("tools", new { ticked = Support.Programs.All.Where(t => on || t != id) });
        else
        {
            var use = (await run.Get("/api/plugins?with=page"))["plugins"]!.AsArray().Single(p => p!["id"]!.GetValue<string>() == id)!["use"]!;
            var body = use["with"]!.DeepClone().AsObject();
            body[use["field"]!.GetValue<string>()] = on;
            await run.Post(use["route"]!.GetValue<string>(), body);
        }
        await run.State();
    }
}
