using WayPoint.Core.Apps;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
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
        SimBrief = SimBriefIdentity.Parse("example-pilot"), Vatsim = MemberId.Parse("9000001"),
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
        Assert.Equal("wayPoint checks your filing; you press Submit", off.Single(l => l.Id == "vatsim").Does);
        Assert.Equal("wayPoint starts it; you press Connect", off.Single(l => l.Id == "vpilot").Does);
        var started = Lines(Tools.SimBriefVatsim, On with { StartTools = false });
        Assert.Equal("You start it; wayPoint connects it after a countdown", started.Single(l => l.Id == "vpilot").Does);
    }

    [Fact]
    public void Switched_off_says_who_does_it_and_the_report_waits_for_Pegasus()
    {
        var lines = Lines(Tools.VamsysOffline, On with { BookForMe = false, StartTools = false, HandlePegasus = false });
        Assert.Equal("You book in vAMSYS, in wayPoint's window", lines[0].Does);
        Assert.Equal("You start it", lines.Single(l => l.Id == "msfs2024").Does);
        Assert.Equal("You handle it", lines.Single(l => l.Id == "pegasus").Does);
        var report = lines.Single(l => l.Id == "report");
        Assert.Equal(("You press Submit", false, false), (report.Does, report.Control!.On, report.Control.Enabled));
        Assert.Equal("You press Generate in wayPoint's window", Lines(Tools.SimBriefOffline, On with { MakePlan = false })[0].Does);
        Assert.Equal("You generate it in SimBrief, in your browser", Lines(Tools.SimBriefOffline, On with { SimBriefInBrowser = true })[0].Does);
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
            var keyed = FlowLines.For(Support.Programs, scenario, On, All, AppsFacts.None, Asks, fr24Key: true)[^1];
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
