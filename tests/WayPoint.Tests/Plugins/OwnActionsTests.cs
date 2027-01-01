using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json.Nodes;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>K24, risks 2 and 4: what a plugin does for the pilot is asked for by a flight of its own, and switched on its own line alone.</summary>
public sealed class OwnActionsTests
{
    /// <summary>All but the one that is no switch.</summary>
    private static readonly SettingUse[] Uses = [.. Enum.GetValues<SettingUse>().Where(u => u != SettingUse.DisconnectAfter)];

    /// <summary>Fills every role, has a switch for everything a plugin can do, and answers nothing.</summary>
    private static IPlugin Filler(string id, ConcurrentQueue<string> asked, ConcurrentQueue<string> done) => Whatever.Make(
        Manifested(id, PluginKind.Network, [Capability.OutsideHttp, .. Capability.Actions]) with
        {
            Sites = [new($"{id}Site", $"Example {id}", TimeSpan.FromSeconds(1), 1000, 9000, "read it", "read") { Hosts = [$"{id}.example"] }],
            Settings = [.. Uses.Select(u => new PluginSetting($"{u}".ToLowerInvariant(), SettingKind.Switch, $"Example {u}") { Saved = $"{id}{u}", Use = u })],
        },
        m =>
        {
            (m.DeclaringType!.IsAssignableTo(typeof(IAct)) ? done : asked).Enqueue($"{id} {m.Name}");
            var (type, later) = m.ReturnType is { IsGenericType: true } t && t.GetGenericTypeDefinition() == typeof(Task<>) ? (t.GetGenericArguments()[0], true) : (m.ReturnType, false);
            if (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(Answer<>)) throw new NotSupportedException(m.Name);
            var none = typeof(Answer).GetMethod(nameof(Answer.NotGiven))!.MakeGenericMethod(type.GetGenericArguments()).Invoke(null, null);
            return later ? typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(type).Invoke(null, [none]) : none;
        });

    /// <summary>Two that fill every role, all switches on, the sim runs and the aircraft flies: with nothing started, neither does anything.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Without_a_flight_no_action_of_any_plugin_is_called(bool first)
    {
        var (asked, done) = (new ConcurrentQueue<string>(), new ConcurrentQueue<string>());
        string[] two = ["one", "two"];
        var own = two.Select(id => new Scenario(id, new() { Airline = id, Planner = id, Network = id, Client = id, Tracker = id })).ToList();
        var shipped = Registries.Ways.Ids.Select(id => new Scenario(id, Registries.Ways.Of(id), Lasting: true)).ToList();
        // Whoever stands first is the pilot's while no flight says it.
        var ways = new ScenarioTable(first ? [.. own, .. shipped] : [.. shipped, .. own]) { RealFlights = Registries.Ways.RealFlights };
        var settings = PinnedRun.Everything with { Scenarios = [.. ways.Ids], FileForMe = true, ConnectForMe = true, BookForMe = true, MakePlan = true, HandleTracker = true, SubmitReport = true };
        foreach (var plugin in two.Select(id => Filler(id, asked, done)))
            foreach (var setting in plugin.Manifest.Settings) settings = settings.Of(plugin.Manifest).With(setting, true)!;
        Assert.All(two, id => Assert.All(Uses, u => Assert.True(settings.Of(Filler(id, asked, done).Manifest).On(u))));

        await using var run = await PinnedRun.Start(settings, guests: new([.. two.Select(id => (Func<IPlugin>)(() => Filler(id, asked, done)))], ways, _ => null));
        Assert.DoesNotContain(run.Log, l => l.Contains("is not used"));
        foreach (var tool in Support.Programs.All) run.Programs.Runs(tool, true);
        var fixture = Support.Example();
        foreach (var second in fixture.Signals().Where(s => s.At <= fixture.StartUtc.AddSeconds(130)).GroupBy(s => (int)Math.Ceiling((s.At - fixture.StartUtc).TotalSeconds)))
        {
            await run.Feed(second, fixture.StartUtc.AddSeconds(second.Key));
            await run.Second(second.Key);
        }
        // A flight that begins by itself is of no way to fly.
        var free = (await run.State())["flight"]!;
        Assert.Null(free["start"]);
        // The presses of a flight with a plan, on this very flight.
        var its = $"/api/flights/{free["id"]!.GetValue<string>()}";
        List<string> refused = [];
        foreach (var press in new[] { "filing/open", "booking/retry", "plan/open", "plan/read" })
            refused.Add($"{press} {await run.Refused($"{its}/{press}", new { reason = "made" })}");
        Assert.Equal(["filing/open (404, no-ask)", "booking/retry (404, no-ask)", "plan/open (409, not-plan-flight)", "plan/read (409, not-plan-flight)"], refused);
        await run.Second(131);
        await run.Post($"{its}/end-now");

        Assert.Empty(done);
        Assert.Empty(asked);
        Assert.DoesNotContain(run.Log, l => l.Contains("window opened") || l.Contains("VATSIM filing") || l.Contains("Starting "));

        // They were there to be called: a flight of the first one asks it, and never the other.
        var flight = await run.Post("/api/flights", new { scenario = "one", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", callsign = "WPT101", departureTime = "11:00" });
        await run.Post($"/api/flights/{flight["flight"]!["id"]!.GetValue<string>()}/plan/read", new { reason = "made" });
        await run.Until(_ => asked.Concat(done).Any(a => a.StartsWith("one ")), "The flight's own plugin");
        await run.Pass(35);
        Assert.DoesNotContain(asked.Concat(done), a => a.StartsWith("two "));
    }

    /// <summary>X5: the press of each line reaches the switch of the line's own plugin and no other.</summary>
    [Fact]
    public async Task Each_lines_press_changes_its_own_plugins_switch_alone()
    {
        var everything = PinnedRun.Everything with { FileForMe = true, ConnectForMe = true, BookForMe = true, MakePlan = true, HandleTracker = true, SubmitReport = true };
        await using var run = await PinnedRun.Start(everything);
        var plugins = Support.BuiltIns();
        foreach (var (line, setting, step, values) in new[]
        {
            ("vamsys", "bookForMe", "airline/window", "bookForMe"), ("simbrief", "makePlan", "simbrief/make", "makePlan"), ("vatsim", "fileForMe", "vatsim/window", "fileForMe"),
            ("vpilot", "connectForMe", "vpilot/connect", "connectForMe"), ("pegasus", "handle", "pegasus", "handlePegasus"), ("pegasus", "submit", "pegasus/submit", "submitReport"),
        })
        {
            var manifest = plugins.Find(line)!.Manifest!;
            var own = manifest.Settings.Single(s => s.Key == setting);
            Assert.Equal(values, own.Saved);
            // The page's press is the route this very plugin declares for that switch.
            Assert.Equal($"/api/setup/{step}", manifest.Routes.Single(r => r.Key == own.SavedBy).Path);
            var before = Saved();
            Assert.True(before[values]!.GetValue<bool>(), values);
            await run.Setup(step, new { on = false });
            var after = Saved();
            Assert.Equal([values], before.Where(p => !JsonNode.DeepEquals(p.Value, after[p.Key])).Select(p => p.Key));
            await run.Setup(step, new { on = true });
            Assert.True(JsonNode.DeepEquals(before, Saved()), step);
        }

        JsonObject Saved() => JsonNode.Parse(File.ReadAllText(Path.Combine(run.DataFolder, "settings.json")))!.AsObject();
    }
}
