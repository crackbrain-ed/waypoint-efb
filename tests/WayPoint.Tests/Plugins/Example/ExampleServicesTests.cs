using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using WayPoint.App;
using WayPoint.Core.Network;
using WayPoint.Core.Notifications;
using WayPoint.Core.Outside;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Replay;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Plugins;

namespace WayPoint.Tests.Plugins;

/// <summary>The two flights of the invented services that the tests here look at, each flown once: as they are, and with markup in every text.</summary>
public sealed class ExampleFlights : IAsyncLifetime
{
    internal ExampleRun Plain { get; private set; } = null!;
    internal ExampleRun Marked { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        (Plain, Marked) = (await ExampleRun.Start(), await ExampleRun.Start(markup: true));
        await Plain.FlyAsync();
        await Marked.FlyAsync();
    }

    public async Task DisposeAsync()
    {
        if (Plain is not null) await Plain.DisposeAsync();
        if (Marked is not null) await Marked.DisposeAsync();
    }
}

/// <summary>
/// K24b: an invented airline, planner and network, in the tests alone, are the pilot's own and fly the example flight from Start to
/// its debrief, beside the program's own plugins and with every switch on. No file of the product knows of them.
/// </summary>
public sealed class ExampleServicesTests(ExampleFlights flights) : IClassFixture<ExampleFlights>
{
    private static readonly string[] Three = ["exampleair", "exampleplanner", "examplenet"];
    private static readonly string[] Real = ["vamsys", "simbrief", "vatsim"];

