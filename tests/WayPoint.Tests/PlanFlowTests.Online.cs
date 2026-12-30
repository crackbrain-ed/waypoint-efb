using WayPoint.Tests.Plugins;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed partial class PlanFlowTests
{
    private static readonly StartInfo OnVatsim = new(Tools.SimBriefVatsim, "XEXA", "XEXB", At(0));
    private static readonly Filing Filed = new("XAMPLE1", "XEXA", "XEXB", "XEXC", "25000", "XTWN", "XAAAB", At(100));

    private static PlanFlow Online(string file = "matching.json", params string[] tools)
    {
        var flow = new PlanFlow(Id, OnVatsim, tools.Length == 0 ? All : tools, plugins: BuiltIns());
        flow.Read(Plans.Read(file, Static), At(40));
        return flow;
    }

    private static SimSample Loaded(int boarding = 6, int refuel = 6) => AtStand.Own("gsx.boarding", boarding).Own("gsx.refuel", refuel);
    private static List<string> Ids(PlanFlow flow) => flow.Asks().Select(a => a.Id).ToList();

    /// <summary>Plan, filing, aircraft at the stand with Any2GSX holding the plan, GSX not done.</summary>
    private static PlanFlow Held()
    {
        var flow = Online();
        flow.Network(Filed, false, null, At(41));
        flow.LoaderSaid(Status(0), At(42));
        flow.LoaderSaid(Status(900000002), At(43));
        flow.Sample(Loaded(5, 5), true, At(44));
        return flow;
    }

    [Fact]
    public void The_filing_is_asked_after_the_plan_and_closed_by_a_filing_made_after_it()
    {
        var flow = Online();
        Assert.Equal(["makePlan", "submitFiling", "loadAtOrigin"], Ids(flow));
        Assert.Equal(("current", "seen", "File your flight plan"), (Ask(flow, "submitFiling").State, Ask(flow, "submitFiling").Kind, Ask(flow, "submitFiling").Title));

        flow.Network(Filed with { FiledAt = At(-600) }, false, null, At(41));
        Assert.Equal("open", flow.StateOf(AskId.SubmitFiling));
        flow.Network(Filed, false, null, At(101));
        Assert.Equal(("seen", "Filed on VATSIM as XAMPLE1, 10:01Z"), (Ask(flow, "submitFiling").State, Ask(flow, "submitFiling").Fact));
    }

    [Fact]
    public void No_network_ask_is_raised_offline_or_without_tonights_plan()
    {
        Assert.DoesNotContain("submitFiling", Ids(Picked()));
        var differs = Online("differs.json");
        Assert.DoesNotContain("submitFiling", Ids(differs));
        differs.Read(Plans.Read("matching.json", Static), At(60));
        Assert.Contains("submitFiling", Ids(differs));

        var skipped = new PlanFlow(Id, OnVatsim, All, plugins: SimBriefPlugged.Quiet);
        skipped.Skip(AskId.MakePlan, At(1));
        skipped.Network(Filed, true, "XAMPLE1", At(2));
        Assert.Equal(["makePlan"], Ids(skipped));
    }

    [Fact]
    public void Connect_waits_for_the_filing_and_for_loading_and_is_closed_by_being_there()
    {
        var flow = Held();
        // GSX still boards and refuels.
        Assert.Null(flow.StateOf(AskId.Connect));
        flow.Sample(Loaded(), true, At(50));
        Assert.Equal(["makePlan", "submitFiling", "loadAtOrigin", "connect"], Ids(flow));
        Assert.Equal("Connect to VATSIM in vPilot", Ask(flow, "connect").Title);

        flow.Network(null, null, null, At(55));
        Assert.Equal("open", flow.StateOf(AskId.Connect));
        flow.Network(null, true, "XAMPLE1", At(60));
        Assert.Equal(("seen", "Connected as XAMPLE1"), (Ask(flow, "connect").State, Ask(flow, "connect").Fact));
    }

    /// <summary>A ground handling that answers, or does not, as the test says.</summary>
    private sealed class Handler : WayPoint.Core.Plugins.Contracts.IPlugin, WayPoint.Core.Plugins.Contracts.IGroundHandling
    {
        public WayPoint.Core.Plugins.Contracts.PluginManifest Manifest { get; } = Plugins.TestPlugin.Manifested("gsx");
        public bool Answers { get; set; } = true;
        public WayPoint.Core.Plugins.Contracts.Answer<WayPoint.Core.Plugins.Contracts.HandlingStatus> Read(WayPoint.Core.Plugins.Contracts.OwnValues own) => Answers
            ? WayPoint.Core.Plugins.Contracts.Answer.Of(new WayPoint.Core.Plugins.Contracts.HandlingStatus(
                WayPoint.Core.Plugins.Contracts.HandlingState.Running, WayPoint.Core.Plugins.Contracts.HandlingState.Running))
            : WayPoint.Core.Plugins.Contracts.Answer.CantTell<WayPoint.Core.Plugins.Contracts.HandlingStatus>("Busy.");
    }

    [Fact]
    public void Connect_waits_for_two_missing_answers_of_the_ground_handling_in_a_row_and_not_for_a_third()
    {
        var handler = new Handler();
        var plugins = Plugins.TestPlugin.Started([handler, new WayPoint.Plugins.Any2Gsx.Any2GsxPlugin()], new() { SimLoop = TimeSpan.FromSeconds(30) }).Registry;
        var flow = new PlanFlow(Id, OnVatsim, All, plugins: plugins);
        flow.Read(Plans.Read("matching.json", Static), At(40));
        flow.Network(Filed, false, null, At(41));
        flow.LoaderSaid(Status(900000002), At(42));
        var second = 43;
        string? After(bool answers)
        {
            handler.Answers = answers;
            flow.Sample(AtStand, true, At(second++));
            return flow.StateOf(AskId.Connect);
        }
        Assert.Null(After(true));
        Assert.Equal((null, null), (After(false), After(false)));
        // An answer in between: the count starts again.
        Assert.Null(After(true));
        Assert.Equal((null, null, "open"), (After(false), After(false), After(false)));
    }

    [Fact]
    public void Connect_is_not_asked_of_a_pilot_already_connected()
    {
        var flow = Held();
        flow.Network(null, true, "XAMPLE1", At(45));
        flow.Sample(Loaded(), true, At(50));
        flow.Network(null, false, null, At(60));
        Assert.Null(flow.StateOf(AskId.Connect));
    }

    [Fact]
    public void Connect_does_not_come_before_the_filing_is_over_and_a_skip_is_enough()
    {
        var flow = Online();
        flow.LoaderSaid(Status(0), At(42));
        flow.Sample(Loaded(), true, At(43));
        flow.LoaderSaid(Status(900000002), At(44));
        Assert.Null(flow.StateOf(AskId.Connect));
        flow.Skip(AskId.SubmitFiling, At(45));
        Assert.Equal(("skipped", "open"), (flow.StateOf(AskId.SubmitFiling), flow.StateOf(AskId.Connect)));
    }

    [Fact]
    public void Without_a_loader_to_follow_connect_comes_with_the_aircraft_at_the_origin()
    {
        var flow = Online(tools: [ProgramId.SimBrief, ProgramId.Msfs2024]);
        flow.Skip(AskId.SubmitFiling, At(41));
        Assert.Null(flow.StateOf(AskId.Connect));
        flow.Sample(AtStand, true, At(43));
        Assert.Equal("open", flow.StateOf(AskId.Connect));
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(5L)]
    [InlineData(null)]
    public void With_the_plan_not_seen_in_any2gsx_loading_is_not_waited_for(long? ofp)
    {
        var flow = Online();
        flow.Skip(AskId.SubmitFiling, At(41));
        flow.LoaderSaid(ofp is { } id ? Status(id) : WayPoint.Core.Plugins.Contracts.Answer.CantTell<WayPoint.Core.Plugins.Contracts.LoadingStatus>("off"), At(42));
        flow.Sample(Loaded(1, 1), true, At(43));
        Assert.Equal("open", flow.StateOf(AskId.Connect));
    }

    [Fact]
    public void The_aircraft_must_be_at_the_origin_or_the_load_ask_closed()
    {
        var flow = Online();
        flow.Skip(AskId.SubmitFiling, At(41));
        flow.Sample(null, false, At(43));
        Assert.Null(flow.StateOf(AskId.Connect));
        flow.Skip(AskId.LoadAtOrigin, At(44));
        Assert.Equal("open", flow.StateOf(AskId.Connect));
    }

    [Fact]
    public void The_briefing_runs_from_loading_done_to_a_minute_after_connect_closes_or_the_flight_moves()
    {
        var flow = Held();
        Assert.False(flow.Briefing(false, At(45)));
        flow.Sample(Loaded(), true, At(50));
        Assert.True(flow.Briefing(false, At(500)));
        Assert.False(flow.Briefing(true, At(500)));
        flow.Network(null, true, "XAMPLE1", At(500));
        Assert.True(flow.Briefing(false, At(559)));
        Assert.False(flow.Briefing(false, At(560)));
    }

    [Fact]
    public void A_connect_that_came_and_closed_before_loading_was_done_leaves_the_briefing_a_minute_from_there()
    {
        var flow = Held();
        flow.RaiseClient(true, At(42));
        flow.Network(null, true, "XAMPLE1", At(44));
        Assert.Equal("seen", flow.StateOf(AskId.Connect));
        Assert.False(flow.Briefing(false, At(45)));
        flow.Sample(Loaded(), true, At(100));
        Assert.True(flow.Briefing(false, At(159)));
        Assert.False(flow.Briefing(false, At(160)));
    }

    [Fact]
    public void Disconnect_is_asked_after_ten_minutes_parked_still_connected_and_closed_by_leaving()
    {
        // No plan is needed: ask 8 is judged apart.
        var flow = new PlanFlow(Id, OnVatsim, All, plugins: BuiltIns());
        flow.Parked(At(1000), true, At(1599));
        Assert.Null(flow.StateOf(AskId.Disconnect));
        flow.Parked(At(1000), false, At(1600));
        flow.Parked(null, true, At(1600));
        Assert.Null(flow.StateOf(AskId.Disconnect));
        flow.Parked(At(1000), true, At(1600));
        var asks = flow.Asks();
        Assert.Equal(("disconnect", "current"), (asks[^1].Id, asks[^1].State));
        Assert.All(asks.SkipLast(1), a => Assert.Equal("waiting", a.State));

        flow.Network(null, null, null, At(1610));
        Assert.Equal("open", flow.StateOf(AskId.Disconnect));
        flow.Network(null, false, null, At(1620));
        Assert.Equal(("seen", "Off VATSIM"), (flow.StateOf(AskId.Disconnect)!, flow.Asks()[^1].Fact));

        var offline = new PlanFlow(Id, Typed, All, plugins: SimBriefPlugged.Quiet);
        offline.Parked(At(0), true, At(900));
        Assert.Null(offline.StateOf(AskId.Disconnect));
    }

    [Fact]
    public void An_older_flight_reads_as_it_was_written_also_without_the_networks_plugin()
    {
        PlanFlow Parked(WayPoint.Core.Plugins.PluginRegistry? plugins)
        {
            var flow = new PlanFlow(Id, OnVatsim, All, plugins: plugins);
            flow.Parked(At(1000), true, At(1600));
            flow.Network(null, false, null, At(1620));
            return flow;
        }
        var written = Parked(BuiltIns());
        var rows = written.Rewrite().Select((e, i) => new EventRow(i, e.At, e.Kind, e.Detail, 0)).ToList();
        Assert.Contains(rows, r => r.Detail!.Contains("Off VATSIM"));
        var again = new PlanFlow(Id, OnVatsim, All, plugins: SimBriefPlugged.Quiet);
        again.Restore(written.Record, rows);
        // Parked and off the network, as at each feed after it.
        again.Parked(At(1000), true, At(1700));
        again.Network(null, false, null, At(1720));
        Assert.Equal("Off VATSIM", again.Asks().Single(a => a.Id == "disconnect").Fact);
        // A network that can't be named gets no name of its own in the file.
        var without = Parked(Registries.Start([], _ => { }));
        Assert.Equal(("seen", null), (without.StateOf(AskId.Disconnect)!, without.Asks().Single(a => a.Id == "disconnect").Fact));
        Assert.DoesNotContain(without.Rewrite(), e => e.Detail?.Contains("your network") == true);
    }

    [Fact]
    public void The_network_asks_are_taken_up_again_from_the_events()
    {
        var flow = Held();
        flow.Sample(Loaded(), true, At(50));
        var rows = flow.Rewrite().Select((e, i) => new EventRow(i, e.At, e.Kind, e.Detail, 0)).ToList();

        var again = new PlanFlow(Id, OnVatsim, All, plugins: SimBriefPlugged.Quiet);
        again.Restore(flow.Record, rows);
        Assert.Equal("seen", again.StateOf(AskId.SubmitFiling));
        again.Network(null, true, "XAMPLE1", At(60));
        Assert.Equal("seen", again.StateOf(AskId.Connect));
    }
}
