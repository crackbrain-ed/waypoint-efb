using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Plugins;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// K26: what today's page asks for beside the catalogue. tests/fixtures/page/catalogue-page.json holds it whole: the page's own tests
/// read that file.
/// </summary>
public sealed class CataloguePageTests
{
    private const string Path = "/api/plugins", Asked = Path + "?with=page";

    private static CataloguePage Shipped { get; } = CataloguePage.Of(Support.BuiltIns());

    private static string[] ToolsOf(string scenario) => [.. Shipped.Scenarios.Single(s => s.Id == scenario).Tools];

    [Fact]
    public void The_page_s_tests_read_what_the_core_says()
    {
        var file = System.IO.Path.Combine(PluginScanTests.Root(), "tests", "fixtures", "page", "catalogue-page.json");
        var now = JsonSerializer.Serialize(Shipped, new JsonSerializerOptions(Snapshot.Json) { WriteIndented = true }).ReplaceLineEndings("\n") + "\n";
        var received = System.IO.Path.Combine(AppContext.BaseDirectory, "catalogue-page.received.json");
        if (!File.Exists(file) || File.ReadAllText(file).ReplaceLineEndings("\n") != now)
        {
            File.WriteAllText(received, now);
            Assert.Fail($"The core says something else: compare the fixture with {received}.");
        }
    }

    /// <summary>The lists as 1.0.12's page had them.</summary>
    [Fact]
    public void Each_way_to_fly_shows_the_tools_it_always_did()
    {
        Assert.Equal(["vamsys", "simbrief", "myVatsim", "activeSky", "msfs2024", "any2gsx", "vpilot", "pegasus"], ToolsOf("vamsysVatsim"));
        Assert.Equal(["vamsys", "simbrief", "activeSky", "msfs2024", "any2gsx", "pegasus"], ToolsOf("vamsysOffline"));
        Assert.Equal(["simbrief", "myVatsim", "activeSky", "msfs2024", "any2gsx", "vpilot"], ToolsOf("simbriefVatsim"));
        Assert.Equal(["simbrief", "activeSky", "msfs2024", "any2gsx"], ToolsOf("simbriefOffline"));
        Assert.Equal(["activeSky", "msfs2024"], ToolsOf("justFly"));
    }

    /// <summary>K26.2: the page names and draws a way it does not bring by who flies it, who makes its plan and on which network.</summary>
    [Fact]
    public void A_way_of_other_plugins_comes_with_who_flies_it_and_on_what()
    {
        var ways = new WayPoint.Core.Setup.ScenarioTable([.. Registries.Ways.Ids.Select(id => new Scenario(id, Registries.Ways.Of(id), Lasting: true)),
            new("example", new() { Airline = "exampleair", Planner = "exampleplanner", Network = "examplenet" })]);
        var page = CataloguePage.Of(Support.BuiltIns(guests: new([() => new ExampleAir(), () => new ExamplePlanner(), () => new ExampleNet()], ways, _ => null)));
        var way = page.Scenarios.Single(s => s.Id == "example");
        Assert.Equal(("exampleair", "exampleplanner", "examplenet"), (way.Airline, way.Planner, way.Network));
        Assert.Equal(["exampleair", "exampleplanner", "examplenet", "msfs2024"], way.Tools);
        Assert.Equal("exampleair", way.Asks["makePlan"]);
        // The shipped ones as the page's own table has them.
        Assert.Equal(["vamsysVatsim vamsys simbrief vatsim", "vamsysOffline vamsys simbrief ", "simbriefVatsim  simbrief vatsim", "simbriefOffline  simbrief ", "justFly   "],
            page.Scenarios.Where(s => s.Id != "example").Select(s => $"{s.Id} {s.Airline} {s.Planner} {s.Network}"));
    }

