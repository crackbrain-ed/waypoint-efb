using System.Collections.Immutable;
using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Tests.Plugins;

/// <summary>The three invented services, each without some parts its contract lets it leave out, by the names of these.</summary>
internal sealed class LessAir(params string[] without) : IPlugin, IAirline
{
    private readonly ExampleAir _air = new();
    public PluginManifest Manifest => _air.Manifest;
    public AirlineFacts Facts => _air.Facts;
    public void Start(IPluginHost host) => _air.Start(host);
    private Task<Answer<T>> Has<T>(string part, Func<Task<Answer<T>>> ask) where T : notnull => without.Contains(part) ? Answer.NoneAsync<T>() : ask();
    public Task<Answer<string>> PlaceAsync(CancellationToken ct) => Has(nameof(PlaceAsync), () => _air.PlaceAsync(ct));
    public Task<Answer<ImmutableList<AirlineFlight>>> FlightsAsync(string from, CancellationToken ct) => Has(nameof(FlightsAsync), () => _air.FlightsAsync(from, ct));
    public Task<Answer<ImmutableList<AirlineAircraft>>> AircraftAsync(AirlineFlight flight, CancellationToken ct) => Has(nameof(AircraftAsync), () => _air.AircraftAsync(flight, ct));
    public Task<Answer<ImmutableList<ServiceEvent>>> EventsAsync(CancellationToken ct) => Has(nameof(EventsAsync), () => _air.EventsAsync(ct));
}

internal sealed class LessPlanner(params string[] without) : IPlugin, IPlanSource
{
    private readonly ExamplePlanner _planner = new();
    public PluginManifest Manifest => _planner.Manifest;
    public PlanSourceFacts Facts => _planner.Facts;
    public void Start(IPluginHost host) => _planner.Start(host);
    private Task<Answer<T>> Has<T>(string part, Func<Task<Answer<T>>> ask) where T : notnull => without.Contains(part) ? Answer.NoneAsync<T>() : ask();
    public Task<Answer<PlanFound>> LatestAsync(string pilot, CancellationToken ct) => Has(nameof(LatestAsync), () => _planner.LatestAsync(pilot, ct));
    public Task<Answer<ImmutableList<SourcePlan>>> RecentAsync(string pilot, CancellationToken ct) => Has(nameof(RecentAsync), () => _planner.RecentAsync(pilot, ct));
    public Task<Answer<SourcePlan>> KeptAsync(string document, CancellationToken ct) => Has(nameof(KeptAsync), () => _planner.KeptAsync(document, ct));
}

internal sealed class LessNet(params string[] without) : IPlugin, IFlyingNetwork
{
    private readonly ExampleNet _net = new(filings: !without.Contains(nameof(IFlyingNetwork.FiledAsync)));
    public PluginManifest Manifest => _net.Manifest;
    public FlyingNetworkFacts Facts => _net.Facts;
    public void Start(IPluginHost host) => _net.Start(host);
    public Task<Answer<NetworkLook>> LookAsync(string? memberId, DateTimeOffset now, CancellationToken ct) =>
        without.Contains(nameof(LookAsync)) ? Answer.NoneAsync<NetworkLook>() : _net.LookAsync(memberId, now, ct);
    public Task<Answer<ImmutableList<FiledPlan>>> FiledAsync(string memberId, CancellationToken ct) => _net.FiledAsync(memberId, ct);
    public Answer<NetworkStationKind> KindOf(string station) => without.Contains(nameof(KindOf)) ? Answer.NotGiven<NetworkStationKind>() : _net.KindOf(station);
}

