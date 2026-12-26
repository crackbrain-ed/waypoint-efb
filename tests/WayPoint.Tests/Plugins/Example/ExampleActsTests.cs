using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using WayPoint.Core.Network;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// The invented network with a filing page of its own, which wayPoint works, and with vPilot named as its client. vPilot names VATSIM
/// alone, so the two are no pair. What it is handed is kept.
/// </summary>
internal sealed class FilingNet : ExampleNet, IPlugin, IFlyingNetwork, IFilingPage, IFilesPlans
{
    public const string Pages = "file.example-net.example", Switch = "examplenetFile";
    /// <summary>What its form calls its boxes, and what of a plan stands in each.</summary>
    public static readonly ImmutableDictionary<string, string> Boxes = new Dictionary<string, string>
    {
        ["Flight"] = "callsign", ["Kind"] = "type", ["Out of"] = "departure", ["Into"] = "destination", ["Or else"] = "alternate", ["Height"] = "level", ["Leaves"] = "offBlock", ["Way"] = "route",
    }.ToImmutableDictionary();

    public ConcurrentQueue<string> Handed { get; } = new();

    PluginManifest IPlugin.Manifest { get; } = Declared(new ExampleNet().Manifest);
    FlyingNetworkFacts IFlyingNetwork.Facts { get; } = new() { Names = ["Example Net"], Filing = DoneBy.Page, FilingLinkKey = "examplenet", Clients = ["vpilot"] };

    private static PluginManifest Declared(PluginManifest net) => net with
    {
        Capabilities = net.Capabilities.AddRange([Capability.PageWindow, Capability.File]),
        Sites = net.Sites.Add(new("ExampleForm", "Example Net", TimeSpan.FromSeconds(1), 70, 1000, "opened Example Net", "open it") { Use = SiteUse.Pages, Hosts = [Pages] }),
        Filing = new(Pages, "/file", "raw") { Script = "look", Button = "File" },
        // Its switch has a name of its own: VATSIM holds the one from before there were plugins.
        Settings = net.Settings.Add(new("fileForMe", SettingKind.Info, "File") { Saved = Switch, Use = SettingUse.File, Link = "flows" }),
    };

    /// <summary>Its page says a sheet of boxes, or that there is none yet. It has no sign-in, no robot check and no error marks to tell of.</summary>
    Answer<FilingLook> IFilingPage.Read(string json)
    {
        using var said = JsonDocument.Parse(json);
        if (!said.RootElement.TryGetProperty("sheet", out var sheet) || !said.RootElement.TryGetProperty("send", out var send)) return Answer.CantTell<FilingLook>("no sheet");
        var fields = Boxes.ToImmutableDictionary(b => b.Value, b => sheet.TryGetProperty(b.Key, out var value) ? value.GetString() : null);
        return Answer.Of(new FilingLook(true, false, false, 1, 0, 1, send.GetBoolean() ? 1 : 0, fields));
    }

    async Task<Answer<ActState>> IFilesPlans.FileAsync(FilingHandOver plan, IOpenForm form, CancellationToken ct)
    {
        Handed.Enqueue(plan.ToString());
        return (await form.PressAsync(ct)).Is(out _) ? Answer.Of(ActState.Done) : Answer.CantTell<ActState>("not pressed");
    }

    Task<Answer<NetworkLook>> IFlyingNetwork.LookAsync(string? memberId, DateTimeOffset now, CancellationToken ct)
    {
        Handed.Enqueue($"look {memberId}");
        return LookAsync(memberId, now, ct);
    }

    Task<Answer<ImmutableList<FiledPlan>>> IFlyingNetwork.FiledAsync(string memberId, CancellationToken ct)
    {
        Handed.Enqueue($"filed {memberId}");
        return FiledAsync(memberId, ct);
    }
}

/// <summary>K24b, risks 2 and 5: what wayPoint does and hands over on a flight whose own network can file.</summary>
public sealed class ExampleActsTests
{
    private const string Number = "77889977";

