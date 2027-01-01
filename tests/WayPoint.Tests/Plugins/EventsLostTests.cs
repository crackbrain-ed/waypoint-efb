using System.Collections.Immutable;
using System.Text.Json.Nodes;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Tests.Plugins;

/// <summary>An airline that is asked by calls. The flights were read, and the pilot presses on while the events are being read.</summary>
public sealed class EventsLostTests
{
    private sealed class HeldEvents(params string[] without) : IPlugin, IAirline
    {
        private readonly LessAir _air = new(without);
        public int Asked, Flights;
        /// <summary>The first answer of the events waits for it.</summary>
        public readonly TaskCompletionSource Held = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public PluginManifest Manifest => _air.Manifest;
        public AirlineFacts Facts => _air.Facts;
        public void Start(IPluginHost host) => _air.Start(host);
        public Task<Answer<string>> PlaceAsync(CancellationToken ct) => _air.PlaceAsync(ct);
        public Task<Answer<ImmutableList<AirlineFlight>>> FlightsAsync(string from, CancellationToken ct)
        {
            Interlocked.Increment(ref Flights);
            return _air.FlightsAsync(from, ct);
        }
        public Task<Answer<ImmutableList<AirlineAircraft>>> AircraftAsync(AirlineFlight flight, CancellationToken ct) => _air.AircraftAsync(flight, ct);
        public async Task<Answer<ImmutableList<ServiceEvent>>> EventsAsync(CancellationToken ct)
        {
            if (Interlocked.Increment(ref Asked) == 1) await Held.Task.WaitAsync(ct);
            return await _air.EventsAsync(ct);
        }
    }

    [Theory]
    [InlineData("aircraft", "ready")]
    [InlineData("aircraft", "unreadable")]
    [InlineData("flights", "ready")]
    public async Task The_events_under_way_are_asked_once_and_their_answer_is_shown(string press, string ends)
    {
        var air = new HeldEvents(ends == "ready" ? [] : ["AircraftAsync"]);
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
            var until = DateTime.UtcNow + Support.Hung;
            JsonNode said;
            while (!there(said = await run.Get(path)))
            {
                Assert.True(DateTime.UtcNow < until, $"{path}, the events asked {air.Asked} times: {said.ToJsonString()}");
                await Task.Delay(10);
            }
            return said;
        }
        await run.Post("/api/airline/read", new { again = true });
        await Ready("/api/events", e => air.Asked == 1 && (string?)e["airline"]!["at"] == "reading");
        var lists = await Ready("/api/airline/lists", l => (string?)l["at"] == "ready" && l["flights"]!.AsArray().Count == 1);
        // The calls' gap is over.
        run.Clock.Advance(TimeSpan.FromSeconds(3));
        if (press == "flights")
        {
            await run.Post("/api/airline/read", new { again = true });
            await Ready("/api/airline/lists", l => air.Flights == 2 && (string?)l["at"] == "ready");
        }
        else
        {
            var row = lists["flights"]![0]!;
            await run.Post("/api/airline/aircraft", new { to = "XEXB", flight = (string?)row["callsign"], callsign = (string?)row["callsign"], departs = (string?)row["departs"], version = (string?)lists["version"] });
            await Ready("/api/airline/lists", l => (string?)l["fleet"]?["at"] == ends);
        }
        air.Held.SetResult();
        var events = await Ready("/api/events", e => (string?)e["airline"]!["at"] is not ("reading" or "none"));
        Assert.Equal(("ready", 1, 1), ((string?)events["airline"]!["at"], events["airline"]!["events"]!.AsArray().Count, air.Asked));
    }
}
