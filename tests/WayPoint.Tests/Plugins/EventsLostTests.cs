using System.Collections.Immutable;
using System.Text.Json.Nodes;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Tests.Plugins;

/// <summary>The flights were read. The pilot picks one while the events are being read, and its aircraft can or can't be read.</summary>
public sealed class EventsLostTests
{
    private sealed class SlowEvents(params string[] without) : IPlugin, IAirline
    {
        private readonly LessAir _air = new(without);
        public int Asked;
        public PluginManifest Manifest => _air.Manifest;
        public AirlineFacts Facts => _air.Facts;
        public void Start(IPluginHost host) => _air.Start(host);
        public Task<Answer<string>> PlaceAsync(CancellationToken ct) => _air.PlaceAsync(ct);
        public Task<Answer<ImmutableList<AirlineFlight>>> FlightsAsync(string from, CancellationToken ct) => _air.FlightsAsync(from, ct);
        public Task<Answer<ImmutableList<AirlineAircraft>>> AircraftAsync(AirlineFlight flight, CancellationToken ct) => _air.AircraftAsync(flight, ct);
        public async Task<Answer<ImmutableList<ServiceEvent>>> EventsAsync(CancellationToken ct)
        {
            // The first is still under way when the aircraft are asked for.
            if (Interlocked.Increment(ref Asked) == 1) await Task.Delay(Timeout.Infinite, ct);
            return await _air.EventsAsync(ct);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_events_are_read_after_the_aircraft_whatever_became_of_these(bool aircraft)
    {
        var air = new SlowEvents(aircraft ? [] : ["AircraftAsync"]);
        var start = Support.Example().StartUtc;
        var shipped = Registries.Ways;
        var ways = new ScenarioTable([new(ExampleRun.Way, new() { Airline = "exampleair", Planner = "exampleplanner", Network = "examplenet" }, Lasting: true),
            .. shipped.Ids.Select(id => new Scenario(id, shipped.Of(id), Lasting: true))]) { RealFlights = shipped.RealFlights };
        await using var run = await PinnedRun.Start(PinnedRun.Everything with { Scenarios = [.. ways.Ids] }, guests: new([() => air, () => new ExamplePlanner(), () => new ExampleNet()], ways,
            r => (r.RequestUri!.Host, r.RequestUri.AbsolutePath) switch
            {
                (ExampleAir.Host, "/place") => "XEXA",
                (ExampleAir.Host, "/flights/XEXA") => $"WPT101|XEXA|XEXB|XTWN|{start.AddMinutes(5):O}",
                (ExampleAir.Host, "/events") => $"7|Invented evening|{start:O}|{start.AddHours(2):O}|XEXA|example net|",
                (ExampleAir.Host, _) => "X-EXMP|Example type|",
                _ => null,
            }) { Keys = m => m.Id == "exampleair" ? SecretKey.Parse(AirlineKeyTests.Token) : null });
        async Task<JsonNode> Ready(string path, Func<JsonNode, bool> there)
        {
            JsonNode said = null!;
            for (var i = 0; i < 300 && !there(said = await run.Get(path)); i++) await Task.Delay(10);
            return said;
        }
        await run.Post("/api/airline/read", new { again = true });
        var lists = await Ready("/api/airline/lists", l => l["flights"]!.AsArray().Count == 1);
        await Ready("/api/events", _ => air.Asked == 1);
        var row = lists["flights"]![0]!;
        await run.Post("/api/airline/aircraft", new { to = "XEXB", flight = (string?)row["callsign"], callsign = (string?)row["callsign"], departs = (string?)row["departs"], version = (string?)(await run.Get("/api/airline/lists"))["version"] });
        var events = await Ready("/api/events", e => e["airline"]!["events"]!.AsArray().Count == 1);
        Assert.True(events["airline"]!["events"]!.AsArray().Count == 1, $"asked {air.Asked}: {events.ToJsonString()} {(await run.Get("/api/airline/lists")).ToJsonString()}");
    }
}
