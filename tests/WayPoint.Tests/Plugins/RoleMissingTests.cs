using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// K24, risks 3 and 4: the full flight with one role whose plugin is not here, was refused, or fails whatever it is asked, and the shipped
/// one of that role beside it with every switch on. The flight says what is missing and asks the pilot for it; the other never steps in.
/// </summary>
public sealed class RoleMissingTests
{
    private const string Way = "exampleFlight", Gone = "gone", Name = "Gone Example";

    private static FlightPlugins Without(string role)
    {
        var all = Registries.Ways.Of(WayPoint.Plugins.Scenarios.VamsysVatsim);
        return role switch
        {
            "airline" => all with { Airline = Gone }, "planner" => all with { Planner = Gone }, "network" => all with { Network = Gone },
            "client" => all with { Client = Gone }, "tracker" => all with { Tracker = Gone }, _ => throw new ArgumentOutOfRangeException(nameof(role)),
        };
    }

    /// <param name="asked">The pilot's ask, with {0} for what the role is called.</param>
    /// <param name="called">What the role is called when nothing is known of its plugin.</param>
    /// <param name="never">What the program would write, or ask outside, were the shipped plugin of the role used.</param>
    [Theory]
    [CombinatorialRoles("airline", "makePlan Book your flight with {0}", "your airline", "vAMSYS window", "Asking the airline")]
    [CombinatorialRoles("planner", "makePlan Book XEXA to XEXB in vAMSYS", "", "www.simbrief.com", "SimBrief read")]
    [CombinatorialRoles("network", "submitFiling Submit the flight plan", "", "vatsim.net", "VATSIM filing")]
    [CombinatorialRoles("client", "connect Connect to VATSIM in {0}", "your client", "Asking the client", "Starting vpilot")]
    [CombinatorialRoles("tracker", "refreshPegasus Refresh {0}, your booking is ready", "your tracker", "Starting pegasus", "Pegasus window")]
    public async Task What_a_role_without_its_plugin_would_do_is_the_pilots_and_no_other_steps_in(string role, string how, string asked, string called, string never, string nor)
    {
        var shipped = Registries.Ways;
        var ways = new ScenarioTable([.. shipped.Ids.Select(id => new Scenario(id, shipped.Of(id), Lasting: true)), new(Way, Without(role))]) { RealFlights = shipped.RealFlights };
        var bad = Manifested(Gone, PluginKind.Network) with { Name = Name };
        Func<IPlugin>[] more = how switch
        {
            "refused" => [() => Whatever.Make(bad with { Version = "" }, _ => throw new InvalidOperationException("example"))],
            "fails" => [() => Whatever.Make(bad, _ => throw new InvalidOperationException("example"))],
            _ => [],
        };
        var settings = PinnedRun.Everything with { Scenarios = [.. ways.Ids], FileForMe = true, ConnectForMe = true, BookForMe = true, MakePlan = true, HandleTracker = true, SubmitReport = true };
        // Ticked while its plugin was still here.
        settings = settings with { Tools = settings.Tools.Append(new(Gone, true)).ToDictionary() };
        await using var run = await PinnedRun.Start(settings, guests: new(more, ways, _ => null));
        foreach (var tool in Support.Programs.All) run.Programs.Runs(tool, true);
        HashSet<string> asks = [];
        // Without its planner the booking is wayPoint's until it stops at a page it doesn't know, and then the pilot's: only after that do they say it is booked.
        var word = role == "planner" ? 100 : 10;
        HashSet<string> said = [];
        await PinnedFlightTests.Fly(run, Way, Support.Example(), pilot: false, until: 130, each: async second =>
        {
            if (second == word)
            {
                run.Outside.Made = true;
                Task Read() => run.Post($"/api/flights/{run.FlightId}/plan/read", new { reason = "made" });
                if (role != "planner") await Read();
                else
                {
                    // No time is told that nobody knows: the page keeps its press.
                    var refused = (await Assert.ThrowsAnyAsync<Exception>(Read)).Message;
                    Assert.Contains("\"code\":\"not-in-use\",\"message\":\"wayPoint did not ask this service: its plugin is not in use.\"", refused);
                    Assert.DoesNotContain("waitSeconds", refused);
                }
            }
            if ((await run.State())["flight"] is not { } flight) return;
            var current = flight["asks"]!.AsArray().Where(a => a!["state"]!.GetValue<string>() == "current").Select(a => a!).ToList();
            (second < word || role != "planner" ? asks : said).UnionWith(current.Select(a => $"{a["id"]} {a["title"]}"));
            // wayPoint pressed nothing, whoever's booking it is.
            if (role == "planner") Assert.DoesNotContain(current, a => a["openPress"] is not null);
        });

        Assert.Contains(string.Format(System.Globalization.CultureInfo.InvariantCulture, asked, how == "missing" || role == "airline" && how == "refused" ? called : Name), asks);
        // Once the pilot said that it is booked nothing asks for a booking again, though the plan can't be read.
        if (role == "planner") Assert.Equal(["makePlan Check your booking in vAMSYS"], said);
        Assert.DoesNotContain(run.Log, l => l.Contains(never) || l.Contains(nor));
        Assert.DoesNotContain(run.Outside.Asked, a => a.Contains(never));

        // The flow says it of that very plugin. One that only fails is said to once it was asked and stopped.
        if (how == "fails") return;
        var line = Assert.Single((await run.Get("/api/setup"))["flows"]![Way]!.AsArray(), l => l!["id"]!.GetValue<string>() == Gone)!;
        Assert.Equal((how == "missing" ? "Its plugin is missing" : $"{Name} is not used: its version is not valid.", "missing", false), (line["does"]!.GetValue<string>(),
            line["state"]!.GetValue<string>(), line["byWayPoint"]!.GetValue<bool>()));
        Assert.Null(line["control"]);
    }

    /// <summary>One role, in each of the ways its plugin can be gone.</summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    private sealed class CombinatorialRolesAttribute(string role, params string[] rest) : Xunit.Sdk.DataAttribute
    {
        public override IEnumerable<object[]> GetData(System.Reflection.MethodInfo test) =>
            new[] { "missing", "refused", "fails" }.Select(how => (object[])[role, how, .. rest]);
    }
}
