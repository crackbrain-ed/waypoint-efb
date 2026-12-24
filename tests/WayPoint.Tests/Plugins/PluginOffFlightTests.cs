using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// The example flight with a plugin switched off, before it or in it, while wayPoint does all it can by itself. What is off is asked
/// nothing, started never and pressed nowhere; its steps are the pilot's; and the switch itself does nothing to anyone.
/// </summary>
public sealed class PluginOffFlightTests
{
    private static readonly string[] Apps = ["gsx", "any2gsx", "activeSky", "vpilot", "pegasus"];
    private static readonly string[] All = ["vamsys", "simbrief", "vatsim", "fr24", "adsblol", "forecast", "charts", .. Apps];
    public static TheoryData<string> Every => [.. All];

    private static SetupSettings ByItself => PinnedRun.Everything with
    {
        HandleTracker = true, SubmitReport = true, FileForMe = true, ConnectForMe = true, BookForMe = true, MakePlan = true,
    };

    private static SetupSettings Without(string id) => Apps.Contains(id)
        ? ByItself with { Tools = ByItself.Tools.ToDictionary(t => t.Key, t => t.Key != id) } : ByItself with { PluginsOff = [id] };

    /// <summary>The steps that would be done with this plugin.</summary>
    private static string[] Steps(string id) => id switch
    {
        "vamsys" => ["makePlan", "refreshPegasus", "startPegasus", "completePegasus"], "pegasus" => ["refreshPegasus", "startPegasus", "completePegasus"],
        "simbrief" => ["makePlan"], "vatsim" => ["submitFiling", "connect", "disconnect"], "vpilot" => ["connect", "disconnect"], _ => [],
    };

    /// <summary>What would be asked of a program or a page for this plugin.</summary>
    private static string[] Doing(string id) => id switch
    {
        "vamsys" or "pegasus" => ["Pegasus:"], "vatsim" => ["myVATSIM:", "vPilot:"], "vpilot" => ["vPilot:"], _ => [],
    };

    private static IReadOnlyList<string> HostsOf(PinnedRun run, string id) => run.Plugins[0].Find(id)!.Manifest!.Sites.SelectMany(s => s.Hosts).Distinct().ToList();

    private static int AskedAt(PinnedRun run, IReadOnlyList<string> hosts) => run.Outside.Sent.Count(s => hosts.Any(h => s.Contains($"//{h}", StringComparison.Ordinal)));

    /// <summary>wayPoint is at work on this step, or about to be. An activity may say that the step is the pilot's.</summary>
    private static bool ByWayPoint(JsonNode ask) => ask["countdown"] is not null || ask["activity"] is { } activity && activity["at"]!.GetValue<string>() != "yours" || ask["window"]?.GetValue<string>() is "working" or "waiting";

    /// <summary>The state is read each second where the steps are, and now and then on the way.</summary>
    private static bool LookedAt(int second) => second is < 90 or > 2820 || second % 60 == 0;

