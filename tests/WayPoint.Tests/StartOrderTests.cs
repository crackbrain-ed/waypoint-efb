using WayPoint.Core.Apps;
using WayPoint.Core.Setup;
using WayPoint.Core.Starting;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The one start order: suggested, the pilot's own, and the one made of settings from before it.</summary>
public sealed class StartOrderTests
{
    private static PilotApp App(string id, AppMoment moment = AppMoment.OnStart, bool on = true, bool close = false) =>
        new(id, id, $@"C:\ExampleApps\{id}.exe", "hash", on, moment, close);

    private static SetupSettings With(params PilotApp[] apps) => SetupSettings.Empty with { Apps = apps };

    private static StartOrder StartOrder => Support.Programs.Order;

    private static string Order(SetupSettings s) => string.Join(" ", StartOrder.Of(s));

    [Fact]
    public void The_suggested_order_puts_the_REX_apps_first_after_MSFS()
    {
        var s = With(App("rex-weather-force"), App("beyondatc"), App("volanta"), App("rex-atmos"), App("x-own"), App("rex-atmos-core"),
            App("discord", AppMoment.WithWayPoint));
        Assert.Equal("activeSky volanta x-own msfs2024 rex-atmos-core rex-atmos rex-weather-force vpilot pegasus beyondatc", Order(s));
    }

    [Fact]
    public void A_flight_takes_its_own_tools_and_the_apps_that_are_on()
    {
        var s = With(App("volanta"), App("beyondatc", on: false), App("rex-atmos"));
        Assert.Equal(["activeSky False", "volanta False", "msfs2024 False", "rex-atmos True", "pegasus True"],
            StartOrder.For(s, t => t != ProgramId.VPilot).Select(e => $"{e.Id} {e.AfterSim}"));
    }

    [Fact]
    public void A_step_moves_past_what_the_page_lists_and_over_MSFS_to_the_other_side()
    {
        var s = With(App("volanta"), App("off", on: false), App("rex-atmos"));
        Assert.Equal("activeSky volanta off msfs2024 rex-atmos vpilot pegasus", Order(s));
        // vPilot is not on an offline flight's page: Pegasus passes it as well.
        s = StartOrder.Move(s, Tools.VamsysOffline, "pegasus", up: true)!;
        Assert.Equal("activeSky volanta off msfs2024 pegasus rex-atmos vpilot", Order(s));
        s = StartOrder.Move(s, Tools.VamsysOffline, "pegasus", up: true)!;
        Assert.Equal("activeSky volanta off pegasus msfs2024 rex-atmos vpilot", Order(s));
        Assert.False(StartOrder.After(s, "pegasus"));
        s = StartOrder.Move(s, Tools.VamsysOffline, "pegasus", up: false)!;
        Assert.Equal("activeSky volanta off msfs2024 pegasus rex-atmos vpilot", Order(s));
    }

    [Theory]
    [InlineData("msfs2024", true)]
    [InlineData("activeSky", true)]
    [InlineData("rex-atmos", false)]
    [InlineData("vpilot", true)]
    [InlineData("gsx", true)]
    public void What_is_not_there_is_first_or_last_or_the_sim_does_not_move(string id, bool up) =>
        Assert.Null(StartOrder.Move(With(App("volanta"), App("rex-atmos")), Tools.JustFly, id, up));

    [Fact]
    public void An_app_added_to_an_order_of_the_pilots_joins_the_end_of_its_suggested_side()
    {
        var s = StartOrder.ToSide(With(App("volanta")), "volanta", after: true);
        Assert.Equal("activeSky msfs2024 vpilot pegasus volanta", Order(s));
        s = s with { Apps = [.. s.Apps!, App("x-own"), App("beyondatc")] };
        Assert.Equal("activeSky x-own msfs2024 vpilot pegasus volanta beyondatc", Order(s));
        Assert.Equal("activeSky volanta x-own msfs2024 vpilot pegasus beyondatc", Order(s with { StartOrder = null }));
    }

