using System.Collections.Immutable;
using System.Text.Json.Nodes;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Tracking;
using WayPoint.Tests.Plugins;
using static WayPoint.Tests.StageSnapshotTests;

namespace WayPoint.Tests;

public sealed class SequenceTableTests
{
    private static List<string> Wrong(IEnumerable<SequenceRow> rows) => [.. rows.SelectMany(row =>
    {
        List<string> wrong = [];
        wrong.AddRange(Enum.GetValues<StepId>().Where(s => s != StepId.Recording && row[s] == SequenceWord.Do).Select(s => $"{row.Case} does {s} by itself: only the recording may go on without a press"));
        foreach (var step in Enum.GetValues<StepId>().Where(s => row[s] == SequenceWord.Do))
        {
            if (StepTable.Once(step)) wrong.Add($"{row.Case} does {step} by itself, which can't be undone");
            wrong.AddRange(row.First.Concat(row.Then).Where(s => SequenceTable.Never(s, step)).Select(s => $"{row.Case} does {step} by itself, never in {s}"));
        }
        if (row.First.Count == 0) wrong.Add($"{row.Case} begins with nothing");
        if (row.Ends.Count == 0) wrong.Add($"{row.Case} has no end");
        // A step that is open is "needs you" with nobody at it.
        wrong.AddRange(row.Ends.Where(e => StepTable.Of(e.Step, e.State)?.At is not (StepAt.Done or StepAt.DoneByHand or StepAt.NeedsYou))
            .Select(e => $"{row.Case} ends with {e.Step} at {e.State}"));
        return wrong;
    })];

    [Fact]
    public void Every_case_has_a_row_that_does_nothing_it_must_not_and_comes_to_an_end()
    {
        Assert.Equal(Enum.GetValues<SequenceCase>(), SequenceTable.Rows.Select(r => r.Case).Order());
        Assert.All(Enum.GetValues<Sequence>(), s => Assert.True(SequenceTable.Never(s, StepId.TrackerStart), $"{s} may start the tracker"));
        Assert.Equal([], Wrong(SequenceTable.Rows));
    }

    [Fact]
    public void Nothing_offers_to_start_a_flight_that_is_in_the_air()
    {
        foreach (var what in new[] { SequenceCase.TrackerGoneInFlight, SequenceCase.SimGoneInFlight, SequenceCase.RestartedInFlight, SequenceCase.AllGoneInFlight })
            Assert.True(SequenceTable.Of(what)[StepId.TrackerStart] is SequenceWord.Leave or SequenceWord.Look, $"{what}");
        Assert.Equal(SequenceWord.Ask, SequenceTable.Of(SequenceCase.TrackerGoneInFlight)[StepId.Program]);
    }

    [Fact]
    public void After_the_sim_is_gone_the_client_waits_for_a_press()
    {
        Assert.Equal(SequenceWord.Ask, SequenceTable.Of(SequenceCase.SimGoneInFlight)[StepId.Disconnect]);
        Assert.Equal(SequenceWord.Ask, SequenceTable.Of(SequenceCase.SimGoneAtGate)[StepId.Connect]);
    }

    [Fact]
    public void A_tracker_that_goes_after_a_flight_was_resumed_is_named_also_in_the_run_that_resumed_it()
    {
        using var drive = State("vamsys-pegasus-start").Pegasus(TrackerSign.TrackingStarted).On(1450).Restart();
        Assert.Equal(SequenceCase.RestartedInFlight, drive.Session.SequenceNow()?.Case);
        drive.Resume().Connect().On(1500);
        Assert.Null(drive.Session.SequenceNow());
        drive.Session.ToolsSeen(Support.Programs.All.ToDictionary(t => t, t => (bool?)(t != "pegasus")));
        Assert.Equal(SequenceCase.TrackerGoneInFlight, drive.Session.SequenceNow()?.Case);
    }

    [Fact]
    public void Another_flight_loaded_in_a_running_sim_is_no_sim_that_is_gone()
    {
        using var drive = State("cruise");
        drive.Session.Handle(new SimFlightLoaded(drive.Snapshot.Now, false, false));
        Assert.Equal(FlightStatus.Interrupted, drive.Snapshot.Flight!.Status);
        Assert.Equal(SequenceCase.RestartedInFlight, drive.Session.SequenceNow()?.Case);
        drive.Close();
        Assert.Equal(SequenceCase.SimGoneInFlight, drive.Session.SequenceNow()?.Case);
    }