    private static string Text(JsonNode node) => node.ToJsonString(new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    /// <summary>The value at a path of keys and places in a list.</summary>
    private static JsonNode? At(JsonNode? node, string path) =>
        path.Split('/').Aggregate(node, (n, key) => int.TryParse(key, out var i) ? n!.AsArray()[i] : n![key]);

    // ---- K24b.1, K24b.2 ----

    [Fact]
    public void The_flight_comes_to_its_debrief_and_no_plugin_counts_as_failed()
    {
        var run = flights.Plain;
        Assert.Equal("completed", (string?)run.Said["state2880"]["flight"]!["status"]);
        var debrief = run.Said["debrief"];
        Assert.Equal((ExampleRun.Way, "XEXA", "XEXB"), ((string?)debrief["start"]!["scenario"], (string?)debrief["start"]!["from"], (string?)debrief["start"]!["to"]));
        Assert.Equal("XEXB", (string?)debrief["first"]!["landedAt"]);
        Assert.True((bool)debrief["first"]!["connected"]!);
        foreach (var flown in new[] { run, flights.Marked })
        {
            Assert.All(flown.Said["plugins"]["plugins"]!.AsArray(), p => Assert.True((string?)p!["state"] != "failed" && p["reason"] is null, p.ToJsonString()));
            foreach (var plugin in flown.Run.Plugins.SelectMany(r => r.All))
            {
                Assert.Null(plugin.Failed);
                Assert.All(plugin.Counts, c => Assert.True(c.Value is { Failures: 0, Off: false }, $"{plugin.Id} {c.Key}: {c.Value}"));
            }
            // Each of the three did its part.
            foreach (var (id, role) in Three.Zip([nameof(IAirline), nameof(IPlanSource), nameof(IFlyingNetwork)]))
                Assert.NotEqual(0, flown.Run.Plugins[0].Find(id)!.Counts[role].Calls);
            // The pinned run's own loop of the running programs is closed, and says so.
            Assert.DoesNotContain(flown.Run.Log.Where(l => !l.StartsWith("Reading the local tools failed")), l => Regex.IsMatch(l, "failed|is not used|stopped answering|Exception"));
        }
    }

    /// <summary>The airline can't book, the planner can't make a plan, the network can't file and has no client, and nobody tracks: each step is the pilot's.</summary>
    [Fact]
    public void Every_step_a_missing_part_would_have_done_is_an_ask()
    {
        var run = flights.Plain;
        Assert.Equal(
        [
            "makePlan: Book your flight with Example Air / Book it on your airline's site and make its plan in Example Planner. Come back and press I've booked it: wayPoint then reads the plan.",
            "makePlan: wayPoint couldn't read the plan / No answer from Example Planner. Press I've booked it again in a moment.",
            "submitFiling: Submit the flight plan / File your plan on Example Net yourself.",
            "connect: Connect to Example Net in your client / Paste the callsign and the type in your client, then press Connect.",
            "disconnect: Disconnect from Example Net / You are parked and still connected: disconnect in your client.",
        ], run.Asks.Where(a => !a.StartsWith("makePlan: Reading your plan / ")));
        // The steps were taken by the pilot, and seen in what the services gave.
        var last = run.Said["state3590"]["flight"]!;
        Assert.Equal(new Dictionary<string, string?>
        {
            ["makePlan"] = "Plan made 10:00Z, XEXA to XEXB.", ["submitFiling"] = "Filed on Example Net as WPT101, 10:01Z", ["loadAtOrigin"] = "Your aircraft is at XEXA.",
            ["connect"] = "Connected as WPT101", ["disconnect"] = "Off Example Net",
        }, last["asks"]!.AsArray().ToDictionary(a => (string)a!["id"]!, a => (string?)a!["fact"]));
        // No tracker: no step of one, and no report to send.
        Assert.All(run.Said.Where(s => s.Key.StartsWith("state")), s => Assert.True(s.Value["flight"]!["report"] is null && s.Value["pegasus"] is null, s.Key));
    }

    [Fact]
    public void Every_value_a_missing_part_would_have_given_can_t_be_told()
    {
        var run = flights.Plain;
        foreach (var state in run.Said.Where(s => s.Key.StartsWith("state")).Select(s => s.Value["flight"]!))
        {
            // The network gives no ATIS, no outlines and no map, and nobody tells how the loading goes.
            foreach (var end in new[] { "departure", "arrival" })
            {
                Assert.Equal("""{"state":"cantTell","letter":null,"landing":[],"departure":[],"readAt":null}""", Text(state["network"]![end]!["atis"]!));
                Assert.Null(state["network"]![end]!["plannedRunway"]);
                Assert.Null(state["network"]![end]!["sameAsPlan"]);
                Assert.Null(state["weather"]![end]!["text"]);
            }
            Assert.Null(state["atc"]);
            Assert.Null(state["loading"]);
        }
        // The planner gives no fuel, no load and no time but the first: none is made up.
        var plan = run.Said["state900"]["flight"]!["plan"]!;
        foreach (var figure in new[] { "blockFuelKg", "takeoffFuelKg", "landingFuelKg", "paxCount" }) Assert.Null(plan[figure]);
        var metrics = run.Said["debrief"]["metrics"]!;
        foreach (var metric in new[] { "airTimePlan", "airTimeExpected", "tailwindPlan", "topOfClimbPlan", "topOfDescentPlan", "fuelBurn" })
            Assert.Equal((null, "cantTell"), (metrics[$"flight.{metric}"]!["value"], (string?)metrics[$"flight.{metric}"]!["confidence"]));
        // The planner doesn't tell an alternate, and that is not "no alternate": the filing, which has none, is neither the same nor another.
        foreach (var second in new[] { "state90", "state900" })
        {
            var flight = run.Said[second]["flight"]!;
            Assert.Null(flight["plan"]!["alternate"]);
            Assert.Equal((false, 0), ((bool)flight["network"]!["filing"]!["same"]!, flight["network"]!["filing"]!["differences"]!.AsArray().Count));
            var filing = flight["checks"]!.AsArray().Single(c => (string?)c!["id"] == "filing")!;
            Assert.Equal(("cantTell", "Can't tell: the alternate can't be compared"), ((string?)filing["state"], (string?)filing["note"]));
        }
        // The network keeps no past and announces nothing.
        Assert.Equal(("failed", "Example Net doesn't give your history to read."), ((string?)run.Said["history"]["state"], (string?)run.Said["history"]["problem"]));
        Assert.Equal(("noAnswer", 0), ((string?)run.Said["events"]["networkAt"], run.Said["events"]["network"]!.AsArray().Count));
    }

    // ---- K24b.5, and risk 1 with the program's own services in use ----

    /// <summary>
    /// The pinned flight on the airline, planner and network the program comes with, with the three invented ones there too, each with
    /// the pilot's account. It says what it always said, and none of the accounts of the invented ones went anywhere.
    /// </summary>
    [Fact]
    public async Task With_the_invented_services_there_the_airline_s_flight_says_what_it_always_said()
    {
        System.Collections.Concurrent.ConcurrentQueue<string> asked = new();
        var shipped = Registries.Ways;
        var ways = new ScenarioTable([.. shipped.Ids.Select(id => new Scenario(id, shipped.Of(id), Lasting: true)),
            new(ExampleRun.Way, new() { Airline = Three[0], Planner = Three[1], Network = Three[2] })]) { RealFlights = shipped.RealFlights };
        var net = new ExampleNet().Manifest;
        await using var run = await PinnedRun.Start(PinnedRun.Everything.Of(net).With(net.Settings[0], ExampleRun.Member)!, guests: new(
            [() => new ExampleAir(), () => new ExamplePlanner(), () => new ExampleNet()], ways, request =>
            {
                asked.Enqueue($"{request.RequestUri} {string.Join(' ', request.Headers.SelectMany(h => h.Value))} {request.Content?.ReadAsStringAsync().Result}");
                return null;
            }) { Keys = m => m.Id == Three[0] ? SecretKey.Parse(AirlineKeyTests.Token) : null });
        await PinnedFlightTests.Pinned(run, Tools.VamsysVatsim);

        Assert.Equal(3, run.Plugins[0].All.Count(p => Three.Contains(p.Id) && p.Failed is null));
        Assert.All(run.Plugins[0].All.Where(p => Three.Contains(p.Id)), p => Assert.All(p.Counts, c => Assert.Equal(0, c.Value.Calls)));
        Assert.Contains(asked, a => a.Contains(PinnedWeb.Member));
        Assert.Contains(asked, a => a.Contains("example-pilot"));
        Apart(asked);
        foreach (var said in run.Log.Append(Text(await run.State()))) Assert.DoesNotContain(ExampleRun.Member, said);
        foreach (var said in run.Log.Append(Text(await run.State()))) Assert.DoesNotContain(AirlineKeyTests.Token, said);
    }

    // ---- Risk 1, X32 and risk 5, X37 ----

    /// <summary>What is the pilot's at each service, and whose it is.</summary>
    private static readonly (string Mark, string Owner)[] Marks =
        [(AirlineKeyTests.Token, "exampleair"), (ExampleRun.Member, "examplenet"), (PinnedWeb.Member, "vatsim"), ("example-pilot", "simbrief"), ("airline.example", "vamsys")];

    /// <summary>Whatever was asked holds an account only where it is that service's own.</summary>
    private static void Apart(IEnumerable<string> asked)
    {
        var hosts = new[] { new ExampleAir().Manifest, new ExamplePlanner().Manifest, new ExampleNet().Manifest }.Concat(BuiltIn.All.Select(m => m().Manifest))
            .SelectMany(m => m.Sites.SelectMany(s => s.Hosts).Select(h => (Host: h, m.Id))).ToLookup(h => h.Host, h => h.Id);
        foreach (var call in asked)
            foreach (var (mark, owner) in Marks)
                Assert.True(!call.Contains(mark) || hosts[new Uri(call.Split(' ')[0]).Host].Contains(owner), $"{owner}'s own went to {call.Split(' ')[0]}");
    }

    [Fact]
    public void What_is_the_pilot_s_at_one_service_reaches_no_other_and_no_text()
    {
        var run = flights.Plain;
        // Each of the two that has something was given it, and to the word what the core hands over: no booking, account or plan of another's.
        Assert.Equal(new[] { "/place", "/flights/XEXA", "/aircraft/WPT101", "/events" }.Select(p => $"https://{ExampleAir.Host}{p} wayPoint/0.0.0 Bearer {AirlineKeyTests.Token} ").Order(),
            run.To(ExampleAir.Host).Distinct().Order());
        Assert.Equal([$"https://{ExamplePlanner.Host}/of/ wayPoint/0.0.0 "], run.To(ExamplePlanner.Host).Distinct());
        Assert.Equal([$"https://{ExampleNet.Host}/online wayPoint/0.0.0 ", $"https://{ExampleNet.Host}/plans/{ExampleRun.Member} wayPoint/0.0.0 "], run.To(ExampleNet.Host).Distinct().Order());
        Apart(run.Asked.Select(a => a.Text));
        // The key is in nothing that is said. The accounts are in the settings alone, each with its own plugin.
        Assert.All(run.Said, s => Assert.DoesNotContain(AirlineKeyTests.Token, Text(s.Value)));
        foreach (var (mark, _) in Marks)
        {
            Assert.All(run.Run.Log, l => Assert.DoesNotContain(mark, l));
            Assert.All(run.Said.Where(s => s.Key is not ("setup" or "plugins" or "catalogue")), s => Assert.DoesNotContain(mark, Text(s.Value)));
            Assert.DoesNotContain(mark, Text(run.Said["catalogue"]["page"]!));
        }
        foreach (var plugin in new[] { "plugins", "catalogue" }.SelectMany(said => run.Said[said]["plugins"]!.AsArray()))
            foreach (var (mark, owner) in Marks)
                Assert.True((string?)plugin!["id"] == owner || !Text(plugin).Contains(mark), $"{plugin!["id"]} shows what is {owner}'s");
    }

    // ---- Risk 2, X33 ----

    private static readonly string[] Acts = typeof(IAct).Assembly.GetTypes().Where(t => t.IsInterface && t != typeof(IAct) && typeof(IAct).IsAssignableFrom(t)).Select(t => t.Name).ToArray();

    /// <summary>Nobody was asked to act, no window was opened, no client was told anything, and none of the services the flight is not on was asked for anything.</summary>
    internal static void NothingIsDoneElsewhere(PinnedRun run)
    {
        Assert.Contains(nameof(IFilesPlans), Acts);
        Assert.Contains(nameof(IConnects), Acts);
        foreach (var plugin in run.Plugins.SelectMany(r => r.All))
            Assert.All(plugin.Counts.Where(c => Acts.Contains(c.Key)), c => Assert.True(c.Value.Calls == 0, $"{plugin.Id} was asked for {c.Key}"));
        Assert.Empty(run.Pages.Windows);
        Assert.Empty(run.Client.Sent);
    }

    [Fact]
    public void No_step_goes_to_a_service_the_flight_is_not_on()
    {
        var run = flights.Plain;
        NothingIsDoneElsewhere(run.Run);
        var others = Real.SelectMany(id => ExampleShapeTests.ManifestOf(id).Sites.SelectMany(s => s.Hosts)).ToArray();
        Assert.Empty(run.To(others));
        // The core's own roles say the same: with none chosen, or one that can't, nobody else steps in.
        var roles = run.Run.Plugins[0].Scenarios.Of(ExampleRun.Way)!;
        Assert.Equal((Three[0], Three[1], Three[2]), (roles.Airline, roles.Planner, roles.Network));
    }

    // ---- Risk 3, X34 ----

    [Fact]
    public void In_the_flight_the_feed_is_read_no_sooner_than_its_network_allows()
    {
        var times = flights.Plain.Asked.Where(a => a.Text.Contains("/online ")).Select(a => a.At).ToList();
        // Second by second for an hour, it is still read all the way.
        Assert.InRange(times.Count, 50, 61);
        Assert.All(times.Zip(times.Skip(1)), t => Assert.True(t.Second - t.First >= TimeSpan.FromSeconds(60), $"{t.First:T} and {t.Second:T}"));
    }

    /// <summary>The same run on the program's own services, for as long as it takes to connect: there wayPoint acts, and it is seen here.</summary>
    [Fact]
    public async Task On_the_program_s_own_services_the_same_run_sees_the_steps_taken()
    {
        await using var run = await PinnedRun.Start(PinnedRun.Everything with { FileForMe = true, ConnectForMe = true, BookForMe = true, MakePlan = true, HandleTracker = true, SubmitReport = true });
        foreach (var tool in Support.Programs.All) run.Programs.Runs(tool, true);
        await PinnedFlightTests.Fly(run, Tools.VamsysVatsim, Support.Example(), until: 150);
        Assert.Contains(run.Plugins.SelectMany(r => r.All), p => p.Id == "vatsim" && p.Counts.GetValueOrDefault(nameof(IFilesPlans))?.Calls == 1);
        Assert.True(Assert.Single(run.Client.Sent).Connect);
        Assert.NotEmpty(run.Pages.Windows);
    }

    // ---- Risk 4, X36 ----

    /// <summary>The core hands each text on as it came: it is neither read as markup nor half taken out. The page draws the same answers in tools/example-services.</summary>
    [Theory]
    [InlineData("lists", "flights/0/callsign", ExampleRun.Img)]
    [InlineData("lists", "flights/0/types/1", ExampleRun.Img)]
    [InlineData("lists", "fleet/aircraft/0/typeName", ExampleRun.Img)]
    [InlineData("events", "airline/events/0/name", ExampleRun.Img)]
    [InlineData("events", "airline/events/0/networks/0", ExampleRun.Img)]
    [InlineData("events", "network/0/name", ExampleRun.Img)]
    [InlineData("events", "network/0/type", ExampleRun.Img)]
    [InlineData("events", "network/0/description", ExampleRun.Img)]
    [InlineData("state90", "flight/plan/requestId", ExampleRun.Img)]
    [InlineData("state90", "flight/plan/alternate", ExampleRun.Img)]
    [InlineData("state90", "flight/plan/fixes/0/ident", ExampleRun.Img)]
    [InlineData("state90", "flight/plan/originRunway", ExampleRun.Img)]
    [InlineData("state90", "flight/plan/destinationRunway", ExampleRun.Img)]
    [InlineData("oddPlan", "flight/planRead/latest/requestId", ExampleRun.Img)]
    [InlineData("state90", "flight/network/filing/differences/2/planned", ExampleRun.Img)]
    [InlineData("state90", "flight/network/filing/differences/4/planned", $"XAAAB {ExampleRun.Img} XAAAC")]
    [InlineData("state90", "flight/network/departure/atis/letter", ExampleRun.Img)]
    [InlineData("state90", "flight/network/departure/online/0/frequency", ExampleRun.Bold)]
    [InlineData("state90", "flight/weather/arrival/text", $"{ExampleRun.Img} RUNWAY 27")]
    [InlineData("state900", "flight/network/squawk/assigned", ExampleRun.Bold)]
    [InlineData("state900", "flight/network/squawk/sent", ExampleRun.Bold)]
    [InlineData("state900", "flight/network/departure/online/1/name", $"Company {ExampleRun.Bold} XEXA")]
    [InlineData("state900", "flight/alerts/0/title", $"Radar {ExampleRun.Bold} XEXB is online")]
    [InlineData("debrief", "plan/fixes/0/ident", ExampleRun.Img)]
    public void A_service_s_text_stays_the_text_it_is(string answer, string path, string text) =>
        Assert.Equal(text, (string?)At(flights.Marked.Said[answer], path));

    [Fact]
    public void What_the_network_filed_reads_as_it_came()
    {
        var differences = flights.Marked.Said["state90"]["flight"]!["network"]!["filing"]!["differences"]!.AsArray();
        var bold = ExampleRun.Filed(ExampleRun.Bold);
        // Codes are compared in capitals, and a type is what stands before the first stroke.
        Assert.Equal([("departure", bold.ToUpperInvariant()), ("arrival", bold.ToUpperInvariant()), ("alternate", bold), ("aircraft", bold.Split('/')[0].ToUpperInvariant()),
            ("route", $"XAAAB {ExampleRun.Filed(ExampleRun.Img)} XAAAC")], differences.Select(d => ((string?)d!["field"], (string?)d["filed"])));
    }

    /// <summary>
    /// Where only a code, a level or a registration can stand, a text that is none is left out: the place the airline has
    /// the pilot at and its flights to one, its aircraft, an event's airport, the filed level, the airports of a past flight. A plan for
    /// such a registration is not taken.
    /// </summary>
    [Fact]
    public void Markup_in_place_of_a_code_is_left_out()
    {
        var run = flights.Marked;
        Assert.Equal(["XEXB", "XEXC"], run.Said["lists"]["flights"]!.AsArray().Select(f => (string?)f!["to"]));
        Assert.Equal(("unreadable", null, 0), ((string?)run.Said["lostPlace"]["at"], (string?)run.Said["lostPlace"]["from"], run.Said["lostPlace"]["flights"]!.AsArray().Count));
        Assert.DoesNotContain(run.To(ExampleAir.Host), a => Uri.UnescapeDataString(a).Contains(ExampleRun.Lost));
        Assert.Equal(["X-EXMP", "X-EXMQ"], run.Said["lists"]["fleet"]!["aircraft"]!.AsArray().Select(a => (string?)a!["registration"]));
        Assert.Equal(["XEXA", "XEXB"], run.Said["events"]["airline"]!["events"]![0]!["airports"]!.AsArray().Select(a => (string?)a));
        Assert.Equal("notTonights", (string?)At(run.Said["oddPlan"], "flight/planRead/latest/verdict"));
        Assert.Null(run.Said["oddPlan"]["flight"]!["plan"]);
        Assert.Equal([("2026-01-08", null, null), ("2026-01-07", "XEXA", null)], run.Said["insights"]["imported"]!["rows"]!.AsArray().Select(r => ((string?)r!["date"], (string?)r["from"], (string?)r["to"])));
        foreach (var lost in new[] { ExampleRun.Lost, ExampleRun.Filed(ExampleRun.Lost) })
            foreach (var said in run.Said.Values.Select(Text).Concat(run.Run.Log).Concat(run.Asks)) Assert.DoesNotContain(lost, said, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>With what words a service says that it can't answer is its own: the core says it in the core's.</summary>
    [Fact]
    public void A_service_s_own_reason_is_not_shown()
    {
        var run = flights.Marked;
        Assert.Equal("noAnswer", (string?)run.Said["sorryLists"]["at"]);
        Assert.Equal(("failed", "No answer from Example Planner."), ((string?)run.Said["state9"]["flight"]!["planRead"]!["state"], (string?)run.Said["state9"]["flight"]!["planRead"]!["message"]));
        Assert.Contains(run.Asked, a => a.Text.Contains("/online "));
        // Its feed was not read for minutes, and what it said of that is nowhere.
        Assert.Equal("unknown", (string?)run.Said["state1440"]["flight"]!["network"]!["state"]);
        foreach (var said in run.Said.Values.Select(Text).Concat(run.Run.Log).Concat(run.Asks)) Assert.DoesNotContain("because", said);
    }

    /// <summary>The filed level is compared: one that differs is said. One that is no level is said to be nothing that can be compared, and its text is not in it.</summary>
    [Fact]
    public void A_filed_level_that_is_none_is_not_compared()
    {
        var plan = Plans.Read("matching.json").Plan! with { InitialAltitudeFt = 25000 };
        FilingVerdict With(string level) => FilingComparison.Judge(plan, new("WPT101", "XEXA", "XEXB", null, level, "XTWN", "", null));
        var other = With("FL230");
        Assert.Equal(new("level", "FL230", "FL250"), Assert.Single(other.Differences, d => d.Field == "level"));
        Assert.DoesNotContain("level", other.CantTell);
        var none = With(ExampleRun.Filed(ExampleRun.Lost));
        Assert.Contains("level", none.CantTell);
        Assert.DoesNotContain(none.Differences, d => d.Field == "level");
        // In the flight the level was filed so, on every plan, and all else that differs is said.
        Assert.DoesNotContain(flights.Marked.Said["state90"]["flight"]!["network"]!["filing"]!["differences"]!.AsArray(), d => (string?)d!["field"] == "level");
    }

    [Fact]
    public void In_a_notification_markup_is_text_too()
    {
        Snapshot Of(string name) => JsonSerializer.Deserialize<Snapshot>(flights.Marked.Said[name].ToJsonString(), Snapshot.Json)!;
        var rules = new ToastRules();
        rules.Look(Of("state90"), new(), inFront: false);
        var toasts = rules.Look(Of("state900"), new(), inFront: false).OfType<ToastChange.Show>().Select(s => s.Toast).ToList();
        var toast = Assert.Single(toasts, t => t.Kind == ToastKind.AtcOnline);
        Assert.Equal($"Radar {ExampleRun.Bold} XEXB is online", toast.Title);
        // The same with every text of it an image.
        foreach (var shown in new[] { toast, toast with { Title = ExampleRun.Img, Body = ExampleRun.Img } })
        {
            var xml = XDocument.Parse(WindowsToasts.Xml(shown));
            Assert.Equal([shown.Title, shown.Body], xml.Descendants("text").Select(t => t.Value));
            Assert.DoesNotContain(xml.Descendants(), e => e.Name.LocalName is "b" or "img");
        }
    }

    /// <summary>The answers the page is drawn with in tools/example-services/markup.test.mjs. The switch of <see cref="PinnedFile"/> writes them anew.</summary>
    [Fact]
    public void The_page_s_test_draws_what_the_core_says()
    {
        var said = flights.Marked.Said;
        var id = flights.Marked.Run.FlightId!;
        var drawn = new JsonObject();
        foreach (var name in new[] { "start", "catalogue", "state90", "state900", "state2540", "state3590", "lists", "events", "debrief", "history", "brought", "insights" }) drawn[name] = JsonNode.Parse(said[name].ToJsonString().Replace(id, "{flight}"));
        foreach (var state in new[] { "state90", "state900", "state2540", "state3590" })
        {
            var flight = drawn[state]!["flight"]!.AsObject();
            flight["staticId"] = "drawn at random";
            drawn[state]!["lists"]!["version"] = "a version";
            // The line of the flight is a figure and no text.
            if (flight["profile"] is JsonArray or JsonObject) flight.Remove("profile");
        }
        foreach (var at in new[] { "start", "lists" }) (at == "start" ? drawn[at]!["lists"]! : drawn[at]!)["version"] = "a version";
        drawn["history"]!["preview"]!["stamp"] = "a stamp";
        // The clock goes on by a second at each look at the history, so how far it is by then follows the speed of the PC.
        const string Then = "2026-01-10T10:59:55+00:00";
        foreach (var (part, name) in new[] { (drawn["history"]!["preview"]!, "readAt"), (drawn["brought"]!["kept"]!, "at"), (drawn["insights"]!, "now"), (drawn["insights"]!["imported"]!, "broughtInAt") })
        {
            Assert.True(DateTimeOffset.TryParse((string?)part[name], out _), $"{name} has no time.");
            part[name] = Then;
        }
        // Of the program's own plugins the page draws no more here than it does of any.
        var plugins = drawn["catalogue"]!["plugins"]!.AsArray();
        foreach (var other in plugins.Where(p => !Three.Contains((string?)p!["id"])).ToList()) plugins.Remove(other);
        // The press of a switch goes by the setup of the moment, and no answer kept here holds a field called key.
        foreach (var three in plugins) Assert.True(three!.AsObject().Remove("use"));
        PinnedFile.Check("marked", drawn, Path.Combine(PluginScanTests.Root(), "tests", "fixtures", "example-services"), PinnedFile.Writes(Environment.GetEnvironmentVariable));
    }
}