    /// <summary>A flight on Example Net with the plan's filing link, up to where wayPoint connects a client, and who was asked for what.</summary>
    private sealed class Flown : IAsyncDisposable
    {
        public PinnedRun Run = null!;
        public readonly PinnedHands Hands = new("handled");
        public readonly FilingNet Net = new();
        public readonly ConcurrentQueue<string> Asked = new();
        public readonly HashSet<string> Asks = [];
        public ValueTask DisposeAsync() => Run.DisposeAsync();

        public long Calls(string plugin, string contract) => Run.Plugins.Sum(r => r.Find(plugin)?.Counts.GetValueOrDefault(contract)?.Calls ?? 0);
        public ScriptedWindow[] Windows => [.. Hands.Pages.Windows, .. Run.Pages.Windows];
    }

    private static string Link(string at) => at + "?raw=" + Uri.EscapeDataString(
        $"(FPL-WPT101-IS\n-XTWN/M-S/S\n-XEXA{Support.Example().StartUtc.AddMinutes(5):HHmm}\n-N0420F250 XAAAB DCT XAAAC\n-XEXB0035 XEXC\n-0)");

    private static async Task<Flown> Fly(string link, string airline, Func<Flown, Task>? started = null, int until = 300)
    {
        var flown = new Flown();
        var made = false;
        bool Pressed() => flown.Hands.Pages.Windows.Any(w => { lock (w.Commands) return w.Commands.Contains("press!"); });
        // The form shows what its link holds, and says of a press that it was made.
        flown.Hands.Pages.Says = at => at.Host != FilingNet.Pages ? null : new
        {
            send = true, pressed = true,
            sheet = new Dictionary<string, string>
            {
                ["Flight"] = "WPT101", ["Kind"] = "XTWN", ["Out of"] = "XEXA", ["Into"] = "XEXB", ["Or else"] = "XEXC", ["Height"] = "F250",
                ["Leaves"] = Support.Example().StartUtc.AddMinutes(5).ToString("HHmm", CultureInfo.InvariantCulture), ["Way"] = "XAAAB DCT XAAAC",
            },
        };
        string? Answers(HttpRequestMessage request)
        {
            flown.Asked.Enqueue($"{request.RequestUri} {string.Join(' ', request.Headers.SelectMany(h => h.Value))} {request.Content?.ReadAsStringAsync().Result}");
            var now = flown.Run.Now;
            return (request.RequestUri!.Host, request.RequestUri.AbsolutePath) switch
            {
                (ExamplePlanner.Host, _) => !made ? "" : ExamplePlanner.Line("P1", now, off: Support.Example().StartUtc.AddMinutes(5),
                    more: ["callsign=WPT101", "route=XAAAB DCT XAAAC", "level=25000", "alternate=XEXC", $"link={link}"]),
                (ExampleNet.Host, "/online") => $"made|{now:O}",
                (ExampleNet.Host, _) => Pressed() ? $"plan|WPT101|XEXA>XEXB>XEXC>FL250>XTWN>XAAAB DCT XAAAC|{now:O}" : "",
                _ => null,
            };
        }

        var shipped = Registries.Ways;
        var ways = new ScenarioTable([new(ExampleRun.Way, new() { Airline = airline, Planner = "exampleplanner", Network = "examplenet", Client = "vpilot" }, Lasting: true),
            .. shipped.Ids.Select(id => new Scenario(id, shipped.Of(id), Lasting: true))]) { RealFlights = shipped.RealFlights };
        var net = new ExampleNet().Manifest;
        var settings = (PinnedRun.Everything with { Scenarios = [.. ways.Ids] }).Of(net).With(net.Settings[0], ExampleRun.Member)!;
        settings = settings with
        {
            FileForMe = true, ConnectForMe = true, BookForMe = true, MakePlan = true, HandleTracker = true, SubmitReport = true,
            OfPlugins = (settings.OfPlugins ?? new Dictionary<string, JsonElement>()).Append(new(FilingNet.Switch, JsonSerializer.SerializeToElement(true))).ToDictionary(),
        };
        flown.Run = await PinnedRun.Start(settings, hands: flown.Hands, guests: new([() => new ExampleAir(), () => new ExamplePlanner(), () => flown.Net], ways, Answers));
        foreach (var tool in Support.Programs.All) flown.Run.Programs.Runs(tool, true);
        await PinnedFlightTests.Fly(flown.Run, ExampleRun.Way, Support.Example(), pilot: false, until: until, started: started is null ? null : () => started(flown), each: async second =>
        {
            if (second == 10)
            {
                made = true;
                await flown.Run.Post($"/api/flights/{flown.Run.FlightId}/plan/read", new { reason = "made" });
                await flown.Run.Until(s => s["flight"]!["plan"] is not null, "the plan");
            }
            if ((await flown.Run.State())["flight"] is { } flight)
                flown.Asks.UnionWith(flight["asks"]!.AsArray().Where(a => a!["state"]!.GetValue<string>() == "current").Select(a => $"{a!["id"]}: {a["title"]} / {a["line"]}"));
        });
        return flown;
    }

