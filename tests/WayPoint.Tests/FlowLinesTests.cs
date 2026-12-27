using System.Diagnostics;
using WayPoint.Core.Apps;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>What happens in a flow, in which order, and which words and controls say it.</summary>
public sealed class FlowLinesTests
{
    private static readonly IReadOnlyDictionary<string, bool> All = Support.Programs.All.ToDictionary(t => t, _ => true);
    private static readonly string[] Asks = ["refresh", "start"];

    private static SetupSettings On => SetupSettings.Empty with
    {
        Tools = Support.Programs.All.ToDictionary(t => t, _ => true),
        Planner = PlannerId.Parse("example-pilot"), Member = MemberId.Parse("9000001"),
        Airline = AirlineSite.Parse("airline.example"),
    };

    private static IReadOnlyList<FlowLine> Lines(string scenario, SetupSettings? s = null, IReadOnlyDictionary<string, bool>? found = null,
        AppsFacts? apps = null) => FlowLines.For(Support.Programs, scenario, s ?? On, found ?? All, apps ?? AppsFacts.None, Asks);

    private static string Ids(IReadOnlyList<FlowLine> lines) => string.Join(' ', lines.Select(l => l.Id));

    [Theory]
    [InlineData(Tools.JustFly, "activeSky msfs2024 fr24")]
    [InlineData(Tools.SimBriefOffline, "simbrief activeSky msfs2024 gsx any2gsx fr24")]
    [InlineData(Tools.SimBriefVatsim, "simbrief vatsim activeSky msfs2024 gsx any2gsx vpilot fr24")]
    [InlineData(Tools.VamsysOffline, "vamsys simbrief activeSky msfs2024 gsx any2gsx pegasus report fr24")]
    [InlineData(Tools.VamsysVatsim, "vamsys simbrief vatsim activeSky msfs2024 gsx any2gsx vpilot pegasus report fr24")]
    public void Each_scenario_has_its_lines_in_the_order_wayPoint_works(string scenario, string ids) =>
        Assert.Equal(ids, Ids(Lines(scenario)));

    [Fact]
    public void With_everything_on_the_words_say_what_wayPoint_does()
    {
        var lines = Lines(Tools.VamsysVatsim);
        Assert.Equal(["wayPoint books the flight", "vAMSYS makes the plan, wayPoint reads it", "wayPoint files the plan once every value matches",
            "wayPoint starts it", "wayPoint starts it and waits until it is ready", "Starts with the sim; wayPoint follows boarding",
            "Starts with the sim; wayPoint follows boarding", "wayPoint starts it and connects it after a countdown",
            "wayPoint completes the flight; you press Refresh and Start", "wayPoint submits it in Pegasus",
            "Finds the real flight on your route for the debrief; without a key a free source is used"], lines.Select(l => l.Does));
    }

    [Fact]
    public void With_the_shipped_names_pegasus_reads_wayPoint_handles_it()
    {
        // Every shipped button is proven, so none stays with the pilot.
        var unproven = PegasusNames.Shipped.Controls.Where(c => !PegasusNames.Shipped.Proven(c.Control)).ToList();
        Assert.Empty(unproven);
        var lines = FlowLines.For(Support.Programs, Tools.VamsysVatsim, On, All, AppsFacts.None, []);
        Assert.Equal("wayPoint handles it", lines.Single(l => l.Id == "pegasus").Does);
        Assert.Equal("wayPoint completes the flight; you press Refresh and Start",
            FlowLines.For(Support.Programs, Tools.VamsysVatsim, On, All, AppsFacts.None, ["refresh", "start"]).Single(l => l.Id == "pegasus").Does);
    }