    /// <summary>The table 1.0.12's page had, for a flight with an airline and for every other.</summary>
    [Fact]
    public void Each_ask_is_at_the_tool_it_always_was()
    {
        Dictionary<string, (string Plain, string Airline)> table = new()
        {
            ["startRest"] = ("starting", "starting"), ["startActiveSky"] = ("activeSky", "activeSky"), ["startMsfs"] = ("msfs2024", "msfs2024"), ["startVpilot"] = ("vpilot", "vpilot"),
            ["startPegasusApp"] = ("pegasus", "pegasus"), ["jumpseat"] = ("vamsys", "vamsys"), ["makePlan"] = ("simbrief", "vamsys"), ["submitFiling"] = ("myVatsim", "vamsys"),
            ["refreshPegasus"] = ("pegasus", "pegasus"), ["loadAtOrigin"] = ("msfs2024", "msfs2024"), ["startPegasus"] = ("pegasus", "pegasus"), ["connect"] = ("vpilot", "vpilot"),
            ["completePegasus"] = ("pegasus", "pegasus"), ["disconnect"] = ("vpilot", "vpilot"),
        };
        static IEnumerable<string> Now(IEnumerable<KeyValuePair<string, string>> asks) => asks.Select(a => $"{a.Key} {a.Value}").Order(StringComparer.Ordinal);
        foreach (var s in Shipped.Scenarios)
            Assert.Equal(Now(table.ToDictionary(a => a.Key, a => s.Id.StartsWith("vamsys") ? a.Value.Airline : a.Value.Plain)), Now(s.Asks));
        Assert.Equal(Now(table.ToDictionary(a => a.Key, a => a.Value.Plain)), Now(Shipped.Asks));
    }

    /// <summary>K26.7, K26 risk 1: a link is there only over https and on a host its own plugin declares.</summary>
    [Fact]
    public void Every_link_of_a_help_leads_to_a_host_its_plugin_declares()
    {
        var links = Shipped.About.Where(a => a.Help?.Link is not null).ToDictionary(a => a.Id, a => a.Help!);
        Assert.Equal(["fr24", "simbrief", "vamsys", "vatsim", "vpilot"], links.Keys.Order());
        Assert.All(links.Values, h => Assert.Contains(new Uri(h.Link!).Host, h.Hosts!));
        Assert.All(links.Values, h => Assert.StartsWith("https://", h.Link));
        Assert.Null(Shipped.About.Single(a => a.Id == "pegasus").Help!.Link);
    }

    public static TheoryData<PluginHelp> BadHelps()
    {
        ImmutableList<string> steps = ["Look there."];
        const string cant = "Can't find it?";
        PluginHelp To(string? link, string? words = "example") => new(steps, cant) { Link = link, Words = words };
        return
        [
            To("http://help.example/"), To("https://other.example/"), To("https://help.example.other.example/"), To("https://sub.help.example/"), To("https://help.example:444/"),
            To("https://someone@help.example/"), To("https://help.example@other.example/"), To("javascript:alert(1)"), To("//help.example/"), To("help.example"), To("https://help.example/a b"), To(""),
            To("https://help.example/" + new string('a', 100)), To("https://help.example/", null), To(null), To("https://help.example/", "two\nlines"), To("https://help.example/", "\u202Eelpmaxe"),
            new([], cant), new(null!, cant), new([""], cant), new(["a\nb"], cant), new(["1", "2", "3", "4", "5"], cant), new([new string('a', 301)], cant), new(steps, ""), new(steps, null!),
        ];
    }

    private static PluginManifest Helped(PluginHelp help) => Manifested("example", PluginKind.Network) with { LinkHosts = ["help.example"], Help = help };

    [Theory]
    [MemberData(nameof(BadHelps), DisableDiscoveryEnumeration = true)]
    public void A_help_that_is_not_in_order_is_refused(PluginHelp help)
    {
        Assert.Null(ManifestCheck.Refuse(Helped(new(["Look there."], "Can't find it?") { Link = "https://help.example/account", Words = "example" })));
        Assert.Equal("it declares a help that is not valid", ManifestCheck.Refuse(Helped(help)));
    }