    // ---- Risk 2, X33 ----

    /// <summary>All switches are on and both VATSIM and vPilot stand ready: the filing goes to the flight's own network, and the client of another is not asked.</summary>
    [Fact]
    public async Task Filing_goes_to_the_flight_s_own_network_and_the_client_of_another_is_never_asked()
    {
        await using var flown = await Fly(Link($"https://{FilingNet.Pages}/file"), "exampleair");
        // It files, once, and the filing is seen: nothing but the missing pair is between the flight and a connect.
        Assert.Equal(1, flown.Calls("examplenet", nameof(IFilesPlans)));
        var filing = (await flown.Run.State())["flight"]!["checks"]!.AsArray().Single(c => (string?)c!["id"] == "filing")!;
        Assert.True((string?)filing["state"] == "matches", filing.ToJsonString());

        Assert.Equal(0, flown.Calls("vatsim", nameof(IFilesPlans)));
        Assert.Equal(0, flown.Calls("vpilot", nameof(IConnects)));
        Assert.Empty(flown.Hands.VPilot.Sent);
        Assert.Equal([FilingNet.Pages], flown.Windows.Select(w => w.Request.Start.Host));
        Assert.DoesNotContain(flown.Asked, a => new Uri(a.Split(' ')[0]).Host.EndsWith("vatsim.net"));
        // The connect is the pilot's, in the client their flight names.
        Assert.Contains(flown.Asks, a => a.StartsWith("connect: Connect to Example Net in vPilot / "));
    }

    // ---- Risk 5, X37 ----

    /// <summary>A link that does not lead to the network's own page files nothing and opens nothing: the pilot is asked.</summary>
    [Theory]
    [InlineData("https://my.vatsim.net/pilots/flightplan")]
    [InlineData("https://file.elsewhere.example/file")]
    [InlineData($"http://{FilingNet.Pages}/file")]
    public async Task A_filing_link_that_leads_elsewhere_gives_the_ask(string at)
    {
        await using var flown = await Fly(Link(at), "exampleair", until: 90);
        Assert.Empty(flown.Windows);
        Assert.Empty(flown.Run.Plugins.SelectMany(r => r.All).SelectMany(p => p.Counts).Where(c => c.Key == nameof(IFilesPlans) && c.Value.Calls > 0));
        Assert.Contains(flown.Asks, a => a.StartsWith("submitFiling: Submit the flight plan / wayPoint did not file: the plan has no filing text it can read."));
        Assert.DoesNotContain(new Uri(at).Host, JsonSerializer.Serialize(await flown.Run.State()));
    }