/// <summary>K24b, risk 7: every part that a service may leave out is left out once, and the flight goes on without it.</summary>
public sealed class ExampleWithoutTests
{
    /// <summary>What each invented service lacks as it is. The rest of its role's optional parts are left out here, in the flights below.</summary>
    [Fact]
    public void Each_optional_part_is_absent_in_one_of_the_three_or_is_left_out_here()
    {
        string[] lacks =
        [
            "IAirline.AirlinesAsync", "IAirline.BookingsAsync", "IPlanSource.AirframesAsync", "IPlanSource.TaggedAsync",
            "IFlyingNetwork.AreasAsync", "IFlyingNetwork.AtisAsync", "IFlyingNetwork.EventsAsync", "IFlyingNetwork.HistoryAsync", "IFlyingNetwork.HoursAsync", "IFlyingNetwork.PastFilingsAsync", "IFlyingNetwork.PlacesAsync",
        ];
        string[] leftOut =
        [
            "IAirline.PlaceAsync", "IAirline.FlightsAsync", "IAirline.AircraftAsync", "IAirline.EventsAsync", "IPlanSource.LatestAsync", "IPlanSource.RecentAsync", "IReadsKeptPlans.KeptAsync",
            "IFlyingNetwork.LookAsync", "IFlyingNetwork.FiledAsync", "IFlyingNetwork.KindOf",
        ];
        (IPlugin Plugin, Type Role)[] three = [(new ExampleAir(), typeof(IAirline)), (new ExamplePlanner(), typeof(IPlanSource)), (new ExamplePlanner(), typeof(IReadsKeptPlans)), (new ExampleNet(), typeof(IFlyingNetwork))];
        var all = three.SelectMany(t => t.Role.GetMethods().Where(m => !m.IsAbstract).Select(m => $"{t.Role.Name}.{m.Name}")).ToList();
        var given = three.SelectMany(t => ExampleShapeTests.Parts(t.Plugin, t.Role).Select(p => $"{t.Role.Name}.{p}")).ToList();
        Assert.Equal(lacks.Order(), all.Except(given).Order());
        Assert.Equal(leftOut.Order(), given.Order());

        // What is a contract of its own beside the role: none of the three has one, by name.
        Type[] beside = [.. typeof(IAct).Assembly.GetTypes().Where(t => t.IsInterface && t != typeof(IAct) && typeof(IAct).IsAssignableFrom(t)), typeof(IFilingPage), typeof(IAirlinePages)];
        Assert.Superset(new HashSet<string> { "IFilesPlans", "IBooksFlights", "IJumpseats", "ISwitchesAirlines", "ISendsPlans", "IMakesPlans", "IConnects", "IFilingPage", "IAirlinePages" }, beside.Select(t => t.Name).ToHashSet());
        foreach (var part in beside) Assert.DoesNotContain(three, t => part.IsInstanceOfType(t.Plugin));
        // And what a role tells of itself: no tags, types, outlines, clients, filing, map, or way to step away.
        Assert.Equal(new AirlineFacts(), new ExampleAir().Facts);
        Assert.Equal(new PlanSourceFacts(), new ExamplePlanner().Facts);
        var net = new ExampleNet().Facts;
        Assert.Empty(net.Clients);
        Assert.Equal(new FlyingNetworkFacts() with { Names = net.Names, Clients = net.Clients }, net);
    }

    private sealed class Flown : IAsyncDisposable
    {
        public PinnedRun Run = null!;
        public readonly Dictionary<int, JsonNode> At = [];
        public readonly List<string> Asks = [];
        public JsonNode Lists = null!, Events = null!, Debrief = null!;
        public ValueTask DisposeAsync() => Run.DisposeAsync();
    }