    [Fact]
    public void Filing_and_connecting_switched_off_leave_the_presses_to_the_pilot()
    {
        var off = Lines(Tools.SimBriefVatsim, On with { FileForMe = false, ConnectForMe = false });
        Assert.Equal("wayPoint checks your flight plan; you press Submit", off.Single(l => l.Id == "vatsim").Does);
        Assert.Equal("wayPoint starts it; you press Connect", off.Single(l => l.Id == "vpilot").Does);
        var started = Lines(Tools.SimBriefVatsim, On with { StartTools = false });
        Assert.Equal("You start it; wayPoint connects it after a countdown", started.Single(l => l.Id == "vpilot").Does);
    }

    [Fact]
    public void Switched_off_says_who_does_it_and_the_report_waits_for_Pegasus()
    {
        var lines = Lines(Tools.VamsysOffline, On with { BookForMe = false, StartTools = false, HandleTracker = false });
        Assert.Equal("You book in vAMSYS, in wayPoint's window", lines[0].Does);
        Assert.Equal("You start it", lines.Single(l => l.Id == "msfs2024").Does);
        Assert.Equal("You handle it", lines.Single(l => l.Id == "pegasus").Does);
        var report = lines.Single(l => l.Id == "report");
        Assert.Equal(("You press Submit", false, false), (report.Does, report.Control!.On, report.Control.Enabled));
        Assert.Equal("You press Generate in wayPoint's window", Lines(Tools.SimBriefOffline, On with { MakePlan = false })[0].Does);
        Assert.Equal("You generate it in SimBrief, in your browser", Lines(Tools.SimBriefOffline, On with { PlanInBrowser = true })[0].Does);
    }

    /// <summary>Of an airline that keeps no switch and no plans, a planner that takes no flight and a network that takes no plan, each line says what the pilot does.</summary>
    [Fact]
    public void Another_airline_planner_and_network_have_lines_of_their_own_by_what_they_do()
    {
        var programs = Registries.Start([() => new Plugins.ExampleAir(), () => new Plugins.ExamplePlanner(), () => new Plugins.ExampleNet(), .. WayPoint.Plugins.BuiltIn.All], _ => { },
            scenarios: Registries.With("exampleair", "exampleplanner", "examplenet")).Programs;
        var lines = FlowLines.For(programs, Tools.VamsysVatsim, On, All, AppsFacts.None, []);
        Assert.Equal(["exampleair Example Air: You book at Example Air (account, False)", "exampleplanner Example Planner: You make the plan in Example Planner, wayPoint reads it (account, False)",
            "examplenet Example Net: You file your plan; wayPoint checks it (notSetUp, True)"], lines.Take(3).Select(l => $"{l.Id} {l.Name}: {l.Does} ({l.State}, {l.ByWayPoint})"));
        Assert.Equal([null, null, new("account", true)], lines.Take(3).Select(l => l.Control));
        // The saved values of the shipped three are there and on, and no line says one of them.
        Assert.DoesNotContain(lines, l => l.Id is "vamsys" or "simbrief" or "vatsim");
    }

    /// <summary>wayPoint makes no plan of a booked flight, whatever the planner's switch says, and doesn't say who makes it for an airline it knows nothing of.</summary>
    [Fact]
    public void The_line_of_a_booked_flights_planner_goes_by_what_its_airline_said()
    {
        FlowLine Planner(string airline) => FlowLines.For(Registries.Start([() => new Plugins.ExampleAir(), .. WayPoint.Plugins.BuiltIn.All], _ => { }, scenarios: Registries.With(airline)).Programs,
            Tools.VamsysVatsim, On, All, AppsFacts.None, []).Single(l => l.Id == "simbrief");
        Assert.True(On.MakePlan);
        Assert.Equal([("vAMSYS makes the plan, wayPoint reads it", true), ("You make the plan in SimBrief, wayPoint reads it", false), ("wayPoint reads your plan", true)],
            new[] { "vamsys", "exampleair", "gone" }.Select(Planner).Select(l => (l.Does, l.ByWayPoint)));
    }

