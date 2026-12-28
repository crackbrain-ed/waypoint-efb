using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Replay;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;

namespace WayPoint.Tests;

/// <summary>
/// K1.1: the example flight in each scenario, as <c>GET /api/state</c> and <c>GET /api/setup</c> answer it, the order its programs
/// start in and what is asked to close when the sim has gone. And the count of outside calls of one flight.
/// </summary>
public sealed class PinnedFlightTests
{
    /// <summary>In seconds of the example flight: loading, taxi, climb, cruise, approach and the stand after it.</summary>
    private static readonly (int Second, string Name)[] Moments =
        [(65, "loading"), (300, "taxi"), (900, "climb"), (1450, "cruise"), (2540, "approach"), (2880, "onStand")];
    private const int End = 2880;

    public static TheoryData<string> Scenarios => [.. Tools.Scenarios];

    private static readonly string[][] Named = [[Tools.VamsysVatsim], [Tools.VamsysOffline, Tools.JustFly]];

    /// <summary>The whole flights take long, so three classes share them. The last has every scenario not named, so a new one is flown too.</summary>
    public static TheoryData<string> Lane(int lane) => [.. lane < Named.Length ? Named[lane] : Tools.Scenarios.Except(Named.SelectMany(n => n))];

    [Theory]
    [MemberData(nameof(Lane), 0)]
    public async Task The_example_flight_says_what_it_said(string scenario)
    {
        await using var run = await PinnedRun.Start(PinnedRun.Everything);
        await Pinned(run, scenario);
    }

    /// <summary>The whole flight against its pin.</summary>
    internal static async Task Pinned(PinnedRun run, string scenario)
    {
        run.Programs.Stays = ProgramId.ActiveSky;
        foreach (var tool in Support.Programs.All) run.Programs.Runs(tool, true);
        var flown = await Fly(run, scenario, Support.Example());
        // A plugin that a test brought along has its row in the state; the pin is of the program's own.
        var own = WayPoint.Plugins.BuiltIn.All.Select(make => make().Manifest.Id).ToHashSet();
        foreach (var rows in flown.Select(m => m!["state"]?["plugins"]).OfType<JsonArray>())
            foreach (var guest in rows.Where(p => !own.Contains(p!["id"]!.GetValue<string>())).ToList()) rows.Remove(guest);

        // The sim goes: the countdown, then who is asked, and who stays.
        run.Programs.Runs(ProgramId.Msfs2024, false);
        JsonNode? countdown = null;
        await run.Pass(90, async () => countdown ??= (await run.State())["closing"]?.DeepClone());
        var after = (await run.State())["closing"]?.DeepClone();

        PinnedFile.Check($"flight-{scenario}", new JsonObject
        {
            ["moments"] = flown,
            ["closing"] = new JsonObject { ["first"] = countdown, ["asked"] = PinnedFile.Of(run.Programs.Closed), ["after"] = after },
            ["outsideCalls"] = PinnedFile.Of(run.Outside.Asked.GroupBy(c => c).ToDictionary(g => g.Key, g => g.Count())),
        });
    }

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task The_programs_start_in_the_order_they_did(string scenario)
    {
        await using var run = await PinnedRun.Start(PinnedRun.Everything);
        await run.AddApps();
        await Begin(run, scenario);
        var said = new JsonArray();
        var connected = false;
        await run.Pass(150, async () =>
        {
            // The sim lets wayPoint in some seconds after it was started: what waits for it goes on.
            if (!connected && run.Programs.Started.Contains("msfs2024") && said.Count > 0 && (connected = true)) await run.Connect();
            var starting = (await run.State())["flight"]!["starting"]?.DeepClone();
            if (!JsonNode.DeepEquals(starting, said.LastOrDefault())) said.Add(starting);
        });
        PinnedFile.Check($"start-{scenario}", new JsonObject
        {
            ["asked"] = PinnedFile.Of(run.Programs.Started), ["setup"] = Setup(await run.Get("/api/setup"), scenario), ["starting"] = said,
        });
    }

    /// <summary>A type whose flap lever has names: the example flight's own type has none. K11.4: the A220's model text is read as its type.</summary>
    [Theory]
    [InlineData("A320", "values-a320")]
    [InlineData("A220-300", "values-a220")]
    public async Task The_flap_lever_the_autopilot_and_Mach_read_as_they_did(string model, string pin)
    {
        await using var run = await PinnedRun.Start(PinnedRun.Everything);
        foreach (var tool in Support.Programs.All) run.Programs.Runs(tool, true);
        var flight = new JsonArray();
        await Fly(run, Tools.JustFly, Support.Example(), model, 900, async second =>
        {
            if (second is 60 or 300 or 700 or 900) flight.Add(new JsonObject { ["second"] = second, ["values"] = (await run.State())["values"]!.DeepClone() });
        });
        PinnedFile.Check(pin, flight);
    }