    /// <summary>The example flight on the three, up to its debrief. The pilot makes and files the plan and connects.</summary>
    /// <param name="listed">The airline gives its flights and its events: each is waited for by its row, and the aircraft of the flight are asked for.</param>
    private static async Task<Flown> Fly(IPlugin air, IPlugin planner, IPlugin net, bool listed = true)
    {
        var flown = new Flown();
        var (made, now, start) = (false, 0, Support.Example().StartUtc);
        string? Answers(HttpRequestMessage request) => (request.RequestUri!.Host, request.RequestUri.AbsolutePath) switch
        {
            (ExamplePlanner.Host, _) => !made ? "" : ExamplePlanner.Line("P1", flown.Run.Now, off: start.AddMinutes(5), more: ["callsign=WPT101", "route=XAAAB DCT XAAAC", "level=25000", "alternate=XEXC"]),
            (ExampleAir.Host, "/place") => "XEXA",
            (ExampleAir.Host, "/flights/XEXA") => $"WPT101|XEXA|XEXB|XTWN|{start.AddMinutes(5):O}",
            (ExampleAir.Host, "/events") => $"7|Invented evening|{start:O}|{start.AddHours(2):O}|XEXA|example net|",
            (ExampleAir.Host, _) => "X-EXMP|Example type|",
            (ExampleNet.Host, "/online") => $"made|{flown.Run.Now:O}\nstation|Tower XEXA|120.500" + (now is >= 100 and < 3500 ? $"\npilot|{ExampleRun.Member}|WPT101|1200|1200|XEXA>XEXB>XEXC>FL250>XTWN>XAAAB DCT XAAAC" : ""),
            (ExampleNet.Host, _) => now >= 60 ? $"plan|WPT101|XEXA>XEXB>XEXC>FL250>XTWN>XAAAB DCT XAAAC|{flown.Run.Now:O}" : "",
            _ => null,
        };
        var shipped = Registries.Ways;
        var ways = new ScenarioTable([new(ExampleRun.Way, new() { Airline = "exampleair", Planner = "exampleplanner", Network = "examplenet" }, Lasting: true),
            .. shipped.Ids.Select(id => new Scenario(id, shipped.Of(id), Lasting: true))]) { RealFlights = shipped.RealFlights };
        var manifest = new ExampleNet().Manifest;
        var settings = (PinnedRun.Everything with { Scenarios = [.. ways.Ids], FileForMe = true, ConnectForMe = true, BookForMe = true, MakePlan = true, HandleTracker = true, SubmitReport = true })
            .Of(manifest).With(manifest.Settings[0], ExampleRun.Member)!;
        flown.Run = await PinnedRun.Start(settings, guests: new([() => air, () => planner, () => net], ways, Answers) { Keys = m => m.Id == "exampleair" ? SecretKey.Parse(AirlineKeyTests.Token) : null });
        var run = flown.Run;
        foreach (var tool in Support.Programs.All) run.Programs.Runs(tool, true);

        async Task<JsonNode> Ready(string path, string what, Func<JsonNode, bool> there)
        {
            var until = DateTime.UtcNow.AddSeconds(30);
            JsonNode said;
            while (!there(said = await run.Get(path)))
            {
                Assert.True(DateTime.UtcNow < until, $"{what} did not come within 30 seconds. {path}: {said.ToJsonString()}");
                await Task.Delay(10);
            }
            return said;
        }
        await run.Post("/api/airline/read", new { again = true });
        if (listed)
        {
            flown.Lists = await Ready("/api/airline/lists", "The airline's one flight", l => (string?)l["at"] == "ready" && l["flights"]!.AsArray().Count == 1);
            // The events are read by themselves after the flights, and are waited for here: aircraft that can't be read, asked for before
            // that, take the reading of the events with them ("unreadable", and not asked again), as in 1.0.12.
            flown.Events = await Ready("/api/events", "The airline's one event", e => (string?)e["airline"]!["at"] == "ready" && e["airline"]!["events"]!.AsArray().Count == 1);
            var row = flown.Lists["flights"]![0]!;
            await run.Post("/api/airline/aircraft", new { to = "XEXB", flight = (string?)row["callsign"], callsign = (string?)row["callsign"], departs = (string?)row["departs"], version = (string?)flown.Lists["version"] });
            flown.Lists = await Ready("/api/airline/lists", "An answer for the aircraft", l => (string?)l["fleet"]?["at"] is not (null or "none" or "reading"));
        }
        else
        {
            // Without a flight there is none to ask the aircraft of.
            flown.Lists = await Ready("/api/airline/lists", "An answer for the flights", l => (string?)l["at"] is not ("reading" or "none"));
            flown.Events = await Ready("/api/events", "An end of the events", e => (string?)e["airline"]!["at"] != "reading");
        }

        await PinnedFlightTests.Fly(run, ExampleRun.Way, Support.Example(), pilot: false, until: 3590, each: async second =>
        {
            now = second;
            if (second == 10)
            {
                made = true;
                await run.Post($"/api/flights/{run.FlightId}/plan/read", new { reason = "made" });
                await run.Until(s => (string?)s["flight"]!["planRead"]!["state"] != "reading", "the answer of the planner");
            }
            var state = await run.State();
            if (state["flight"] is not { } flight) return;
            foreach (var ask in flight["asks"]!.AsArray().Where(a => (string?)a!["state"] == "current").Select(a => $"{a!["id"]}: {a["title"]} / {a["line"]}")
                // Whether the moment of the reading is seen is chance.
                .Where(a => !flown.Asks.Contains(a) && !a.StartsWith("makePlan: Reading your plan / "))) flown.Asks.Add(ask);
            if (second is 90 or 900 or 3590) flown.At[second] = state;
        });
        flown.Debrief = await run.Get($"/api/flights/{run.FlightId}/debrief");
        // Nothing that is left out counts as a fault.
        Assert.All(run.Plugins.SelectMany(r => r.All), p => Assert.True(p.Failed is null && p.Counts.Values.All(c => c is { Failures: 0, Off: false }), p.Id));
        ExampleServicesTests.NothingIsDoneElsewhere(run);
        return flown;
    }

