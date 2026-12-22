using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Recording;
using WayPoint.Core.Reset;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests.Plugins;

/// <summary>K24: what the core knew of one airline, planner, network, client or tracker goes by the plugin of the role.</summary>
public sealed class RolesTests
{
    private static PluginRegistry WithExamples(ScenarioTable? ways = null) =>
        Registries.Start([.. WayPoint.Plugins.BuiltIn.All, () => new ExampleAir(), () => new ExamplePlanner(), () => new ExampleNet()], _ => { }, scenarios: ways);

    [Fact]
    public void A_program_has_the_ask_of_what_it_is_on_a_flight_and_one_that_is_none_of_it_has_no_ask_of_its_own()
    {
        Assert.Equal([("activeSky", AskId.StartActiveSky), ("msfs2024", AskId.StartMsfs), ("vpilot", AskId.StartVpilot), ("pegasus", AskId.StartPegasusApp)],
            Programs.Startable.Select(t => (t, AskIds.Start(Programs.Find(t))!.Value)));
        var other = new KnownProgram("other", "Other", "OtherExample");
        Assert.Equal(AskId.StartVpilot, AskIds.Start(other with { IsClient = true }));
        Assert.Null(AskIds.Start(other));
        Assert.Null(AskIds.Start(null));
        Assert.Equal([AskId.StartActiveSky, AskId.StartMsfs, AskId.StartVpilot, AskId.StartPegasusApp], Enum.GetValues<AskId>().Where(AskIds.Starts));
    }

    /// <summary>The rows go by what their kind ends with: those of every network are kept, read and taken back alike.</summary>
    [Theory]
    [InlineData("vatsim")]
    [InlineData("examplenet")]
    public void The_rows_of_a_flights_network_are_kept_and_taken_back_whatever_network_it_is(string network)
    {
        using var folder = new TempFolder();
        using var store = FlightStore.Open(folder.Db);
        ExternalRecord Row(string end) => new(network + end, At(1), "Example", At(1), false, "{}");
        void Save(params string[] ends) => store.Save(new(new() { Id = "a", Source = "real", StartedAt = At(0), Status = FlightStatus.Open }, [], [], [])
            { Network = new([.. ends.Select(Row)], [], []) });
        string Kept() => string.Join(" ", store.LoadNetwork("a").External.Select(r => r.Kind[network.Length..]));
        Save("Filing", "Connected", "Disconnected");
        Assert.Equal("Filing Connected Disconnected", Kept());
        Assert.Equal(1, store.LoadNetwork("a").External.Count(NetworkFlow.IsConnection));
        // Seen again: the end written before no longer holds.
        Save("Filing", "Connected");
        Assert.Equal("Filing Connected", Kept());
        Save();
        Assert.Equal("", Kept());
    }

    [Fact]
    public void A_reset_of_the_settings_takes_what_any_planner_left_there()
    {
        using var folder = new TempFolder();
        string[] files = ["simbrief-profiles.json", "simbrief-airframes.json", "exampleplanner-profiles.json", "exampleplanner-airframes.json", "exampleplanner-other.json"];
        foreach (var file in files) File.WriteAllText(Path.Combine(folder.Path, file), "example");
        var done = new FolderReset(folder.Path).Run(ResetKind.Settings);
        Assert.Equal(["exampleplanner-other.json"], Directory.GetFiles(folder.Path).Select(Path.GetFileName));
        Assert.Equal(files[..4].Order(), done.Removed.Order());
    }

    [Fact]
    public void A_network_says_where_its_events_are_counted_and_only_a_site_of_its_own_counts()
    {
        var plugins = WithExamples();
        Assert.Equal("VatsimEvents", plugins.EventsSiteOf("vatsim"));
        Assert.Null(plugins.EventsSiteOf("examplenet"));
        Assert.Null(plugins.EventsSiteOf("gone"));
        string? Said(string site) => Registries.Start([() => new ExampleNet(eventsSite: site)], _ => { }).EventsSiteOf("examplenet");
        Assert.Equal("ExampleFeed", Said("ExampleFeed"));
        Assert.Null(Said("VatsimEvents"));
    }
}