    private static async Task<string> Begin(PinnedRun run, string scenario, Func<Task>? started = null)
    {
        var body = scenario == Tools.JustFly ? (object)new { scenario, from = "XEXA", to = "XEXB" }
            : new { scenario, from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", callsign = "WPT101", departureTime = "11:00" };
        await run.Post("/api/flights", body);
        // An airline's flight begins once the look before it has ended.
        await run.Until(s => s["flight"] is not null, "The flight");
        var id = (await run.State())["flight"]!["id"]!.GetValue<string>();
        run.FlightId = id;
        if (started is not null) await started();
        if (!Tools.HasPlan(scenario)) return id;
        await run.Until(s => s["flight"]!["planRead"]!["state"]!.GetValue<string>() == "idle", "The first look at SimBrief");
        run.Outside.Made = true;
        await run.Post($"/api/flights/{id}/plan/read", new { reason = "made" });
        await run.Until(s => s["flight"]!["plan"] is not null && s["flight"]!["planRead"]!["state"]!.GetValue<string>() == "idle"
            && s["flight"]!["twin"]?["outcome"] is not null, "The plan and the real flight");
        return id;
    }

    /// <summary>Start in the third second and the plan right after it, then the flight second by second.</summary>
    internal static async Task<JsonArray> Fly(PinnedRun run, string scenario, FixtureFlight flight, string? type = null, int until = End,
        Func<int, Task>? each = null, bool pilot = true, Func<Task>? started = null)
    {
        var all = flight.Signals().ToList();
        var last = all.OfType<SimSampled>().Last();
        for (var at = last.At.AddSeconds(1); at <= flight.StartUtc.AddSeconds(until); at = at.AddSeconds(1)) all.Add(last with { At = at });
        var moments = new JsonArray();
        JsonNode? before = null;
        string? id = null;
        foreach (var second in all.Where(s => s.At <= flight.StartUtc.AddSeconds(until)).GroupBy(s => (int)Math.Ceiling((s.At - flight.StartUtc).TotalSeconds)))
        {
            await run.Feed(second.Select(s => s is SimSampled sampled ? sampled with { Sample = Flown(sampled.Sample, type) } : s),
                flight.StartUtc.AddSeconds(second.Key));
            if (second.Key == 3) id = await Begin(run, scenario, started);
            await run.Second(second.Key);
            if (each is not null) await each(second.Key);
            // The pilot's own press, once Pegasus waits for it.
            if (pilot && scenario is Tools.VamsysOffline or Tools.VamsysVatsim && second.Key % 5 == 0 && id is not null
                && (await run.State())["flight"]!["asks"]!.AsArray().Any(a => a!["id"]!.GetValue<string>() == "refreshPegasus" && a["state"]!.GetValue<string>() == "current"))
                await run.Post($"/api/flights/{id}/asks/refreshPegasus/done");
            if (Moments.FirstOrDefault(m => m.Second == second.Key) is { Name: { } name } moment)
            {
                var now = State(await run.State(), id!, whole: scenario == Tools.VamsysVatsim && second.Key == End);
                moments.Add(new JsonObject { ["second"] = moment.Second, ["name"] = name, [before is null ? "state" : "changed"] = Changed(before, now) });
                before = now;
            }
        }
        return moments;
    }

    /// <summary>The callsign and, where one is given, the type of the example flight's aircraft.</summary>
    private static SimSample Flown(SimSample sample, string? type) => sample with
    {
        AtcAirline = sample.AtcAirline is null ? null : "WPT", AtcFlightNumber = sample.AtcFlightNumber is null ? null : "101",
        AtcModel = type ?? sample.AtcModel,
    };

    /// <summary>The state without what is drawn at random. The line of points of the whole flight is long and the same in every
    /// scenario: one of them pins it, at the end.</summary>
    private static JsonNode State(JsonNode state, string id, bool whole)
    {
        var flight = state["flight"]!.AsObject();
        if (!whole && flight.ContainsKey("profile")) flight["profile"] = "there";
        if (flight.ContainsKey("staticId")) flight["staticId"] = "drawn at random";
        return JsonNode.Parse(state.ToJsonString().Replace(id, "{flight}"))!;
    }

    /// <summary>What is not as it was at the moment before: every key that changed, with a list whole, and "gone" for one that left.</summary>
    internal static JsonNode? Changed(JsonNode? before, JsonNode? now)
    {
        if (before is not JsonObject was || now is not JsonObject @is) return now?.DeepClone();
        var said = new JsonObject();
        foreach (var (key, value) in @is)
            if (!was.ContainsKey(key) || !JsonNode.DeepEquals(was[key], value)) said[key] = Changed(was[key], value);
        foreach (var (key, _) in was)
            if (!@is.ContainsKey(key)) said[key] = "gone";
        return said;
    }

    private static JsonNode Setup(JsonNode setup, string scenario)
    {
        var flows = setup["flows"]!.AsObject();
        foreach (var other in Tools.Scenarios.Except([scenario])) flows.Remove(other);
        return PinnedSetupTests.Masked(setup);
    }
}
