using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Plugins;
using WayPoint.Core.Setup;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// K24, the trial of K24b: the example flight on an invented airline, planner and network, with the program's own plugins beside them
/// and nothing changed but the list of plugins and the table of the ways to fly.
/// </summary>
public sealed class InventedFlightTests
{
    private const string Way = "exampleFlight", Member = "AB1234";

    [Fact]
    public async Task The_example_flight_goes_from_Start_to_its_debrief_on_services_the_core_never_heard_of()
    {
        var (made, filed, online) = (false, false, false);
        PinnedRun? flown = null;
        string? Answers(HttpRequestMessage request) => (request.RequestUri!.Host, request.RequestUri.AbsolutePath) switch
        {
            (ExamplePlanner.Host, _) => made ? ExamplePlanner.Line("P1", flown!.Now, off: Support.Example().StartUtc.AddMinutes(5)) : "",
            (ExampleNet.Host, "/online") => $"made|{flown!.Now:O}" + (online ? $"\npilot|{Member}|WPT101|1200|1200|XEXA>XEXB>XEXC>FL250>XTWN>DCT" : ""),
            (ExampleNet.Host, _) => filed ? $"plan|WPT101|XEXA>XEXB>XEXC>FL250>XTWN>DCT|{flown!.Now:O}" : "",
            _ => null,
        };
        // After the program's own: the pilot's accounts without a flight stay theirs, and this flight has its own all the same.
        var shipped = Registries.Ways;
        var ways = new ScenarioTable([.. shipped.Ids.Select(id => new Scenario(id, shipped.Of(id), Lasting: true)),
            new(Way, new() { Airline = "exampleair", Planner = "exampleplanner", Network = "examplenet" })]) { RealFlights = shipped.RealFlights };
        var net = new ExampleNet().Manifest;
        var settings = (PinnedRun.Everything with { Scenarios = [.. ways.Ids] }).Of(net).With(net.Settings[0], Member)!;
        // Every switch of the program's own is on, and none of them is for this flight.
        settings = settings with { FileForMe = true, ConnectForMe = true, BookForMe = true, MakePlan = true, HandleTracker = true, SubmitReport = true };
        await using var run = flown = await PinnedRun.Start(settings, guests: new([() => new ExampleAir(), () => new ExamplePlanner(), () => new ExampleNet()], ways, Answers));
        foreach (var tool in Support.Programs.All) run.Programs.Runs(tool, true);
        List<string> asks = [];
        HashSet<string> lines = [];
        await PinnedFlightTests.Fly(run, Way, Support.Example(), pilot: false, each: async second =>
        {
            // The answer waits until the step that reads it was looked at; without this it may come first.
            var read = new TaskCompletionSource();
            if (second == 10)
            {
                made = true;
                run.Outside.Held = read.Task;
                await run.Post($"/api/flights/{run.FlightId}/plan/read", new { reason = "made" });
            }
            (filed, online) = (second >= 60, second >= 100);
            if ((await run.State())["flight"] is not { } flight) return;
            lines.UnionWith(flight["asks"]!.AsArray().Select(a => a!["line"]?.GetValue<string>() ?? ""));
            foreach (var ask in flight["asks"]!.AsArray().Select(a => $"{a!["id"]} {a["state"]}: {a["title"]}").Where(a => a.Contains(" current: ") && !asks.Contains(a))) asks.Add(ask);
            read.SetResult();
        });

        // What no plugin does is the pilot's, in the words of this flight's services.
        Assert.Equal(["makePlan current: Book your flight with Example Air", "makePlan current: Reading your plan", "submitFiling current: Submit the flight plan",
            "connect current: Connect to Example Net in your client"], asks);
        var state = (await run.State())["flight"]!;
        Assert.Equal(("completed", "Filed on Example Net as WPT101, 10:01Z", "Connected as WPT101"), (state["status"]!.GetValue<string>(),
            Fact("submitFiling"), Fact("connect")));
        Assert.All(state["asks"]!.AsArray(), a => Assert.Equal("seen", a!["state"]!.GetValue<string>()));
        Assert.Equal(["exampleplanner", "msfs2024"], state["flow"]!.AsArray().Select(f => f!.GetValue<string>()));
        // What a missing part would have given.
        Assert.Null(state["loading"]);
        Assert.Equal("cantTell", state["network"]!["arrival"]!["atis"]!["state"]!.GetValue<string>());
        var debrief = await run.Get($"/api/flights/{run.FlightId}/debrief");
        Assert.Equal(Way, debrief["start"]!["scenario"]!.GetValue<string>());

        foreach (var other in new[] { "vamsys", "simbrief", "vatsim", "vpilot", "pegasus", "gsx", "active sky" })
            Assert.All(new[] { state.ToJsonString(), debrief.ToJsonString() }, text => Assert.DoesNotContain(other, text, StringComparison.OrdinalIgnoreCase));
        // Nothing is said of a button on its bookings: this airline has none.
        Assert.Contains("File your plan on Example Net yourself.", lines);
        Assert.DoesNotContain(lines, l => l.Contains("Send to"));
        // A press refused now says so of this flight's network.
        var refused = await Assert.ThrowsAnyAsync<Exception>(() => run.Post($"/api/flights/{run.FlightId}/filing/read"));
        Assert.Contains("only for a flight on Example Net.", refused.Message);
        // Only the services of this flight were asked, and nothing was started, sent or pressed anywhere else.
        Assert.Equal([ExampleNet.Host, ExamplePlanner.Host], run.Outside.Asked.Select(a => a.Split(' ')[^1].Split('/')[0]).Distinct().Order());
        Assert.DoesNotContain(run.Log, l => l.Contains("is not used") || l.Contains("stopped answering"));
        ExampleServicesTests.NothingIsDoneElsewhere(run);

        string Fact(string ask) => state["asks"]!.AsArray().Single(a => a!["id"]!.GetValue<string>() == ask)!["fact"]!.GetValue<string>();
    }
}