    [Fact]
    public void Settings_of_1_0_1_keep_the_apps_and_REX_moves_after_MSFS()
    {
        var old = SetupSettings.Empty with
        {
            Defaults = 1, MakePlan = false,
            Apps = [App("rex-atmos-core", AppMoment.BeforeSim, close: true), App("volanta"), App("beyondatc", AppMoment.SimRuns, on: false),
                App("discord", AppMoment.WithWayPoint)],
        };
        var now = old.WithDefaults(Support.Programs);
        Assert.Equal("activeSky volanta msfs2024 rex-atmos-core vpilot pegasus beyondatc", Order(now));
        Assert.Null(now.StartOrder);
        Assert.False(now.MakePlan);
        Assert.Equal(old.Apps!.Select(a => (a.Id, a.On, a.Close, a.Path, a.Sha256)), now.Apps!.Select(a => (a.Id, a.On, a.Close, a.Path, a.Sha256)));
        Assert.Equal(AppMoment.WithWayPoint, now.Apps![3].Moment);
        Assert.Equal(now, now.WithDefaults(Support.Programs));
    }

    [Fact]
    public void What_the_pilot_changed_keeps_its_side_of_MSFS()
    {
        var old = SetupSettings.Empty with
        {
            Defaults = 1,
            Apps = [App("x-early", AppMoment.BeforeSim), App("rex-atmos", AppMoment.OnStart), App("volanta", AppMoment.SimRuns),
                App("beyondatc", AppMoment.BeforeSim), App("discord", AppMoment.SimRuns)],
        };
        // Today's order: on Dispatch first, then before the sim.
        Assert.Equal("activeSky rex-atmos x-early beyondatc msfs2024 vpilot pegasus volanta discord", Order(old.WithDefaults(Support.Programs)));
    }

    [Fact]
    public void The_order_is_in_the_file_and_there_after_a_restart()
    {
        using var folder = new TempFolder();
        var s = StartOrder.Move(With(App("volanta"), App("rex-atmos")), Tools.JustFly, "rex-atmos", up: true)!;
        Assert.True(new JsonSettingsStore(folder.Path, _ => { }).Save(s));
        var read = new JsonSettingsStore(folder.Path, _ => { }).Load()!.WithDefaults(Support.Programs);
        Assert.Equal("activeSky volanta rex-atmos msfs2024 vpilot pegasus", Order(read));
    }

    /// <summary>The programs while the plugin of vPilot is missing.</summary>
    private static ProgramList WithoutVPilot { get; } =
        new(Support.Programs.All.Where(id => id is not (ProgramList.Sim or ProgramId.VPilot)).Select(id => Support.Programs.Find(id)!)) { Scenarios = Support.Programs.Scenarios };

    [Fact]
    public void A_program_whose_plugin_is_missing_keeps_its_place_over_a_move_and_a_save()
    {
        using var folder = new TempFolder();
        var s = With(App("volanta")) with { StartOrder = ["vpilot", "activeSky", "volanta", "msfs2024", "pegasus"] };
        var less = WithoutVPilot.Order;
        // Not shown and not started, and the rows move as if it were not there.
        Assert.Equal("activeSky volanta msfs2024 pegasus", string.Join(" ", less.Of(s)));
        Assert.DoesNotContain(less.For(s, _ => true), e => e.Id == "vpilot");
        Assert.DoesNotContain(less.Shown(s, Tools.VamsysVatsim), e => e.Id == "vpilot");
        s = less.Move(s, Tools.VamsysVatsim, "volanta", up: true)!;
        s = less.ToSide(s, "activeSky", after: true);
        Assert.True(new JsonSettingsStore(folder.Path, _ => { }).Save(s));

        var read = new JsonSettingsStore(folder.Path, _ => { }).Load()!.WithDefaults(Support.Programs);
        Assert.Equal("vpilot volanta msfs2024 pegasus activeSky", Order(read));
    }

    [Fact]
    public void An_app_that_starts_with_wayPoint_is_no_missing_program()
    {
        var s = With(App("volanta", AppMoment.WithWayPoint), App("x-own")) with { StartOrder = ["volanta", "x-own", "activeSky", "msfs2024", "vpilot", "pegasus"] };
        Assert.Equal(["activeSky", "x-own", "msfs2024", "vpilot", "pegasus"], StartOrder.Move(s, Tools.VamsysVatsim, "activeSky", up: true)!.StartOrder);
    }

    [Fact]
    public void An_order_without_MSFS_in_it_is_not_an_order() =>
        Assert.Equal("activeSky msfs2024 vpilot pegasus", Order(SetupSettings.Empty with { StartOrder = ["pegasus", "activeSky"] }));
}