    private const string Book = "makePlan: Book your flight with Example Air / Book it on your airline's site and make its plan in Example Planner. Come back and press I've booked it: wayPoint then reads the plan.",
        FileIt = "submitFiling: Submit the filing / File your plan on Example Net yourself.",
        Connect = "connect: Connect to Example Net in your client / Paste the callsign and the type in your client, then press Connect.",
        Disconnect = "disconnect: Disconnect from Example Net / You are parked and still connected: disconnect in your client.";

    private static string? Check(JsonNode state, string id) => state["flight"]!["checks"]!.AsArray().FirstOrDefault(c => (string?)c!["id"] == id) is { } check ? $"{check["state"]} {check["note"]}" : null;

    /// <summary>What a list that could not be read leaves: no row, and no time at which it was read.</summary>
    private static void NotRead(JsonNode list, string rows)
    {
        Assert.Equal(("unreadable", null, 0), ((string?)list["at"], (string?)list["readAt"], list[rows]!.AsArray().Count));
    }

    /// <summary>With nothing but its name each: there is no plan, and nothing of the network is known. The flight is flown and has its debrief.</summary>
    [Fact]
    public async Task With_every_optional_part_left_out_the_flight_is_flown_and_nothing_is_made_up()
    {
        await using var flown = await Fly(new LessAir("PlaceAsync", "FlightsAsync", "AircraftAsync", "EventsAsync"), new LessPlanner("LatestAsync", "RecentAsync", "KeptAsync"), new LessNet("LookAsync", "FiledAsync", "KindOf"), listed: false);
        NotRead(flown.Lists, "flights");
        Assert.Null(flown.Lists["from"]);
        Assert.Empty(flown.Events["airline"]!["events"]!.AsArray());
        Assert.Equal([Book, "makePlan: wayPoint couldn't read the plan / No answer from Example Planner Press I've booked it again in a moment."], flown.Asks);
        foreach (var state in flown.At.Values)
        {
            Assert.Null(state["flight"]!["plan"]);
            var network = state["flight"]!["network"]!;
            Assert.Equal(("unknown", "No fresh answer from Example Net.", null), ((string?)network["state"], (string?)network["why"], (string?)network["callsign"]));
            // Nobody is said to be offline there: who is online is not known.
            foreach (var end in new[] { "departure", "arrival" }) Assert.Null(network[end]!["online"]);
            Assert.Equal("none", (string?)network["filing"]!["state"]);
        }
        Assert.Equal("completed", (string?)flown.At[3590]["flight"]!["status"]);
        Assert.Null(flown.Debrief["plan"]);
        Assert.False((bool)flown.Debrief["first"]!["connected"]!);
    }