    /// <summary>The flight second by second, whatever is missing for it.</summary>
    private static async Task Fly(PinnedRun run, int until, Func<int, Task>? each = null)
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
                // The pilot's press; refused where the planner is off.
                await run.Refused($"/api/flights/{run.FlightId}/plan/read", new { reason = "made" });
                await run.Until(s => s["flight"]!["planRead"]!["state"]!.GetValue<string>() == "idle"
                    && (s["flight"]!["plan"] is not null || !s["plugins"]!.AsArray().Single(p => p!["id"]!.GetValue<string>() == "simbrief")!["on"]!.GetValue<bool>()), "The plan");
            }
            // Nothing is decided by the second on the way: every sample goes in, and wayPoint's rounds come every fifteenth.
            if (second.Key is > 120 and < 2700 && second.Key % 15 != 0) continue;
            await run.Second(second.Key);
            if (each is not null) await each(second.Key);
        }
    }

    /// <summary>So that the counts of the others mean something: with all on, each of these is asked, started and at work.</summary>
    [Fact]
    public async Task With_all_on_every_service_is_asked_and_every_step_is_wayPoints()
    {
        var hands = new PinnedHands("handled");
        await using var run = await PinnedRun.Start(ByItself, hands: hands);
        HashSet<string> worked = [];
        await Fly(run, 2880, async second =>
        {
            if (!LookedAt(second)) return;
            foreach (var ask in (await run.State())["flight"]?["asks"]?.AsArray() ?? []) if (ByWayPoint(ask!)) worked.Add(ask!["id"]!.GetValue<string>());
        });
        Assert.All(new[] { "simbrief", "vatsim", "adsblol", "forecast" }, id => Assert.True(AskedAt(run, HostsOf(run, id)) > 0, id));
        Assert.All(new[] { "activeSky", "vpilot", "pegasus" }, id => Assert.Contains(id, run.Programs.Started));
        Assert.Superset(new HashSet<string> { "submitFiling", "connect", "refreshPegasus" }, worked);
        Assert.Null((await run.State())["needs"]);
    }

    /// <summary>Risks 4 and 10.</summary>
    [Theory]
    [MemberData(nameof(Every))]
    public async Task Off_before_the_flight_it_is_asked_nothing_and_its_steps_are_the_pilots(string id)
    {
        var hands = new PinnedHands("handled");
        await using var run = await PinnedRun.Start(Without(id), hands: hands);
        var hosts = HostsOf(run, id);
        List<string> asked = [];
        await Fly(run, 2880, async second =>
        {
            asked.AddRange(hands.Asked());
            if (!LookedAt(second)) return;
            var state = await run.State();
            // A client that was not ticked is not started; whether wayPoint connects it is a switch of its own.
            if (id != "vpilot")
                foreach (var ask in (state["flight"]?["asks"]?.AsArray() ?? []).Where(a => Steps(id).Contains(a!["id"]!.GetValue<string>())))
                    Assert.False(ByWayPoint(ask!), $"{second}: {ask!.ToJsonString()}");
            Assert.False(state["plugins"]!.AsArray().Single(p => p!["id"]!.GetValue<string>() == id)!["on"]!.GetValue<bool>());
        });
        Assert.Equal(0, AskedAt(run, hosts));
        Assert.DoesNotContain(id, run.Programs.Started);
        if (id != "vpilot") Assert.DoesNotContain(asked, a => Doing(id).Any(d => a.StartsWith(d, StringComparison.Ordinal)));
        if (id == "vamsys") Assert.DoesNotContain("pegasus", run.Programs.Started);
        if (id == "vatsim") Assert.DoesNotContain("vpilot", run.Programs.Started);
        if (id == "charts") Assert.DoesNotContain("navigraph", (await run.State()).ToJsonString(), StringComparison.OrdinalIgnoreCase);
        // The flight goes on without it, and can be ended.
        Assert.NotNull((await run.State())["flight"]);
    }

    /// <summary>Risks 3 and 9: in the countdowns of the client and the tracker, and with the filing sent and not answered yet.</summary>
    [Theory]
    [MemberData(nameof(Moments))]
    public async Task Switched_off_in_the_flight_nothing_is_done_to_anyone_and_on_again_no_step_comes_back(string id, int at, int until)
    {
        var hands = new PinnedHands("handled");
        await using var run = await PinnedRun.Start(ByItself with { BookForMe = false, MakePlan = false }, hands: hands);
        foreach (var tool in Support.Programs.All) run.Programs.Runs(tool, true);
        List<string> after = [];
        await Fly(run, until, async second =>
        {
            if (second < at)
            {
                hands.Asked();
                return;
            }
            if (second > at)
            {
                after.AddRange(hands.Asked());
                return;
            }
            hands.Asked();
            var before = await run.State();
            if (at == Counting) Assert.Superset(new HashSet<string> { "connect", "refreshPegasus" }, before["flight"]!["asks"]!.AsArray().Where(a => ByWayPoint(a!)).Select(a => a!["id"]!.GetValue<string>()).ToHashSet());
            var (closed, requests, clicks) = (run.Programs.Closed.Count, run.Outside.Asked.Count, hands.Pages.Windows.Sum(w => w.Clicks));
            await Switch(run, id, false);
            var off = await run.State();
            foreach (var ask in off["flight"]!["asks"]!.AsArray().Where(a => Steps(id).Contains(a!["id"]!.GetValue<string>()) && a["id"]!.GetValue<string>() != "submitFiling"))
                Assert.False(ByWayPoint(ask!), ask!.ToJsonString());
            await Switch(run, id, true);
            // By the switch alone, before any second passes: nobody was asked, pressed, disconnected or closed.
            Assert.Empty(hands.Asked());
            Assert.Equal((closed, requests, clicks), (run.Programs.Closed.Count, run.Outside.Asked.Count, hands.Pages.Windows.Sum(w => w.Clicks)));
            Assert.Equal(before["flight"]!["status"]!.GetValue<string>(), (await run.State())["flight"]!["status"]!.GetValue<string>());
        });
        Assert.DoesNotContain(after, a => Doing(id).Any(d => a.StartsWith(d, StringComparison.Ordinal)));
        Assert.True(hands.Pages.Windows.Sum(w => w.Clicks) <= 1);
        Assert.Empty(run.Programs.Closed);
    }

    private const int Counting = 20, Filing = 7;

    public static TheoryData<string, int, int> Moments
    {
        get
        {
            TheoryData<string, int, int> all = [];
            // The whole flight for those that have a step at its end.
            foreach (var id in All) all.Add(id, Counting, Doing(id).Length > 0 ? 2900 : 60);
            foreach (var id in All) all.Add(id, Filing, 60);
            return all;
        }
    }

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