    /// <summary>A flight booked at the program's own airline, planned and flown on the invented two, which keep all they are handed.</summary>
    [Fact]
    public async Task What_the_airline_has_of_the_booking_reaches_neither_the_planner_nor_the_network()
    {
        await using var flown = await Fly(Link($"https://{FilingNet.Pages}/file"), "vamsys", started: async f => Assert.True(await f.Run.Booked(Number)));
        Assert.Equal(Number, (await flown.Run.Stored())!.State.Booking!.Number);
        // The network was handed the flight and the pilot's own id there, and no more.
        Assert.Equal(1, flown.Calls("examplenet", nameof(IFilesPlans)));
        Assert.Equal(["FilingHandOver", $"filed {ExampleRun.Member}", $"look {ExampleRun.Member}"], flown.Net.Handed.Select(h => h.Split(" {")[0]).Distinct().Order(StringComparer.Ordinal));
        Assert.NotEmpty(flown.Asked.Where(a => a.Contains(ExamplePlanner.Host)));
        await NowhereElse(flown.Run, [.. flown.Asked, .. flown.Net.Handed], flown.Windows);
        foreach (var own in new[] { PinnedRun.Site, PinnedWeb.Member, PinnedRun.Pilot }) Assert.All(flown.Net.Handed.Concat(flown.Asked.Where(a => a.Contains("example-"))), h => Assert.DoesNotContain(own, h));
    }

    /// <summary>The same on the program's own three, with the invented ones beside them and wayPoint filing and connecting.</summary>
    [Fact]
    public async Task The_booking_s_number_reaches_none_of_the_program_s_own_services_either()
    {
        ConcurrentQueue<string> asked = new();
        var hands = new PinnedHands("handled");
        var shipped = Registries.Ways;
        var ways = new ScenarioTable([.. shipped.Ids.Select(id => new Scenario(id, shipped.Of(id), Lasting: true)),
            new(ExampleRun.Way, new() { Airline = "exampleair", Planner = "exampleplanner", Network = "examplenet" })]) { RealFlights = shipped.RealFlights };
        var net = new ExampleNet().Manifest;
        var settings = (PinnedRun.Everything with { FileForMe = true, ConnectForMe = true, BookForMe = true, MakePlan = true, HandleTracker = true, SubmitReport = true })
            .Of(net).With(net.Settings[0], ExampleRun.Member)!;
        await using var run = await PinnedRun.Start(settings, hands: hands, guests: new([() => new ExampleAir(), () => new ExamplePlanner(), () => new ExampleNet()], ways, request =>
        {
            asked.Enqueue($"{request.RequestUri} {string.Join(' ', request.Headers.SelectMany(h => h.Value))} {request.Content?.ReadAsStringAsync().Result}");
            return null;
        }));
        foreach (var tool in Support.Programs.All) run.Programs.Runs(tool, true);
        await PinnedFlightTests.Fly(run, Tools.VamsysVatsim, Support.Example(), until: 300, started: async () => Assert.True(await run.Booked(Number)));
        Assert.Equal(Number, (await run.Stored())!.State.Booking!.Number);
        // It went all the way: planned, filed and connected.
        Assert.Contains(asked, a => a.Contains("www.simbrief.com"));
        Assert.Equal(1, hands.Pages.Windows.Sum(w => w.Clicks));
        Assert.True(Assert.Single(hands.VPilot.Sent).Connect);
        await NowhereElse(run, asked.Concat(hands.VPilot.Sent.Select(s => s.ToString())), [.. hands.Pages.Windows, .. run.Pages.Windows]);
    }

    /// <summary>The number is in no call, address, press, hand-over, log line or answer.</summary>
    private static async Task NowhereElse(PinnedRun run, IEnumerable<string> handed, IEnumerable<ScriptedWindow> windows)
    {
        var said = handed.Concat(windows.SelectMany(w => w.Pressed.Append(w.Request.Start.AbsoluteUri).Append(w.Address.AbsoluteUri))).Concat(run.Log)
            .Append((await run.State()).ToJsonString()).ToList();
        Assert.All(said, s => Assert.DoesNotContain(Number, s));
    }
}