    /// <summary>FlightsAsync, EventsAsync, RecentAsync, KeptAsync, FiledAsync and KindOf left out; what stands beside each is there.</summary>
    [Fact]
    public async Task Without_the_flights_the_recent_plans_the_filings_and_the_kinds_the_rest_is_as_ever()
    {
        await using var flown = await Fly(new LessAir("FlightsAsync", "EventsAsync"), new LessPlanner("RecentAsync", "KeptAsync"), new LessNet("FiledAsync", "KindOf"), listed: false);
        NotRead(flown.Lists, "flights");
        Assert.Empty(flown.Events["airline"]!["events"]!.AsArray());
        // The latest plan alone is enough. What is filed can't be told, before the connect and after it: the filing stays the pilot's.
        Assert.Equal([Book, FileIt, Disconnect], flown.Asks);
        Assert.Equal("matches made 10:00Z", Check(flown.At[90], "tonights"));
        foreach (var state in new[] { flown.At[90], flown.At[900] }) Assert.Equal("cantTell Can't tell: Example Net doesn't show what is filed", Check(state, "filing"));
        Assert.Equal("online", (string?)flown.At[900]["flight"]!["network"]!["state"]);
        Assert.Equal("completed", (string?)flown.At[3590]["flight"]!["status"]);
        Assert.NotNull(flown.Debrief["plan"]);
        // A station whose kind can't be told may not call the pilot, and a plan kept with a flight is not read back.
        var plugins = flown.Run.Plugins[0];
        Assert.False(FlightNetwork.Of(plugins, plugins.Scenarios.Of(ExampleRun.Way)!).Calls("Tower XEXA"));
        Assert.Equal(KeptPlan.Broken, await PluginPlans.Of(plugins).KeptAsync(ExamplePlanner.Line("P1", flown.Run.Now)));
    }

    /// <summary>AircraftAsync, LatestAsync and LookAsync left out; what stands beside each is there.</summary>
    [Fact]
    public async Task Without_the_aircraft_the_latest_plan_and_the_feed_the_rest_is_as_ever()
    {
        await using var flown = await Fly(new LessAir("AircraftAsync"), new LessPlanner("LatestAsync"), new LessNet("LookAsync"));
        Assert.True((string?)flown.Lists["at"] == "ready", flown.Lists.ToJsonString());
        Assert.Equal(["XEXB"], flown.Lists["flights"]!.AsArray().Select(f => (string?)f!["to"]));
        NotRead(flown.Lists["fleet"]!, "aircraft");
        Assert.True((string?)flown.Events["airline"]!["at"] == "ready", flown.Events.ToJsonString());
        Assert.Equal(["Invented evening"], flown.Events["airline"]!["events"]!.AsArray().Select(e => (string?)e!["name"]));
        // The recent plans have the one of this flight, and the filing is seen. Whether the pilot is connected can't be told: the ask stays, and none to disconnect comes.
        Assert.Equal([Book, FileIt, Connect], flown.Asks);
        Assert.Equal(("matches made 10:00Z", "matches filed 10:01Z", "waiting once connected"), (Check(flown.At[90], "tonights"), Check(flown.At[90], "filing"), Check(flown.At[900], "callsign")));
        foreach (var state in flown.At.Values)
        {
            Assert.Equal(("unknown", "No fresh answer from Example Net."), ((string?)state["flight"]!["network"]!["state"], (string?)state["flight"]!["network"]!["why"]));
            Assert.Null(state["flight"]!["network"]!["departure"]!["online"]);
        }
        Assert.Equal("completed", (string?)flown.At[3590]["flight"]!["status"]);
        // The other side of what is left out above.
        var plugins = flown.Run.Plugins[0];
        Assert.True(FlightNetwork.Of(plugins, plugins.Scenarios.Of(ExampleRun.Way)!).Calls("Tower XEXA"));
        Assert.Equal("P1", (await PluginPlans.Of(plugins).KeptAsync(ExamplePlanner.Line("P1", flown.Run.Now))).Plan?.RequestId);
    }
}