    [Fact]
    public void A_tile_of_a_filing_page_is_checked_and_never_takes_a_plugin_s_place()
    {
        var real = Support.BuiltIns().Find("vatsim")!.Manifest!;
        foreach (var bad in new PluginTile[] { new("msfs2024", "One", "globe"), new("vatsim", "One", "globe"), new("../x", "One", "globe"), new("one", "", "globe"), new("one", "One", "none"), new("one", "One", null!), new(null!, "One", "globe") })
            Assert.Equal("it declares a filing page that is not valid", ManifestCheck.Refuse(real with { Filing = real.Filing! with { Tile = bad } }));
        var own = Whatever.Make(real with { Filing = real.Filing! with { Tile = new("fr24", "Not mine", "eye") } }, _ => null);
        Assert.Empty(CataloguePage.Of(Registries.Start([() => own, .. BuiltIn.All.Where(make => make().Manifest.Id != "vatsim")], _ => { })).Tiles);
    }

    /// <summary>X37, K26 risk 2: a page that does not ask gets the answer it knows, to the letter.</summary>
    [Fact]
    public async Task Only_a_page_that_asks_gets_more_and_the_rest_of_the_answer_is_the_same()
    {
        await using var host = await Host.Start(new QuietSource());
        var plain = await host.Http.GetStringAsync(Path);
        Assert.Equal(["plugins"], JsonDocument.Parse(plain).RootElement.EnumerateObject().Select(p => p.Name));
        foreach (var other in new[] { "?with=", "?with=pages", "?with=Page", "?page=1", "?with=page&with=page" }) Assert.Equal(plain, await host.Http.GetStringAsync(Path + other));
        var asked = JsonDocument.Parse(await host.Http.GetStringAsync(Asked)).RootElement;
        // The switch of a plugin is only in the answer to a page that asks: an earlier one would draw it wrongly.
        Assert.DoesNotContain("\"use\":", plain);
        var rows = System.Text.Json.Nodes.JsonNode.Parse(asked.GetProperty("plugins").GetRawText())!.AsArray();
        foreach (var row in rows) Assert.Equal(row!["ticked"] is null, row.AsObject().Remove("use"));
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(plain)!["plugins"], rows));
        var page = asked.GetProperty("page").GetRawText();
        Assert.Equal(JsonSerializer.Serialize(Shipped, Snapshot.Json), page);
    }

    /// <summary>K26 risk 3: whoever is not let in learns no tool of the pilot's, asked in either way.</summary>
    [Fact]
    public async Task A_locked_or_signed_out_phone_gets_what_the_setup_gives_it()
    {
        await using var host = await Host.Start(new QuietSource(), pin: FramingHeaderTests.Pin);
        static async Task<(HttpStatusCode, string)> Get(HttpClient http, string path)
        {
            using var answer = await http.GetAsync(path);
            return (answer.StatusCode, await answer.Content.ReadAsStringAsync());
        }
        async Task Shut(HttpClient http)
        {
            var setup = await Get(http, "/api/setup");
            Assert.Equal(HttpStatusCode.Unauthorized, setup.Item1);
            Assert.Equal(setup, await Get(http, Path));
            Assert.Equal(setup, await Get(http, Asked));
            Assert.All(BuiltIn.All.Select(make => make().Manifest), m => Assert.DoesNotContain($"\"{m.Id}\"", setup.Item2));
        }
        await Shut(host.Http);
        using var phone = await FramingHeaderTests.Phone(host);
        await Shut(phone);
        await FramingHeaderTests.Unlock(phone);
        Assert.Equal(HttpStatusCode.OK, (await Get(phone, Asked)).Item1);
        // Its cookie and token taken away: a stranger again.
        phone.DefaultRequestHeaders.Clear();
        await Shut(phone);
    }
}
