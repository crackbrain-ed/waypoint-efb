using System.Text.Json.Nodes;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// K27.2, R12: a new aircraft and a new program are added by what this project holds and nothing else: one file of data
/// (<see cref="AircraftProfileTests.Example"/>), one class (<see cref="ExampleTool"/>), their lines in the list, and a way to fly that names the program.
/// </summary>
public sealed class AddedPluginsTests
{
    private const string Way = "exampleLoading";

    [Fact]
    public async Task An_aircraft_and_a_program_added_from_outside_are_shown_set_up_and_flown_with()
    {
        var shipped = Registries.Ways;
        var ways = new ScenarioTable([.. shipped.Ids.Select(id => new Scenario(id, shipped.Of(id), Lasting: true)),
            new(Way, shipped.Of(Tools.SimBriefOffline) with { Loading = "exampletool" })]) { RealFlights = shipped.RealFlights };
        var settings = PinnedRun.Everything with { Scenarios = [.. ways.Ids], Tools = PinnedRun.Everything.Tools.Append(new("exampletool", true)).ToDictionary() };
        await using var run = await PinnedRun.Start(settings, guests: new([() => new ExampleTool(), () => new AircraftPlugin(AircraftProfileTests.File())], ways, _ => null));

        // The Plugins section shows both, and keeps what the pilot sets.
        async Task<JsonNode> Shown(string id) => (await run.Get("/api/plugins"))["plugins"]!.AsArray().Single(p => p!["id"]!.GetValue<string>() == id)!;
        var (tool, aircraft) = (await Shown("exampletool"), await Shown("example-xtwn"));
        Assert.Equal(("Example Tool", "on", "The loading phase of an invented program."), (Text(tool, "name"), Text(tool, "state"), Text(tool, "benefit")));
        Assert.Equal(("Example XTWN", "on", "aircraft"), (Text(aircraft, "name"), Text(aircraft, "state"), Text(aircraft, "group")));
        await run.Post("/api/plugins/exampletool/settings", new { key = "crew", value = 4, version = (await run.Get("/api/setup"))["version"]!.GetValue<string>() });
        Assert.Equal(4, (await Shown("exampletool"))["settings"]!.AsArray().Single()!["value"]!.GetValue<int>());

        // Its Flows line.
        var line = (await run.Get("/api/setup"))["flows"]![Way]!.AsArray().Single(l => Text(l!, "id") == "exampletool")!;
        Assert.Equal(("Example Tool", "Starts with the sim; wayPoint follows boarding", "found"), (Text(line, "name"), Text(line, "does"), Text(line, "state")));

        // A flight with that aircraft and that program: what each says is on the page.
        foreach (var id in Support.Programs.All.Append("exampletool")) run.Programs.Runs(id, true);
        HashSet<string> phases = [], flaps = [];
        await PinnedFlightTests.Fly(run, Way, Support.Example(), type: "XTWN", until: 400, each: async second =>
        {
            if (second == 5)
            {
                run.Outside.Made = true;
                await run.Post($"/api/flights/{run.FlightId}/plan/read", new { reason = "made" });
            }
            if (second is not (>= 5 and < 60 or > 300)) return;
            var state = await run.State();
            if (state["flight"]?["loading"]?["any2Gsx"]?["phase"]?.GetValue<string>() is { } phase) phases.Add(phase);
            if (state["values"]?["flapName"]?["value"]?.GetValue<string>() is { } flap) flaps.Add(flap);
        });
        Assert.Contains("loading crates", phases);
        Assert.NotEmpty(flaps);
        Assert.Subset(new HashSet<string> { "0", "1", "2", "FULL" }, flaps);
        Assert.DoesNotContain(run.Log, l => l.Contains("is not used") || l.Contains("stopped answering"));
    }

    private static string? Text(JsonNode node, string key) => node[key]?.GetValue<string>();
}