    /// <summary>A program of the flow whose plugin is not here at all is said to be missing, once.</summary>
    [Theory]
    [InlineData("activeSky")]
    [InlineData("gsx")]
    [InlineData("vpilot")]
    [InlineData("pegasus")]
    public void A_program_whose_plugin_is_gone_keeps_its_line(string gone)
    {
        var plugins = Registries.Start(WayPoint.Plugins.BuiltIn.All.Where(make => make().Manifest.Id != gone), _ => { });
        var line = Assert.Single(FlowLines.For(plugins.Programs, Tools.VamsysVatsim, On, All, AppsFacts.None, []), l => l.Id == gone);
        Assert.Equal(("Its plugin is missing", "missing", false, null), (line.Does, line.State, line.ByWayPoint, line.Control));
    }

    /// <summary>A program whose plugin failed: what the plugin would do is the pilot's, though its switch stays on in the file.</summary>
    [Fact]
    public void A_failed_client_or_tracker_does_nothing_by_itself()
    {
        var plugins = Registries.Start(WayPoint.Plugins.BuiltIn.All, _ => { });
        FlowLine Line(string id) => FlowLines.For(plugins.Programs, Tools.VamsysVatsim, On, All, AppsFacts.None, []).Single(l => l.Id == id);
        Assert.Equal(("wayPoint starts it and connects it after a countdown", "wayPoint handles it", "wayPoint submits it in Pegasus"), (Line("vpilot").Does, Line("pegasus").Does, Line("report").Does));
        string[] three = ["vpilot", "pegasus", "report"];
        Assert.All(three, id => Assert.Equal((new("switch", true), false), (Line(id).Control, Line(id).PluginOut)));
        foreach (var id in new[] { "vpilot", "pegasus" }) plugins.Find(id)!.Fail("example");
        // Nothing to switch, as on a service's line.
        Assert.All(three, id => Assert.Equal((null, true), (Line(id).Control, Line(id).PluginOut)));
        // A program that is only not here is another thing.
        var gone = FlowLines.For(Registries.Start(WayPoint.Plugins.BuiltIn.All, _ => { }).Programs, Tools.VamsysVatsim, On, new Dictionary<string, bool>(), AppsFacts.None, []);
        Assert.All(three, id => Assert.Equal(("missing", false), (gone.Single(l => l.Id == id).State, gone.Single(l => l.Id == id).PluginOut)));
        Assert.DoesNotContain("pluginOut", System.Text.Json.JsonSerializer.Serialize(gone, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
        Assert.Equal(("wayPoint starts it; you press Connect", "You handle it", "You press Submit"), (Line("vpilot").Does, Line("pegasus").Does, Line("report").Does));
    }

    /// <summary>K27.3: whichever plugin failed, its Flows line gives the reason of the Plugins section, word for word, and no other line does.</summary>
    [Theory]
    [InlineData("vamsys")]
    [InlineData("simbrief")]
    [InlineData("vatsim")]
    [InlineData("activeSky")]
    [InlineData("gsx")]
    [InlineData("any2gsx")]
    [InlineData("vpilot")]
    [InlineData("pegasus")]
    [InlineData("fr24")]
    public void A_failed_plugin_gives_its_reason_on_its_line_in_the_words_of_the_section(string id)
    {
        foreach (var stopped in new[] { false, true })
        {
            var plugins = Registries.Start(WayPoint.Plugins.BuiltIn.All, _ => { });
            string? Said(FlowLine line) => line.Trouble ?? (line.Does.Contains("is not used") ? line.Does : null);
            IReadOnlyList<FlowLine> Now() => FlowLines.For(plugins.Programs, Tools.VamsysVatsim, On, All, AppsFacts.None, []);
            Assert.All(Now(), l => Assert.Null(Said(l)));
            var plugin = plugins.Find(id)!;
            // Refused or failed as a whole, or one of its parts stopped answering three times.
            if (stopped)
            {
                // On a busy PC a call may not begin in time, and then it is not counted: it is asked again until three are.
                var guard = plugin.Guard(typeof(ILoadingStatus));
                for (var asked = Stopwatch.StartNew(); guard.Count.Failures < 3 && asked.Elapsed < TimeSpan.FromMinutes(1);)
                    PluginGuard.AskEach<string>([(guard, () => throw new InvalidOperationException())]);
                Assert.Equal((3, true), (guard.Count.Failures, guard.Count.Off));
            }
            else plugin.Fail("it did not start in time");
            var section = PluginCatalogue.Of(plugins).Plugins.Single(p => p.Id == id);
            Assert.Equal((PluginState.Failed, stopped ? $"{plugin.Name} stopped answering. It is off until wayPoint restarts." : $"{plugin.Name} is not used: it did not start in time."), (section.State, section.Reason));
            Assert.Equal([(id, section.Reason)], Now().Where(l => Said(l) is not null).Select(l => (l.Id, Said(l))));
        }
    }

    /// <summary>Risk 2, X5: the switch of a line is its own plugin's alone, whatever another one of its role has saved.</summary>
    [Fact]
    public void A_line_has_its_own_plugins_switch()
    {
        PluginManifest Like(PluginManifest shipped, string name) => shipped with
        {
            Id = "other", Name = "Other", Routes = [], Claims = [], Pipe = null, File = null, SignIn = null, LinkHosts = [], Sites = [], Help = null, Program = shipped.Program is null ? null : shipped.Program with { Process = "OtherExample", Called = "Other", Record = new(RecordBy.UserKey, "Other-Example") },
            Settings = [new("does", SettingKind.Info, "Does") { Saved = $"other{name}", Use = shipped.Settings.First(s => s.Use is not null && s.Under is null).Use, Link = "flows" }],
        };
        var vpilot = new WayPoint.Plugins.VPilot.VPilotPlugin().Manifest;
        var client = Plugins.Whatever.Make(Like(vpilot, "Connects"), _ => null);
        var programs = Registries.Start([.. WayPoint.Plugins.BuiltIn.All, () => client], _ => { }, scenarios: Registries.With(client: "other")).Programs;
        Assert.Null(programs.Plugins.Single(p => p.Id == "other").Failed);
        SetupSettings Saved(bool its, bool shipped) => On with
        {
            ConnectForMe = shipped, Tools = programs.All.ToDictionary(t => t, _ => true), OfPlugins = new Dictionary<string, System.Text.Json.JsonElement> { ["otherConnects"] = System.Text.Json.JsonSerializer.SerializeToElement(its) },
        };
        string Does(bool its, bool shipped) =>
            FlowLines.For(programs, Tools.SimBriefVatsim, Saved(its, shipped), programs.All.ToDictionary(t => t, _ => true), AppsFacts.None, []).Single(l => l.Id == "other").Does;
        Assert.Equal("wayPoint starts it; you press Connect", Does(its: false, shipped: true));
        Assert.Equal("wayPoint starts it and connects it after a countdown", Does(its: true, shipped: false));
    }

    /// <summary>One that is not in use keeps its line, which says why, with nothing to switch and none of another's.</summary>
    [Theory]
    [InlineData("vamsys")]
    [InlineData("simbrief")]
    [InlineData("vatsim")]
    public void A_service_that_is_not_in_use_says_so(string id)
    {
        foreach (var gone in new[] { true, false })
        {
            var rest = WayPoint.Plugins.BuiltIn.All.Where(p => p().Manifest.Id != id);
            var refused = Plugins.Whatever.Make(WayPoint.Plugins.BuiltIn.All.Select(p => p().Manifest).Single(m => m.Id == id) with { Contract = 99 }, _ => null);
            var programs = Registries.Start(gone ? rest : [.. rest, () => refused], _ => { }).Programs;
            var lines = FlowLines.For(programs, Tools.VamsysVatsim, On, All, AppsFacts.None, []);
            var line = lines.Single(l => l.Id == id);
            Assert.Equal(("missing", null, false, true), (line.State, line.Control, line.ByWayPoint, line.PluginOut));
            Assert.Equal(gone ? "Its plugin is missing" : programs.Plugins.Single(p => p.Id == id).Trouble, line.Does);
            Assert.Equal(Ids(Lines(Tools.VamsysVatsim)), Ids(lines));
        }
    }

    [Fact]
    public void A_missing_program_stays_listed_without_a_switch()
    {
        var found = All.ToDictionary(p => p.Key, p => p.Key != ProgramId.ActiveSky);
        var line = Lines(Tools.JustFly, found: found)[0];
        Assert.Equal(("activeSky", "missing", null), (line.Id, line.State, line.Control));
    }

    [Fact]
    public void A_program_left_out_shows_off_with_a_switch()
    {
        var line = Lines(Tools.JustFly, On with { DontStart = ["activeSky"] })[0];
        Assert.Equal(("You start it", false), (line.Does, line.Control!.On));
    }

    [Fact]
    public void Swap_is_offered_only_with_a_second_weather_program()
    {
        Assert.Equal("switch", Lines(Tools.JustFly)[0].Control!.Kind);
        var facts = AppsFacts.None with { OtherWeather = new HashSet<string> { "rex-atmos" } };
        Assert.Equal("swap", Lines(Tools.JustFly, apps: facts)[0].Control!.Kind);
        Assert.All(Lines(Tools.VamsysVatsim, apps: facts).Where(l => l.Id != "activeSky"), l => Assert.NotEqual("swap", l.Control?.Kind));
    }

    [Fact]
    public void The_Flightradar24_line_is_last_names_no_other_source_and_follows_the_key()
    {
        foreach (var scenario in Tools.Scenarios)
        {
            var line = Lines(scenario)[^1];
            Assert.Equal(("fr24", "notSetUp", "account", false), (line.Id, line.State, line.Control!.Kind, line.Control.On));
            Assert.DoesNotContain("adsb", line.Does, StringComparison.OrdinalIgnoreCase);
            var keyed = FlowLines.For(Support.Programs, scenario, On, All, AppsFacts.None, Asks, keyed: true)[^1];
            Assert.Equal(("account", true), (keyed.State, keyed.Control!.On));
        }
    }

    [Fact]
    public void The_pilots_apps_stand_in_the_start_order_and_only_those_switched_on()
    {
        PilotApp App(string id, AppMoment moment, bool on = true) => new(id, id, @"C:\x.exe", "h", on, moment, false);
        var facts = AppsFacts.None with
        {
            Apps = [App("volanta", AppMoment.OnStart), App("discord", AppMoment.WithWayPoint), App("beyondatc", AppMoment.OnStart),
                App("off", AppMoment.OnStart, on: false), App("rex-atmos", AppMoment.OnStart)],
        };
        var lines = Lines(Tools.VamsysOffline, apps: facts);
        Assert.Equal("discord vamsys simbrief activeSky volanta msfs2024 gsx any2gsx rex-atmos pegasus beyondatc report fr24", Ids(lines));
        Assert.Equal(["", "", "", "before", "before", "sim", "", "", "after", "after", "after", "", ""], lines.Select(l => l.Place ?? ""));
        Assert.Equal("weather", lines.Single(l => l.Id == "rex-atmos").Group);
    }

    [Fact]
    public void An_app_that_needs_MSFS_and_stands_before_it_says_so()
    {
        PilotApp App(string id) => new(id, id, @"C:\x.exe", "h", true, AppMoment.OnStart, false);
        var facts = AppsFacts.None with { Apps = [App("rex-atmos-core"), App("x-own")] };
        string Does(string id, params string[] order) =>
            Lines(Tools.JustFly, On with { StartOrder = order.Length == 0 ? null : order }, apps: facts).Single(l => l.Id == id).Does;
        Assert.Equal("Needs MSFS running. Move it below MSFS.", Does("rex-atmos-core", "activeSky", "rex-atmos-core", "x-own", "msfs2024"));
        Assert.Equal("wayPoint starts it", Does("x-own", "activeSky", "rex-atmos-core", "x-own", "msfs2024"));
        Assert.Equal("wayPoint starts it", Does("rex-atmos-core"));
    }
}
