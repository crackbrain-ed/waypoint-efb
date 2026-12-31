using WayPoint.Tests.Plugins;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class PegasusAskTests
{
    private const string Id = "0123456789abcdef0123";
    private static readonly StartInfo Online = new(Tools.VamsysVatsim, "XEXA", "XEXB", At(0));
    private static readonly string[] WithTracker = [ProgramId.SimBrief, ProgramId.Msfs2024, ProgramId.Gsx, ProgramId.Any2Gsx, ProgramId.Pegasus];
    private static readonly FlightPick Pick = new("X-EXMP", "XTWN", null, At(3600));

    private static TrackerRead Read(bool readable, params TrackerSign[] signs) => new(readable, signs);
    private static AskView Ask(PlanFlow flow, string id, bool off = false) => flow.Asks(off).Single(a => a.Id == id);

    /// <summary>Booked, and the aircraft loaded: "Start the flight in Pegasus" is open.</summary>
    private static PlanFlow Ready(IReadOnlyList<string>? tools = null)
    {
        var flow = new PlanFlow(Id, Online, tools ?? WithTracker, Pick, plugins: BuiltIns());
        flow.Read(Plans.Read("vamsys.json", "unused"), At(40));
        flow.Skip(AskId.LoadAtOrigin, At(41));
        return flow;
    }

    [Fact]
    public void Booking_raises_refresh_and_loading_raises_start()
    {
        var flow = new PlanFlow(Id, Online, WithTracker, Pick, plugins: SimBriefPlugged.QuietWithTracker);
        flow.Read(Plans.Read("vamsys.json", "unused"), At(40));
        Assert.Equal(("open", "done", true), (flow.StateOf(AskId.TrackerRefresh), Ask(flow, "refreshPegasus").Kind, Ask(flow, "refreshPegasus").CanDone));
        Assert.Null(flow.StateOf(AskId.TrackerStart));
        flow.Skip(AskId.LoadAtOrigin, At(41));
        Assert.Equal("open", flow.StateOf(AskId.TrackerStart));
        Assert.Equal("Start the flight in Pegasus", Ask(flow, "startPegasus").Title);
        Assert.True(Ask(flow, "startPegasus").CanDone);
    }

    private static TrackerWords Words(bool holds = false) => new(true, holds);

    private static PlanFlow OnStand()
    {
        var flow = Ready();
        flow.Tracker(Read(true, TrackerSign.TrackingStarted), false, At(50));
        flow.OnStand(At(60));
        return flow;
    }

    [Fact]
    public void With_the_setting_off_no_word_changes_and_with_it_on_only_what_is_no_longer_true_goes()
    {
        var flow = OnStand();
        var off = flow.Asks().Select(a => a.Line).ToList();
        Assert.Contains("Press Complete Flight, then Submit there. wayPoint never sends it for you.", off);
        Assert.Contains("Press Next, then Start Flight there.", off);

        flow.Handling = Words();
        Assert.Equal(("Complete the flight in Pegasus", "Press Complete Flight, then Submit there."),
            (Ask(flow, "completePegasus").Title, Ask(flow, "completePegasus").Line));
        Assert.Equal("Press Next, then Start Flight there.", Ask(flow, "startPegasus").Line);

        flow.Handling = Words() with { Complete = new(null, "a line", LeftTo.Pilot) };
        Assert.Equal(("Complete the flight in Pegasus", "a line", (string?)null),
            (Ask(flow, "completePegasus").Title, Ask(flow, "completePegasus").Line, Ask(flow, "completePegasus").Window));
    }

    [Fact]
    public void The_sending_line_closes_nothing_while_wayPoints_own_submit_waits()
    {
        var flow = OnStand();
        flow.Handling = Words(holds: true);
        flow.Tracker(Read(true, TrackerSign.ReportSending), true, At(70));
        flow.OnStand(At(71));
        flow.OnStand(At(500));
        Assert.Equal("open", flow.StateOf(AskId.TrackerComplete));
        flow.CloseHandled(AskId.TrackerComplete, "Pegasus sent your report", At(501));
        Assert.Equal(("seen", "Pegasus sent your report"), (flow.StateOf(AskId.TrackerComplete), Ask(flow, "completePegasus").Fact));
    }

    [Fact]
    public void The_log_facts_count_and_completed_holds_only_until_the_next_line()
    {
        var flow = Ready();
        flow.Tracker(Read(true, TrackerSign.Completed), false, At(50));
        Assert.False(flow.Log.Completed);
        flow.Tracker(Read(true, TrackerSign.TrackingStarted, TrackerSign.StartFailed, TrackerSign.Completed), true, At(51));
        Assert.Equal((true, true, 1, 0, 1), (flow.Log.Readable, flow.Log.Completed, flow.Log.Tracked, flow.Log.Sent, flow.Log.StartsFailed));
        flow.Tracker(Read(true, TrackerSign.ReportSending), true, At(52));
        Assert.True(flow.Log.Completed);
        flow.Tracker(Read(true, TrackerSign.Flying), true, At(53));
        Assert.Equal((false, 1), (flow.Log.Completed, flow.Log.Sent));
    }

    [Fact]
    public void A_press_is_an_event_that_a_restored_flow_reads_back()
    {
        var flow = Ready();
        var effects = flow.PressTracker(TrackerStep.Refresh, At(50));
        Assert.Equal(EventKind.TrackerPressed, Assert.Single(effects.Events).Kind);
        Assert.Contains("\"step\":\"refresh\"", effects.Events[0].Detail);
        var restored = new PlanFlow(Id, Online, WithTracker, Pick, plugins: SimBriefPlugged.QuietWithTracker);
        restored.Restore(null, effects.Events.Select((e, i) => new EventRow(i, e.At, e.Kind, e.Detail, 0)).ToList());
        Assert.Equal((true, false), (restored.TrackerPressed(TrackerStep.Refresh), restored.TrackerPressed(TrackerStep.Start)));
        Assert.Contains(restored.Rewrite(), e => e.Kind == EventKind.TrackerPressed);
    }

    [Fact]
    public void Without_pegasus_there_are_none()
    {
        var flow = Ready([ProgramId.SimBrief, ProgramId.Msfs2024]);
        Assert.DoesNotContain(flow.Asks(), a => a.Id.EndsWith("Pegasus"));
        flow.Tracker(Read(true, TrackerSign.TrackingStarted), false, At(50));
        flow.OnStand(At(60));
        Assert.DoesNotContain(flow.Asks(), a => a.Id.EndsWith("Pegasus"));
    }

    [Fact]
    public void The_kind_follows_whether_the_log_is_readable()
    {
        var flow = Ready();
        Assert.Equal("done", Ask(flow, "startPegasus").Kind);
        flow.Tracker(Read(true), false, At(50));
        Assert.Equal("seen", Ask(flow, "startPegasus").Kind);
        flow.Tracker(Read(false), false, At(51));
        Assert.Equal(("done", true), (Ask(flow, "startPegasus").Kind, Ask(flow, "startPegasus").CanDone));
        Assert.Equal("done", Ask(flow, "refreshPegasus").Kind);
    }

    [Theory]
    [InlineData(TrackerSign.TrackingStarted)]
    [InlineData(TrackerSign.OnGround)]
    public void A_tracking_line_closes_the_start_ask(TrackerSign sign)
    {
        var flow = Ready();
        var effects = flow.Tracker(Read(true, sign), false, At(50));
        Assert.Equal("seen", flow.StateOf(AskId.TrackerStart));
        Assert.Equal("Tracking started in Pegasus", Ask(flow, "startPegasus").Fact);
        Assert.Contains(effects.Events, e => e.Kind == EventKind.AskSeen);
    }

    [Fact]
    public void A_phase_from_takeoff_counts_only_once_the_flight_has_moved()
    {
        var flow = Ready();
        flow.Tracker(Read(true, TrackerSign.Flying), false, At(50));
        Assert.Equal("open", flow.StateOf(AskId.TrackerStart));
        flow.Tracker(Read(true, TrackerSign.Flying), true, At(51));
        Assert.Equal("seen", flow.StateOf(AskId.TrackerStart));
    }

    [Fact]
    public void A_sign_before_its_ask_is_latched_and_closes_it_when_raised()
    {
        var flow = new PlanFlow(Id, Online, WithTracker, Pick, plugins: SimBriefPlugged.QuietWithTracker);
        flow.Read(Plans.Read("vamsys.json", "unused"), At(40));
        flow.Tracker(Read(true, TrackerSign.TrackingStarted), false, At(45));
        flow.Skip(AskId.LoadAtOrigin, At(46));
        Assert.Equal("seen", flow.StateOf(AskId.TrackerStart));
    }

    [Fact]
    public void Lines_of_the_flight_before_close_nothing()
    {
        var flow = Ready();
        flow.Tracker(Read(true, TrackerSign.TrackingStarted), false, At(50));
        var other = new PlanFlow(Id, Online, WithTracker, Pick, plugins: BuiltIns());
        other.Tracker(Read(true, TrackerSign.TrackingStarted, TrackerSign.Completed), false, At(30));
        other.Read(Plans.Read("vamsys.json", "unused"), At(40));
        other.Skip(AskId.LoadAtOrigin, At(41));
        Assert.Equal("open", other.StateOf(AskId.TrackerStart));
        // A report line of the flight before is dropped too, and clears a tracking line seen before it.
        var third = new PlanFlow(Id, Online, WithTracker, Pick, plugins: BuiltIns());
        third.Tracker(Read(true, TrackerSign.TrackingStarted, TrackerSign.ReportSending), false, At(30));
        third.Read(Plans.Read("vamsys.json", "unused"), At(40));
        third.Skip(AskId.LoadAtOrigin, At(41));
        Assert.Equal("open", third.StateOf(AskId.TrackerStart));
        third.OnStand(At(100));
        Assert.Equal("open", third.StateOf(AskId.TrackerComplete));
    }

    [Fact]
    public void A_gone_sim_clears_a_latched_tracking_sign_but_never_reopens()
    {
        var flow = new PlanFlow(Id, Online, WithTracker, Pick, plugins: SimBriefPlugged.QuietWithTracker);
        flow.Read(Plans.Read("vamsys.json", "unused"), At(40));
        flow.Tracker(Read(true, TrackerSign.TrackingStarted), false, At(45));
        flow.SimGone();
        flow.Skip(AskId.LoadAtOrigin, At(46));
        Assert.Equal("open", flow.StateOf(AskId.TrackerStart));
        var closed = Ready();
        closed.Tracker(Read(true, TrackerSign.TrackingStarted), false, At(50));
        closed.SimGone();
        Assert.Equal("seen", closed.StateOf(AskId.TrackerStart));
    }

    [Fact]
    public void Completed_is_not_the_report()
    {
        var flow = Ready();
        flow.Tracker(Read(true, TrackerSign.TrackingStarted), false, At(50));
        flow.OnStand(At(3000));
        Assert.Equal("open", flow.StateOf(AskId.TrackerComplete));
        flow.Tracker(Read(true, TrackerSign.Completed), true, At(3001));
        Assert.Equal("open", flow.StateOf(AskId.TrackerComplete));
        flow.Tracker(Read(true, TrackerSign.ReportSending), true, At(3100));
        Assert.Equal(("seen", "Pegasus started sending your report"), (flow.StateOf(AskId.TrackerComplete), Ask(flow, "completePegasus").Fact));
    }

    [Fact]
    public void Complete_is_raised_only_when_start_was_raised_and_not_skipped()
    {
        var skipped = Ready();
        skipped.Skip(AskId.TrackerStart, At(60));
        skipped.OnStand(At(3000));
        Assert.Null(skipped.StateOf(AskId.TrackerComplete));
        // Left out, and the log shows the flight tracked all the same: its report is asked about.
        foreach (var signs in new TrackerSign[][] { [TrackerSign.TrackingStarted], [TrackerSign.Flying], [TrackerSign.Completed] })
        {
            var tracked = Ready();
            tracked.Skip(AskId.TrackerStart, At(60));
            if (signs[0] == TrackerSign.Completed) tracked.OnStand(At(3000));
            tracked.Tracker(Read(true, signs), true, At(3000));
            tracked.OnStand(At(3001));
            Assert.Equal(("open", true), (tracked.StateOf(AskId.TrackerComplete), tracked.StartLeftOut));
        }
        var never = new PlanFlow(Id, Online, WithTracker, Pick, plugins: SimBriefPlugged.QuietWithTracker);
        never.OnStand(At(3000));
        Assert.Null(never.StateOf(AskId.TrackerComplete));
        var done = Ready();
        done.OnStand(At(3000));
        Assert.True(Ask(done, "completePegasus").CanDone);
        Assert.Equal(CommandResult.Ok, done.Done(AskId.TrackerComplete, At(3001)).Result);
    }

    [Fact]
    public void Amber_takes_the_bar_off_blocks()
    {
        var later = new PlanFlow(Id, Online with { Scenario = Tools.VamsysOffline }, WithTracker, Pick, plugins: SimBriefPlugged.QuietWithTracker);
        later.Read(Plans.Read("vamsys.json", "unused"), At(40));
        later.Skip(AskId.LoadAtOrigin, At(41));
        // The refresh ask is first in line before off blocks; off blocks the amber one passes it.
        Assert.Equal("current", Ask(later, "refreshPegasus").State);
        var amber = Ask(later, "startPegasus", true);
        Assert.Equal(("current", true, "wayPoint needs you: start the flight in Pegasus now, or press Done if it is tracking."), (amber.State, amber.Amber, amber.Line));
        Assert.Equal("waiting", Ask(later, "refreshPegasus", true).State);
    }

    private const string Doubted = "Pegasus hasn't started the flight. Start it there, or press Done again to close this.";

    [Fact]
    public void A_hidden_window_offers_open_pegasus_and_nothing_else_does()
    {
        var flow = Ready();
        flow.Handling = Words() with { Start = new(null, "Pegasus is running, but its window is hidden.", LeftTo.Pilot) { Hidden = true } };
        Assert.Equal(("Pegasus is running, but its window is hidden.", "Open Pegasus"), (Ask(flow, "startPegasus").Line, Ask(flow, "startPegasus").Open));
        flow.Handling = Words() with { Start = new(null, "a line", LeftTo.Pilot) };
        Assert.Null(Ask(flow, "startPegasus").Open);
    }

    [Fact]
    public void The_first_done_without_tracking_is_doubted_and_the_second_closes()
    {
        var flow = Ready();
        flow.Tracker(Read(true), false, At(50));
        var (result, effects) = flow.Done(AskId.TrackerStart, At(60));
        Assert.Equal((CommandResult.Ok, 0, "open", Doubted), (result, effects.Events.Count, flow.StateOf(AskId.TrackerStart), Ask(flow, "startPegasus").Line));
        // It wins over what the pilot is asked to press and over amber, never over a press, work under way or another booking.
        flow.Handling = Words() with { Start = new(null, "a line", LeftTo.Pilot) };
        Assert.Equal(Doubted, Ask(flow, "startPegasus", true).Line);
        foreach (var own in new TrackerOwnWords[] { new(null, "a line", LeftTo.Pilot) { Works = true }, new(null, "a line", LeftTo.Pilot) { LookFirst = true } })
        {
            flow.Handling = Words() with { Start = own };
            Assert.Equal(("a line", true), (Ask(flow, "startPegasus", true).Line, Ask(flow, "startPegasus", true).Amber));
        }
        Assert.Equal(CommandResult.Ok, flow.Done(AskId.TrackerStart, At(61)).Result);
        Assert.Equal("done", flow.StateOf(AskId.TrackerStart));
    }

    [Theory]
    [InlineData("skip")]
    [InlineData("unreadable")]
    [InlineData("refresh")]
    public void Not_this_time_an_unreadable_log_and_the_refresh_ask_close_at_once(string how)
    {
        var flow = Ready();
        flow.Tracker(Read(how != "unreadable"), false, At(50));
        var ask = how == "refresh" ? AskId.TrackerRefresh : AskId.TrackerStart;
        if (how == "skip") flow.Skip(ask, At(60)); else flow.Done(ask, At(60));
        Assert.NotEqual("open", flow.StateOf(ask));
    }

    [Fact]
    public void Tracking_closes_a_doubted_ask()
    {
        var flow = Ready();
        flow.Tracker(Read(true), false, At(50));
        flow.Done(AskId.TrackerStart, At(60));
        flow.Tracker(Read(true, TrackerSign.TrackingStarted), false, At(70));
        Assert.Equal("seen", flow.StateOf(AskId.TrackerStart));
    }

    [Fact]
    public void Until_pegasus_tracks_it_is_said_that_the_flight_has_not_started()
    {
        var flow = Ready();
        string? Said(bool off = false) => flow.TrackerNotStarted(flow.Asks(off));
        flow.Handling = Words();
        // The log can't be read: nothing is claimed.
        Assert.Null(Said());
        flow.Tracker(Read(true), false, At(50));
        Assert.Equal("Pegasus hasn't started the flight. Refresh Pegasus: your booking is ready.", Said());
        // The title says all: the bar has nothing else to say it with.
        flow.Handling = Words() with { Refresh = new("wayPoint refreshes Pegasus", "", LeftTo.WayPoint) { Works = true } };
        Assert.Equal("Pegasus hasn't started the flight. wayPoint refreshes Pegasus.", Said());
        flow.Handling = Words();
        Assert.Equal("Pegasus hasn't started the flight. wayPoint needs you: start the flight in Pegasus now, or press Done if it is tracking.", Said(true));
        flow.Done(AskId.TrackerRefresh, At(51));
        flow.Done(AskId.TrackerStart, At(52));
        Assert.Equal(Doubted, Said());
        flow.Done(AskId.TrackerStart, At(53));
        Assert.Equal("Pegasus hasn't started the flight. wayPoint needs you: start the flight in Pegasus.", Said());
        // A start of wayPoint's may be under way.
        flow.PressTracker(TrackerStep.Start, At(54));
        Assert.Equal("Pegasus hasn't started the flight. Look in Pegasus first.", Said());
        flow.Handling = null;
        Assert.Null(Said());
        flow.Handling = Words();
        flow.Tracker(Read(true, TrackerSign.TrackingStarted), false, At(60));
        Assert.Null(Said());

        // Gone on without the tracker nothing is asked of it any more.
        var without = Ready();
        without.Tracker(Read(true), false, At(50));
        Assert.Equal(CommandResult.Ok, without.WithoutTracker(AskId.TrackerRefresh, At(51)).Result);
        without.Handling = Words();
        Assert.Null(without.TrackerNotStarted(without.Asks()));
    }

    [Fact]
    public void Two_asks_on_stand()
    {
        var flow = Ready();
        flow.Parked(At(100), true, At(100 + 700));
        flow.OnStand(At(900));
        var views = flow.Asks();
        Assert.Equal("current", views.Single(a => a.Id == "completePegasus").State);
        Assert.Equal("waiting", views.Single(a => a.Id == "disconnect").State);
        Assert.Single(views, a => a.State == "current");
    }

    [Theory]
    [InlineData(TrackerSign.TrackingStarted, false)]
    [InlineData(TrackerSign.OnGround, false)]
    [InlineData(TrackerSign.Flying, true)]
    public void A_late_report_of_the_flight_before_does_not_close_this_one(TrackerSign next, bool moved)
    {
        var flow = Ready();
        flow.Tracker(Read(true, TrackerSign.ReportSending), true, At(50));
        flow.Tracker(Read(true, next), moved, At(60));
        flow.OnStand(At(3000));
        Assert.Equal("open", flow.StateOf(AskId.TrackerComplete));
    }

    [Fact]
    public void A_report_and_the_next_tracking_line_in_one_read_still_close_it()
    {
        var flow = Ready();
        flow.Tracker(Read(true, TrackerSign.TrackingStarted), false, At(50));
        flow.OnStand(At(3000));
        flow.Tracker(Read(true, TrackerSign.ReportSending, TrackerSign.TrackingStarted, TrackerSign.OnGround), true, At(3100));
        Assert.Equal("seen", flow.StateOf(AskId.TrackerComplete));
    }
}