    [Fact]
    public void A_row_that_breaks_the_rules_is_found()
    {
        static SequenceRow Does(SequenceCase what, StepId step) => SequenceTable.Of(what) is var row
            ? row with { Words = row.Words.ToImmutableDictionary().SetItem(step, SequenceWord.Do) } : row;
        static SequenceRow Ends(params SequenceEnd[] ends) => SequenceTable.Of(SequenceCase.Returned) with { Ends = ends };

        Assert.All(Enum.GetValues<StepId>().Where(StepTable.Once),
            step => Assert.Contains($"NextAfterAnEnd does {step} by itself, which can't be undone", Wrong([Does(SequenceCase.NextAfterAnEnd, step)])));
        Assert.All(Enum.GetValues<SequenceCase>().SelectMany(what => Enum.GetValues<StepId>().Where(s => s != StepId.Recording).Select(step => (what, step))),
            on => Assert.Contains($"{on.what} does {on.step} by itself: only the recording may go on without a press", Wrong([Does(on.what, on.step)])));
        Assert.Contains("Returned does Disconnect by itself, never in HoldTheEnd", Wrong([Does(SequenceCase.Returned, StepId.Disconnect)]));
        Assert.Contains("SimGoneAtGate does ClosePrograms by itself, never in KeepAtTheGate", Wrong([Does(SequenceCase.SimGoneAtGate, StepId.ClosePrograms)]));
        Assert.Equal(["Returned has no end"], Wrong([Ends()]));
        Assert.Equal(["Returned ends with EndQuestion at NotAsPlanned"], Wrong([Ends(new SequenceEnd(StepId.EndQuestion, StepCase.NotAsPlanned))]));
    }

    /// <summary>A booked flight that has begun in the tracker, and the tracker's program is gone.</summary>
    private static Drive TrackerGone(int at)
    {
        var drive = State("vamsys-pegasus-start").Pegasus(TrackerSign.TrackingStarted).On(at);
        drive.Session.ToolsSeen(Support.Programs.All.ToDictionary(t => t, t => (bool?)(t != "pegasus")));
        return drive;
    }

    /// <summary>The example flight, which parks at the plan's own destination, flown on a plan with other airports.</summary>
    private static Drive Landed(double from, double to)
    {
        var drive = State("vamsys-book-offline");
        var id = drive.Session.FlightId!;
        var json = JsonNode.Parse(Plans.Read("vamsys.json", SimBriefAddress.StaticId(id)).Raw)!;
        (json["origin"]!["pos_long"], json["destination"]!["pos_long"]) = (Text(from), Text(to));
        var raw = json.ToJsonString();
        drive.Session.PlanArrived(drive.Session.TakeWantedRead() ?? drive.Session.PlanRead(id, ReadReason.MadeThePlan).Ticket!, new PlanAnswer.Got(SimBriefPlugged.Plan(raw), raw), drive.Snapshot.Now);
        return drive.Play(2860);
        static string Text(double value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public void The_flight_held_has_the_row_of_what_happened_to_it()
    {
        static void Has(SequenceCase? what, Drive drive)
        {
            using (drive) Assert.Equal(what, drive.Session.SequenceNow()?.Case);
        }
        Has(null, new Drive());
        Has(null, State("started-sim-off"));
        Has(null, State("cruise"));
        Has(null, State("on-stand"));
        Has(null, State("vamsys-complete"));
        Has(null, State("starting-tools"));
        Has(null, new Drive().Play(60).Close());

        Has(SequenceCase.SimGoneAtGate, State("starting-tools").Close());
        Has(SequenceCase.SimGoneAtGate, State("prepare").Close());
        Has(SequenceCase.SimGoneInFlight, State("interrupted-sim-closed"));
        Has(SequenceCase.SimGoneInFlight, State("resume-waiting"));
        Has(SequenceCase.RestartedAtGate, State("starting-tools").Restart());
        Has(SequenceCase.RestartedAtGate, State("starting-tools").Back(WayPoint.Core.Setup.ProgramList.Sim));
        Has(SequenceCase.AllGoneAtGate, State("starting-tools").Back());
        Has(SequenceCase.RestartedInFlight, State("interrupted-restart"));
        Has(SequenceCase.AllGoneInFlight, State("cruise").Back());
        Has(SequenceCase.TrackerGoneInFlight, TrackerGone(1450));
        Has(SequenceCase.TrackerGoneAtGate, TrackerGone(40));
        Has(SequenceCase.Returned, Landed(from: -20.965, to: -15));
        Has(SequenceCase.Diverted, Landed(from: -25, to: -15));
    }
}
