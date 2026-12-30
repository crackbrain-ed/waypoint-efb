using WayPoint.Core.Network;
using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.NetworkClient;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public abstract partial class PlanSessionSetUp
{
    protected sealed class NotTold : IFilingJobTold
    {
        public void Step(FilingStep step) { }
        public Task<bool> MayPressAsync() => Task.FromResult(false);
        public bool SwitchedOn => false;
        public void NoWindow() { }
    }

    protected static readonly NetworkPilot NoPlan = Pilot() with { Plan = null };
    protected readonly List<VPilotCommand> _asked = [];
    protected readonly List<FilingJob> _jobs = [];
    protected VPilotState _plugin = Connected;
    protected double _feet = 25000;
    /// <summary>The logon every entry of the pilot has from here on; null while the network tells none.</summary>
    protected DateTimeOffset? _since;

    protected string? Step => Flight(_t).Away?.Step;
    protected CommandResult Press(AwayPress press) => _session.PressAway(_session.FlightId!, press, At(_t));
    protected string[] Told => [.. (Flight(_t).Alerts ?? []).Where(a => a.Kind == ToastKind.Away).Select(a => a.Title)];

    protected NetworkPilot? Dated(NetworkPilot? pilot) => pilot is null ? null : pilot with { Since = pilot.Since ?? _since };

    /// <summary>One second as the worker runs it: the sim, a turn of vPilot, and the filing's look.</summary>
    protected void Second(int seconds = 1)
    {
        for (var i = 0; i < seconds; i++)
        {
            Go(1, t => Air(_feet, t));
            Turn();
        }
    }

    protected void Turn()
    {
        if (_session.ClientTurn(At(_t), TimeSpan.FromSeconds(_t), true, _plugin)?.Command is { } command) _asked.Add(command);
        if (_session.FilingDue(new NotTold(), At(_t)) is { } job) _jobs.Add(job);
    }

    protected void Cruise(bool files = true, params string[] online)
    {
        Online();
        _setup = _setup with { ConnectForMe = true, FileForMe = files };
        Feed(Pilot());
        VPilot(Connected);
        Taxi();
        var from = _t;
        Go(720, t => Air(500 + (t - from) * 34, t));
        Go(300, t => Air(25000, t));
        Assert.Equal(FlightStage.Cruise, At_(_t).Stage.Id);
        Feed(Pilot(), online);
        Second(16);
        Feed(Pilot(), online);
        Second();
    }

    protected void Leave()
    {
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Leave));
        Turn();
        Assert.Equal(new VPilotCommand(false), Assert.Single(_asked));
        _plugin = Off;
        Second();
        Assert.Equal("away", Step);
        _asked.Clear();
    }

    /// <summary>Back, nobody online here, and vPilot connects.</summary>
    protected void Return()
    {
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Back));
        Second();
        Assert.Equal("checking", Step);
        Feed(null);
        Second();
        Assert.Equal(new VPilotCommand(true, "XAMPLE1", "XTWN"), Assert.Single(_asked));
        Assert.Equal("connecting", Step);
        _plugin = Connected;
        Second();
        Assert.Equal("lookingForPlan", Step);
    }

    protected void Feeds(NetworkPilot? pilot, int count = 2)
    {
        for (var i = 0; i < count; i++)
        {
            Second(15);
            Feed(pilot);
            Second();
        }
    }
}

/// <summary>"Step away" and "I'm back", by the session.</summary>
public sealed class PlanSessionAwayTests : PlanSessionSetUp
{
    [Fact]
    public void Away_and_back_with_the_same_plan_files_nothing()
    {
        _since = At(0);
        Cruise();
        Assert.True(Flight(_t).CanStepAway);
        Leave();
        var away = Flight(_t).Away!;
        Assert.True(away.Offline);
        Assert.False(Flight(_t).CanStepAway);
        Feeds(null, 1);
        Assert.Null(Flight(_t).OffSince);
        Return();
        Assert.True(At(_t) - away.Since < TimeSpan.FromSeconds(30));
        _since = At(_t);
        Feeds(Pilot(), 1);
        Assert.Equal(("back", "4021"), (Step, Flight(_t).Away!.Squawk));
        Assert.True(Flight(_t).Away!.Attached);
        Assert.Equal([], Flight(_t).Away!.Online!);
        Second(120);
        Assert.Null(Flight(_t).Away);
        Assert.Empty(_jobs);
        Assert.Single(_asked);
        Feed(Pilot());
        Second();
        Assert.True(Flight(_t).CanStepAway);
    }

    /// <summary>The network's data still lists the connection before, or the logon proves nothing.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 0)]
    [InlineData(null, 5)]
    [InlineData(0, null)]
    public void An_entry_with_the_logon_of_before_is_not_believed_before_the_wait_is_over(int? before, int? after)
    {
        _since = before is { } b ? At(b) : null;
        Cruise();
        Leave();
        var gone = Flight(_t).Away!.Since;
        Return();
        _since = after is { } a ? At(a) : null;
        while (At(_t + 15) - gone < AwayRule.FeedLag)
        {
            Feeds(Pilot(), 1);
            Assert.Equal("lookingForPlan", Step);
        }
        Feeds(Pilot(), 1);
        Assert.Equal("back", Step);
    }

    /// <summary>Only the network's own two times are compared, never one with this PC's clock.</summary>
    [Theory]
    [InlineData(-600)]
    [InlineData(600)]
    public void The_PC_s_clock_ahead_or_behind_changes_nothing(int seconds)
    {
        _since = At(seconds);
        Cruise();
        Leave();
        Return();
        Feeds(Pilot(), 1);
        Assert.Equal("lookingForPlan", Step);
        _since = At(_t + seconds);
        Feeds(Pilot(), 1);
        Assert.Equal("back", Step);
    }

    /// <summary>Without the client's word a later logon shows the connection sooner, and files nothing sooner.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Connected_by_hand_without_the_plugin_a_missing_plan_is_filed_no_sooner(bool told)
    {
        if (told) _since = At(0);
        Cruise();
        Leave();
        _plugin = new VPilotState.None();
        Feeds(null, 1);
        if (told) _since = At(_t);
        Feeds(NoPlan, 1);
        Assert.Equal(told ? "lookingForPlan" : "away", Step);
        var lists = 1;
        for (; _jobs.Count == 0 && lists < 20; lists++) Feeds(NoPlan, 1);
        Assert.Equal(9, lists);
    }

    /// <summary>What this return filed before the restore may not show yet.</summary>
    [Fact]
    public void After_a_restored_backup_a_missing_plan_is_filed_again_only_once_the_network_would_show_it()
    {
        OnTheProgramsFile();
        var store = System.Reflection.DispatchProxy.Create<IFlightStore, FilingStopTests.Unreadable>();
        (((FilingStopTests.Unreadable)store).Inner, ((FilingStopTests.Unreadable)store).What) = (_store, nameof(IFlightStore.LoadSince));
        _session = New(store);
        Cruise();
        Leave();
        var restored = _t;
        FlightStore.MarkFromBackup(_folder.Db, At(restored));
        ((FilingStopTests.Unreadable)store).Fails = false;
        Return();
        for (var lists = 0; _jobs.Count == 0 && lists < 20; lists++) Feeds(NoPlan, 1);
        Assert.Single(_jobs);
        Assert.InRange(_t - restored, 180, 220);
    }

    [Fact]
    public void After_a_second_end_nobody_asked_for_its_entry_is_not_the_third_connection_s()
    {
        _since = At(0);
        Cruise();
        Drop();
        Reconnect();
        _since = At(_t);
        Feeds(NoPlan, 1);
        Drop();
        Assert.Equal(("away", true), (Step, Away!.Unasked));
        _plugin = Connected;
        Second();
        Feeds(Pilot(), 1);
        Assert.Equal("lookingForPlan", Step);
    }

    [Fact]
    public void A_controller_here_is_asked_about_first_and_stay_connected_asks_vPilot_nothing()
    {
        Cruise(true, "SUEO_FSS");
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Leave));
        Assert.Equal(("askLeave", "SUEO_FSS"), (Step, Flight(_t).Away!.Here!.Callsign));
        Second(3);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Stay));
        Second(3);
        Assert.Null(Flight(_t).Away);
        Assert.Empty(_asked);
        Press(AwayPress.Leave);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Now));
        // Pressed on another device too.
        Assert.Equal(CommandResult.AwayOver, Press(AwayPress.Now));
        Second(2);
        Assert.Single(_asked);
    }

    /// <summary>What sends a notification to Windows too: from the leaving until the connect is asked for.</summary>
    [Fact]
    public void Stepped_away_is_from_the_leaving_until_the_connect_is_asked_for_and_not_while_the_bar_only_asks()
    {
        Cruise(true, "SUEO_FSS");
        Assert.False(Flight(_t).SteppedAway);
        Press(AwayPress.Leave);
        Assert.Equal(("askLeave", false), (Step, Flight(_t).SteppedAway));
        Press(AwayPress.Now);
        Assert.True(Flight(_t).SteppedAway);
        Turn();
        _plugin = Off;
        Second();
        Assert.Equal(("away", true), (Step, Flight(_t).SteppedAway));
        Feeds(null, 10);
        _asked.Clear();
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Back));
        Second();
        // Pressed, and nothing is asked of the client yet.
        Assert.Equal(("checking", true), (Step, Flight(_t).SteppedAway));
        Feed(null);
        Second();
        Assert.Single(_asked);
        Assert.Equal(("connecting", false), (Step, Flight(_t).SteppedAway));
        _plugin = Connected;
        Second();
        Feeds(Pilot(), 1);
        // The bar still says "back" for a while.
        Assert.Equal(("back", false), (Step, Flight(_t).SteppedAway));
    }

    [Fact]
    public void A_connection_that_ended_by_itself_is_not_stepped_away()
    {
        Cruise();
        Drop();
        Assert.Equal((true, false), (Flight(_t).Away!.Unasked, Flight(_t).SteppedAway));
    }

    [Fact]
    public void Without_fresh_data_it_asks_as_it_cant_tell()
    {
        Cruise();
        Second(90);
        Press(AwayPress.Leave);
        Assert.Equal(("askLeave", null), (Step, Flight(_t).Away!.Here));
    }

    /// <summary>An approach without an outline counts by how far its airport is, not by the country in its code.</summary>
    [Theory]
    [InlineData(-34, -25, "askLeave")]
    [InlineData(-35, -40, "leaving")]
    public void An_approach_without_an_outline_is_asked_about_only_near_its_airport(double lat, double lon, string step)
    {
        _directory = AirportDirectoryTests.Read(FormattableString.Invariant($"# example\n# countries\nXA\tExampleland\n# airports\nKQQQ\t\tExample Field\tExampleton\tXA\t{lat}\t{lon}\tS\n"));
        _session = New(_store);
        Cruise(true, "KQQQ_APP");
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Leave));
        Assert.Equal((step, null), (Step, Flight(_t).Away!.Here));
    }

    [Fact]
    public void What_cant_be_saved_is_not_done()
    {
        var store = new FailsOnce(_store);
        _session = New(store);
        Cruise();
        store.Fail = true;
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Leave));
        Turn();
        Assert.Empty(_asked);
        Assert.Equal(("askLeave", true), (Step, Flight(_t).Away!.NotSaved));
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Now));
        Turn();
        Assert.Single(_asked);
    }

    [Fact]
    public void A_disconnect_that_fails_is_the_pilots_and_the_feed_or_the_plugin_sees_it()
    {
        Cruise();
        Press(AwayPress.Leave);
        Turn();
        _session.ClientAnswered(_session.FlightId!, false, VPilotAnswer.Failed);
        Assert.Equal("leaveByHand", Step);
        Second(60);
        Assert.Single(_asked);
        _plugin = new VPilotState.None();
        Feeds(null, 1);
        Assert.Equal("leaveByHand", Step);
        Feeds(null, 1);
        Assert.Equal("away", Step);
    }

    [Fact]
    public void Stay_connected_after_a_failed_disconnect_ends_it()
    {
        Cruise();
        Press(AwayPress.Leave);
        Turn();
        Second(30);
        Assert.Equal("leaveByHand", Step);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Stay));
        Assert.Null(Flight(_t).Away);
        Assert.Null(_store.LoadUnfinished()!.State.Away);
    }

    [Fact]
    public void Nothing_connects_without_a_press_whatever_happens_while_away()
    {
        Cruise();
        Leave();
        Feeds(null, 1);
        Feed(null, "SUEO_FSS");
        Second();
        Assert.Equal(["ATC is online where you are"], Told);
        Feeds(null, 2);
        Go(90, t => Air(25000 - (t % 1000) * 30, t));
        Turn();
        Second(700);
        Assert.Empty(_asked);
        Assert.Equal("away", Step);
    }

    /// <summary>K15b: "I'm back" is decided, and before it is sent another plan is picked or the switch goes off. Nobody asked vPilot.</summary>
    [Theory]
    [InlineData(true, "Stopped. Connect in vPilot with this callsign and type.")]
    [InlineData(false, "wayPoint's plugin isn't in vPilot: connect in vPilot, and see Flows.")]
    public void A_return_taken_back_before_it_was_sent_says_what_stopped_it(bool plan, string line)
    {
        Cruise();
        Leave();
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Back));
        Second();
        Feed(null);
        Second();
        Assert.True(Assert.Single(_asked).Connect);
        var of = _session.PlanNow;
        if (plan) ConnectTakenBackTests.ReplacePlan(_session);
        else _setup = _setup with { ConnectForMe = false };
        Assert.False(_session.StillSends(_session.FlightId!, true, of, At(_t)));
        Assert.Equal(("connectByHand", line), (Step, Flight(_t).Away!.Line));
        Second(60);
        Assert.Equal(("connectByHand", line), (Step, Flight(_t).Away!.Line));
        Assert.Single(_asked);
    }

    [Fact]
    public void A_controller_here_holds_the_return_until_the_pilot_connects()
    {
        Cruise();
        Leave();
        Press(AwayPress.Back);
        Second();
        Feed(null, "SUEO_FSS");
        Second();
        Assert.Equal(("coordinate", "SUEO_FSS"), (Step, Flight(_t).Away!.Here!.Callsign));
        _plugin = new VPilotState.Connected("XAMPLE1_OBS", null);
        Second();
        Assert.Equal(("observer", "XAMPLE1_OBS"), (Step, Flight(_t).Away!.Observer));
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Connect));
        Second();
        Assert.Equal(new VPilotCommand(false), Assert.Single(_asked));
        _plugin = Off;
        Second();
        Assert.Equal([new(false), new(true, "XAMPLE1", "XTWN")], _asked);
    }

    [Fact]
    public void The_bar_names_the_controller_it_is_about_until_the_next_look()
    {
        Cruise();
        Leave();
        _plugin = new VPilotState.Connected("XAMPLE1_OBS", null);
        Press(AwayPress.Back);
        Second();
        Feed(null, "SUEO_FSS");
        Second(15);
        // The feed without the controller is read, and vPilot's turn has not come yet.
        Feed(null);
        Assert.Equal(("observer", "SUEO_FSS", "XAMPLE1_OBS"), (Step, Flight(_t).Away!.Here?.Callsign, Flight(_t).Away!.Observer));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void VPilot_connected_as_another_flight_is_ended_only_by_the_pilots_press(bool ends)
    {
        _since = At(0);
        Cruise();
        Leave();
        _plugin = new VPilotState.Connected("XAMPLE9", "XTWN");
        Press(AwayPress.Back);
        Second();
        // Begun later, and still another flight's.
        Feed(Pilot() with { Callsign = "XAMPLE9", Since = At(_t) });
        Second(2);
        Assert.Equal(("connectedAs", "XAMPLE9"), (Step, Flight(_t).Away!.Observer));
        Assert.Empty(_asked);
        Assert.Equal(CommandResult.Ok, Press(ends ? AwayPress.Connect : AwayPress.Cancel));
        Second(2);
        if (!ends)
        {
            Assert.Equal("away", Step);
            Assert.Empty(_asked);
            return;
        }
        Assert.Equal(new VPilotCommand(false), Assert.Single(_asked));
        _plugin = Off;
        Second();
        Assert.Equal([new(false), new(true, "XAMPLE1", "XTWN")], _asked);
    }

    [Fact]
    public void After_a_refused_connect_the_pilot_may_stay_away_and_is_still_called()
    {
        Cruise();
        Leave();
        Press(AwayPress.Back);
        Feed(null);
        Second();
        _session.ClientAnswered(_session.FlightId!, true, VPilotAnswer.SimNotReady);
        Second(15);
        Feed(null, "SUEO_FSS");
        Second();
        Assert.Equal("connectByHand", Step);
        Assert.Equal(["ATC is online where you are"], Told);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Cancel));
        Second(2);
        Assert.Equal("away", Step);
        Assert.Single(_asked);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Back));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_connect_that_lands_after_Stay_away_is_told_and_files_nothing(bool restart)
    {
        OnTheProgramsFile();
        Cruise();
        Leave();
        Second(150);
        Press(AwayPress.Back);
        Feed(null);
        Second();
        Assert.Equal(("connecting", 1), (Step, _asked.Count));
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Cancel));
        Second();
        Assert.Equal("away", Step);
        if (restart)
        {
            _session.Shutdown(At(_t));
            Reopen();
            Connect(_t);
            Second(3);
            _session.Resume(_session.FlightId!, At(_t));
        }
        _plugin = Connected;
        Second();
        Assert.Contains(Flight(_t).Alerts!, a => a is { Title: "You are on VATSIM again", Connected: true });
        Feeds(NoPlan, 4);
        Assert.Equal("planByHand", Step);
        Assert.Empty(_jobs);
        Assert.Single(_asked);
    }

    [Fact]
    public void Consent_to_end_another_connection_covers_one_return_only()
    {
        Cruise();
        Leave();
        _plugin = new VPilotState.Connected("XAMPLE9", "XTWN");
        Press(AwayPress.Back);
        Second();
        Feed(null, "SUEO_FSS");
        Second(2);
        Assert.Equal("connectedAs", Step);
        Press(AwayPress.Connect);
        Second();
        Assert.Equal("coordinate", Step);
        Second(15);
        Feed(null);
        Second(2);
        Assert.Equal("away", Step);
        Press(AwayPress.Back);
        Second(15);
        Feed(null);
        Second(2);
        Assert.Equal("connectedAs", Step);
        Assert.Empty(_asked);
    }

    [Fact]
    public void A_connection_that_ends_before_the_plan_was_found_is_told_and_the_pilot_may_stay_away()
    {
        _since = At(0);
        Cruise();
        Leave();
        Return();
        // The list still has the first connection when the second one ends.
        Feeds(Pilot(), 1);
        var second = At(_t);
        _plugin = Off;
        Second();
        Assert.Equal(("connectByHand", null, true), (Step, Flight(_t).Away!.Line, Flight(_t).Away!.Offline));
        Assert.NotNull(OffAlert);
        Assert.NotNull(Flight(_t).OffSince);
        Second(40);
        Assert.Null(Flight(_t).Away!.Line);
        Feed(null, "SUEO_FSS");
        Second();
        Assert.Equal(["ATC is online where you are"], Told);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Cancel));
        Second(2);
        Assert.Equal("away", Step);
        Assert.Null(Flight(_t).OffSince);
        Assert.Single(_asked);
        // Now it has the second one, and the pilot is on with a third.
        _plugin = Connected;
        Second();
        _since = second;
        Feeds(Pilot(), 1);
        Assert.Equal("lookingForPlan", Step);
    }

    /// <summary>The second connection was seen: a third one is told from it.</summary>
    [Fact]
    public void A_connection_seen_in_the_return_is_the_one_the_next_is_told_from()
    {
        _since = At(0);
        Cruise();
        Leave();
        Return();
        _since = At(_t);
        Feeds(NoPlan, 1);
        _plugin = Off;
        Second();
        _plugin = Connected;
        Second();
        Feeds(Pilot(), 1);
        Assert.Equal("lookingForPlan", Step);
        _since = At(_t);
        Feeds(Pilot(), 1);
        Assert.Equal("back", Step);
    }

    [Fact]
    public void Connected_again_the_usual_ATC_alerts_come_although_the_plan_is_still_looked_for()
    {
        Cruise(files: false);
        Leave();
        Second(150);
        Return();
        Feeds(NoPlan);
        _session.OpenFilingWindow(_session.FlightId!, true, new NotTold());
        Feeds(NoPlan);
        Second(15);
        Feed(NoPlan, "XEXB_TWR");
        Second();
        Assert.Equal("lookingForPlan", Step);
        Assert.Contains("XEXB_TWR is online", Flight(_t).Alerts!.Select(a => a.Title));
    }

    [Fact]
    public void A_connect_that_cant_be_sent_says_why_at_once()
    {
        Online();
        var connected = new VPilotState.Connected("XAMPLE1", "TOOLONG1");
        (_setup, _plugin) = (_setup with { ConnectForMe = true }, connected);
        Feed(Pilot());
        VPilot(connected);
        Taxi();
        var from = _t;
        Go(720, t => Air(500 + (t - from) * 34, t));
        Go(300, t => Air(25000, t));
        Feed(Pilot());
        Second(16);
        Feed(Pilot());
        Second();
        Leave();
        Press(AwayPress.Back);
        Feed(null);
        Second();
        Assert.Equal(("connectByHand", "wayPoint doesn't know the aircraft type."), (Step, Flight(_t).Away!.Line));
        Second(40);
        Assert.Equal("wayPoint doesn't know the aircraft type.", Flight(_t).Away!.Line);
        Assert.Empty(_asked);
    }

    [Fact]
    public void A_controller_who_leaves_meanwhile_connects_nobody()
    {
        Cruise();
        Leave();
        Press(AwayPress.Back);
        Second();
        Feed(null, "SUEO_FSS");
        Second(15);
        Assert.Equal("coordinate", Step);
        Feed(null);
        Second(3);
        Assert.Equal("away", Step);
        Assert.Empty(_asked);
    }

    [Fact]
    public void A_taken_callsign_stops_the_return_and_Connect_anyway_goes_past_it()
    {
        Cruise();
        Leave();
        Press(AwayPress.Back);
        Second();
        Feed(Pilot() with { Cid = "9000007" });
        Second();
        Assert.Equal("taken", Step);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Connect));
        Second();
        Assert.Single(_asked);
    }

    [Fact]
    public void Stay_away_goes_back_to_away()
    {
        Cruise();
        Leave();
        Press(AwayPress.Back);
        Second(62);
        Assert.Equal("cantTellAtc", Step);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Cancel));
        Second(2);
        Assert.Equal("away", Step);
        Assert.Empty(_asked);
    }

    [Fact]
    public void A_refused_connect_is_the_pilots_and_goes_on_once_connected()
    {
        Cruise();
        Leave();
        Press(AwayPress.Back);
        Feed(null);
        Second();
        _session.ClientAnswered(_session.FlightId!, true, VPilotAnswer.SimNotReady);
        Assert.Equal(("connectByHand", "vPilot says the sim isn't ready: connect in vPilot."), (Step, Flight(_t).Away!.Line));
        Second(40);
        Assert.Single(_asked);
        _plugin = Connected;
        Second();
        Assert.Equal("lookingForPlan", Step);
    }

    [Fact]
    public void Connected_by_hand_while_away_goes_on_to_the_plan()
    {
        _since = At(0);
        Cruise();
        Leave();
        _plugin = Connected;
        Second();
        Feeds(Pilot() with { Callsign = "XAMPLE9", Since = At(_t) }, 1);
        Assert.Equal("lookingForPlan", Step);
        _since = At(_t);
        Feeds(Pilot(), 1);
        Assert.Equal("back", Step);
        Assert.Empty(_asked);
    }

    [Fact]
    public void A_missing_plan_is_filed_once_and_then_waited_for()
    {
        _since = At(0);
        Cruise();
        Leave();
        var gone = Flight(_t).Away!.Since;
        Return();
        var id = _session.FlightId!;
        // The new connection shows with the first list, and its plan may still attach.
        _since = At(_t);
        while (At(_t + 15) - gone < AwayRule.FeedLag)
        {
            Feeds(NoPlan, 1);
            Assert.Equal(("lookingForPlan", 0), (Step, _jobs.Count));
        }
        Feeds(NoPlan, 1);
        Assert.Empty(_jobs);
        Feeds(NoPlan, 1);
        Assert.Equal("filing", Step);
        var job = Assert.Single(_jobs);
        Assert.False(job.LookOnly);
        Assert.True(_session.MayFile(id, job.PlanId, At(_t)));
        Assert.Equal(At(_t), _store.LoadUnfinished()!.State.Away!.FiledAt);
        Assert.False(_session.MayFile(id, job.PlanId, At(_t)));
        Feeds(NoPlan, 12);
        Assert.Equal("filingUnknown", Step);
        Assert.Single(_jobs);
        Feeds(Pilot(), 1);
        Assert.Equal("back", Step);
    }

    [Theory]
    [InlineData(true, "wayPoint did not file: VATSIM doesn't show you now.")]
    [InlineData(false, "wayPoint did not file: VATSIM's data was not read.")]
    public void A_press_the_network_does_not_bear_out_says_whether_it_answered(bool answers, string said)
    {
        Cruise();
        Leave();
        Second(150);
        Return();
        Feeds(NoPlan);
        var job = Assert.Single(_jobs);
        if (answers) Feed(null);
        Assert.False(_session.MayFile(_session.FlightId!, job.PlanId, At(answers ? _t : _t + 600)));
        Assert.Equal("filing", Step);
        Assert.StartsWith(said, Flight(_t).Away!.Line);
    }

    [Fact]
    public void A_plan_that_shows_up_before_the_press_is_not_filed_over()
    {
        Cruise();
        Leave();
        Second(150);
        Return();
        Feeds(NoPlan);
        var job = Assert.Single(_jobs);
        Feed(Pilot(Filed with { FiledAt = null, Route = "XAAAB XZZZZ" }));
        Assert.False(_session.MayFile(_session.FlightId!, job.PlanId, At(_t)));
        Second();
        Assert.Equal("planChanged", Step);
        Assert.False(_session.FilingHeld(_session.FlightId!));
    }

    [Theory]
    [InlineData(AwayPress.Keep)]
    [InlineData(AwayPress.File)]
    public void A_changed_plan_is_kept_or_filed_over_by_the_pilot_only(AwayPress press)
    {
        _since = At(0);
        Cruise();
        Leave();
        var gone = Flight(_t).Away!.Since;
        Return();
        _since = At(_t);
        var changed = Pilot(Filed with { FiledAt = null, Route = "XAAAB XZZZZ" });
        Feeds(changed, 1);
        Assert.Equal(("planChanged", "XAAAB XZZZZ", "XAAAB XAAAC XAAAD XAAAE"), (Step, Flight(_t).Away!.Mine, Flight(_t).Away!.Theirs));
        Assert.Empty(_jobs);
        Assert.Equal(CommandResult.Ok, Press(press));
        Second(2);
        if (press == AwayPress.Keep)
        {
            Assert.Equal("back", Step);
            Assert.Empty(_jobs);
            return;
        }
        // Pressed early, it is made when it could be made before.
        while (At(_t + 15) - gone < AwayRule.FeedLag)
        {
            Assert.Equal(("filing", 0), (Step, _jobs.Count));
            Feeds(changed, 1);
        }
        Feeds(changed, 1);
        var job = Assert.Single(_jobs);
        Assert.Equal("filing", Step);
        Assert.True(_session.MayFile(_session.FlightId!, job.PlanId, At(_t)));
        Feeds(changed, 1);
        Assert.Equal("filing", Step);
        Feeds(Pilot(), 1);
        Assert.Equal("back", Step);
    }

    /// <summary>File is pressed before the wait is over, and no list comes any more.</summary>
    [Fact]
    public void A_filing_asked_for_early_stops_when_the_list_does_and_files_nothing()
    {
        _since = At(0);
        Cruise();
        Leave();
        Return();
        _since = At(_t);
        Feeds(Pilot(Filed with { FiledAt = null, Route = "XAAAB XZZZZ" }), 1);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.File));
        Second(5);
        Assert.Equal(("filing", 0), (Step, _jobs.Count));
        Second(300);
        var job = Assert.Single(_jobs);
        Assert.False(_session.MayFile(_session.FlightId!, job.PlanId, At(_t)));
        Assert.NotNull(Flight(_t).Away!.Button);
        Assert.Null(_store.LoadUnfinished()!.State.Away!.FiledAt);
        Second(60);
        Assert.Single(_jobs);
    }

    [Fact]
    public void A_plan_a_controller_had_changed_is_not_filed_again_without_asking()
    {
        Cruise();
        Feed(Pilot(Filed with { FiledAt = null, Route = "XAAAB XZZZZ" }));
        Leave();
        Second(150);
        Return();
        Feeds(NoPlan, 3);
        Assert.Equal("planGone", Step);
        Assert.Empty(_jobs);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.File));
        Second(2);
        Assert.Single(_jobs);
    }

    [Fact]
    public void Filed_by_the_pilot_means_never_by_wayPoint()
    {
        OnTheProgramsFile();
        Cruise(files: false);
        Leave();
        Second(150);
        Return();
        Feeds(NoPlan, 2);
        Assert.Equal("planByHand", Step);
        var (result, address, job) = _session.OpenFilingWindow(_session.FlightId!, true, new NotTold());
        Assert.Equal((CommandResult.Ok, true, null), (result, address is not null, job));
        _setup = _setup with { FileForMe = true };
        Feeds(NoPlan, 2);
        Assert.Equal(("lookingForPlan", true), (Step, Flight(_t).Away!.ByHand));
        Assert.Empty(_jobs);
        // Closed by mistake: the page opens again.
        Assert.Equal(CommandResult.Ok, _session.OpenFilingWindow(_session.FlightId!, true, new NotTold()).Result);
        _session.Shutdown(At(_t));
        Reopen();
        Assert.True(_session.Resume(_session.FlightId!, At(_t)) == CommandResult.Ok && _store.LoadUnfinished()!.State.Away!.ByHand);
    }

    [Fact]
    public void Carry_on_without_it_ends_the_return_and_nothing_is_filed_after_it()
    {
        Cruise(files: false);
        Leave();
        Second(150);
        Return();
        Assert.Equal(CommandResult.AwayOver, _session.OpenFilingWindow(_session.FlightId!, true, new NotTold()).Result);
        Feeds(NoPlan);
        _session.OpenFilingWindow(_session.FlightId!, true, new NotTold());
        Second();
        Assert.Equal(CommandResult.Ok, Press(AwayPress.End));
        Assert.Equal("back", Step);
        Assert.False(Flight(_t).Away!.Attached);
        _setup = _setup with { FileForMe = true };
        Feeds(NoPlan, 12);
        Assert.Null(Flight(_t).Away);
        Assert.Empty(_jobs);
        Assert.NotNull(_store.LoadUnfinished()!.State.Away!.EndedAt);
    }

    [Fact]
    public void After_File_it_myself_the_changed_plan_can_still_be_kept()
    {
        Cruise();
        Leave();
        Second(150);
        Return();
        Feeds(Pilot(Filed with { FiledAt = null, Route = "XAAAB XZZZZ" }), 3);
        _session.OpenFilingWindow(_session.FlightId!, true, new NotTold());
        Second();
        Assert.Equal(("planChanged", true), (Step, Flight(_t).Away!.ByHand));
        Assert.Equal(CommandResult.AwayOver, Press(AwayPress.File));
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Keep));
        Second();
        Assert.Equal("back", Step);
        Assert.Empty(_jobs);
    }

    [Theory]
    [InlineData("not saved")]
    [InlineData("refused")]
    [InlineData("taken")]
    public void Flying_on_says_when_the_promised_disconnect_did_not_go_out(string what)
    {
        var store = new FailsOnce(_store);
        _session = New(store);
        Online();
        _setup = _setup with { ConnectForMe = true };
        Enroute();
        Land();
        Assert.Equal(FlightStatus.Completed, Flight(_t).Status);
        VPilot(Connected);
        Assert.True(Flight(_t).DisconnectsOnNext);
        store.Fail = what == "not saved";
        var id = _session.FlightId!;
        var (result, command) = _session.FlyOn(id, true, At(_t), TimeSpan.FromSeconds(_t), Connected);
        Assert.Equal((CommandResult.Ok, what != "not saved"), (result, command is not null));
        // C1-R1: the flight is done, and its disconnect is on its way.
        Assert.Equal(command is not null, _session.FlightUnderWay);
        if (command is not null) _session.ClientAnswered(id, false, what == "taken" ? VPilotAnswer.Taken : VPilotAnswer.Failed);
        Assert.False(_session.FlightUnderWay);
        VPilot(Connected);
        Assert.Equal(what == "taken" ? null : "XAMPLE1", _session.Snapshot(At(_t)).StillConnected);
        VPilot(what == "refused" ? new VPilotState.None() : Off);
        Assert.Null(_session.Snapshot(At(_t)).StillConnected);
    }

    [Fact]
    public void A_restart_while_away_shows_it_and_repeats_nothing()
    {
        OnTheProgramsFile();
        _since = At(0);
        Cruise();
        Leave();
        Feeds(null, 1);
        RestartNow();
        Second(5);
        Assert.Equal("away", Step);
        Assert.Empty(_asked);
        Assert.Empty(Told);
        // The logon of before is in the file.
        Return();
        _since = At(_t);
        Feeds(Pilot(), 1);
        Assert.Equal("back", Step);
    }

    /// <summary>wayPoint did not see whether the connection of the return ended while it was closed.</summary>
    [Fact]
    public void After_a_restart_in_the_return_a_later_logon_proves_nothing()
    {
        OnTheProgramsFile();
        _since = At(0);
        Cruise();
        Leave();
        Return();
        _since = At(_t);
        RestartNow();
        Feeds(Pilot(), 1);
        Assert.Equal("lookingForPlan", Step);
    }

    [Fact]
    public void A_restart_after_the_connect_and_after_the_filing_repeats_neither()
    {
        OnTheProgramsFile();
        Cruise();
        Leave();
        Second(150);
        Return();
        Feeds(NoPlan);
        Assert.True(_session.MayFile(_session.FlightId!, Assert.Single(_jobs).PlanId, At(_t)));
        _asked.Clear();
        _jobs.Clear();
        _session.Shutdown(At(_t));
        Reopen();
        _plugin = Off;
        Connect(_t);
        Second(3);
        _session.Resume(_session.FlightId!, At(_t));
        Second(40);
        Assert.Equal("connectByHand", Step);
        _plugin = Connected;
        Feeds(NoPlan, 14);
        Assert.Equal("filingUnknown", Step);
        Assert.Empty(_asked);
        Assert.Empty(_jobs);
    }

    [Fact]
    public void Landed_while_away_it_ends_with_the_flight()
    {
        Cruise();
        Leave();
        Land();
        Turn();
        Assert.Equal(FlightStatus.Completed, Flight(_t).Status);
        Assert.Null(Flight(_t).Away);
        Assert.Null(Flight(_t).OffSince);
        Assert.Empty(_asked);
        Assert.NotEqual("current", AskState("disconnect"));
        Assert.Empty(Told);
    }

    private AwayBackBy? BackBy => Flight(_t).Away!.BackBy;

    [Fact]
    public void Away_says_by_when_to_be_back_and_sooner_when_ATC_comes_online()
    {
        Cruise();
        Leave();
        Feed(null);
        Second();
        var top = BackBy!;
        Assert.Equal("topOfDescent", top.By);
        Assert.InRange((top.About - At(_t)).TotalMinutes, 5, 30);
        Second(15);
        Feed(null, "SUEO_FSS");
        Second();
        Assert.Equal(("atc", 0d, At(_t)), (BackBy!.By, BackBy.Nm, BackBy.About));
        Assert.Contains("ATC is online where you are", Told);
        // Connected again, nobody is waited for.
        Second(15);
        Feed(null);
        Second();
        Return();
        Assert.Null(BackBy);
    }

    [Fact]
    public void Flown_back_the_way_it_came_no_top_of_descent_says_when_to_be_back()
    {
        Cruise();
        Leave();
        Second();
        Assert.Equal("topOfDescent", BackBy!.By);
        var (from, lon) = (_t, Air(25000, _t).Longitude);
        Go(700, t => Air(25000, t) with { Longitude = lon - (t - from) * 0.0016 });
        Assert.True(Flight(_t).NotHeadingThere);
        Assert.Null(BackBy);
    }

    [Fact]
    public void An_aircraft_that_starts_down_calls_the_pilot_at_once_each_time_also_where_it_may_only_change_its_level()
    {
        const string down = "Your aircraft has started down";
        _change = Far;
        Cruise();
        void Down()
        {
            var (from, feet) = (_t, _feet);
            Seconds(50, t => Air(_feet = feet - (t - from + 1) * 30, t));
            Assert.Equal(FlightStage.Cruise, At_(_t).Stage.Id);
        }
        Assert.True(Flight(_t).CanStepAway);
        Down();
        Assert.False(Flight(_t).CanStepAway);
        Second(125);
        Assert.True(Flight(_t).CanStepAway);
        // Data too old asks first.
        Feed(Pilot());
        Second();
        Leave();
        Feed(null);
        Second();
        Assert.True(BackBy!.About > At(_t).AddMinutes(5));
        Assert.DoesNotContain(down, Told);
        Down();
        Assert.Contains(down, Told);
        Assert.Equal(("topOfDescent", 0d, At(_t)), (BackBy!.By, BackBy.Nm, BackBy.About));
        Second(250);
        Assert.DoesNotContain(down, Told);
        Assert.True(BackBy!.About > At(_t).AddMinutes(5));
        Down();
        Assert.Contains(down, Told);
    }

    [Fact]
    public void With_the_network_s_data_too_old_the_time_says_that_it_may_be_earlier()
    {
        Cruise();
        Leave();
        Second(150);
        Assert.Equal(("topOfDescent", true), (BackBy!.By, BackBy.MayBeEarlier));
    }

    [Fact]
    public void Each_time_away_keeps_its_stretch_and_the_single_record_stays_the_last_one()
    {
        OnTheProgramsFile();
        Cruise();
        Leave();
        var first = At(_t);
        Second(150);
        RestartNow();
        Assert.Equal("away", Step);
        Return();
        var back = At(_t);
        Feeds(Pilot(), 1);
        Assert.Equal("back", Step);
        // The page of the flight has it too, for its line.
        var told = Assert.Single(Flight(_t).Aways!);
        Assert.Equal((first, back), (told.From, told.To!.Value));
        // After a restart the one that is over is not noted again.
        RestartNow();
        Feeds(Pilot(), 9);
        _asked.Clear();
        Leave();
        _session.Shutdown(At(_t));
        var state = _store.LoadUnfinished()!.State;
        Assert.Equal(2, state.Aways.Count);
        var (one, two) = (state.Aways[0], state.Aways[1]);
        Assert.Equal((first, back, false), (one.From, one.To!.Value, one.SinceUnknown));
        Assert.True(one.FromShare > 0 && one.FromShare < one.ToShare && one.ToShare < two.FromShare && two.FromShare < 1, $"{one} {two}");
        Assert.Equal((state.Away!.GoneAt!.Value, null, null), (two.From, two.To, two.ToShare));
        // Each is a row of the flight too, with the stage it began in.
        Assert.Equal([(one.From, one.To, FlightStage.Cruise), (two.From, null, FlightStage.Cruise)], AwayRows(_store.LoadUnfinished()!));
    }

    private static IEnumerable<(DateTimeOffset, DateTimeOffset?, FlightStage?)> AwayRows(StoredFlight flight) =>
        flight.Gaps.Where(g => g.Kind == GapKind.Away).Select(g => (g.From, g.To, g.Stage));

    [Fact]
    public void Risk1_a_time_away_in_a_flight_that_a_crash_ended_ends_at_the_last_sample()
    {
        OnTheProgramsFile();
        Cruise();
        Leave();
        var gone = At(_t);
        Second(150);
        _session.Shutdown(At(_t));
        Assert.Equal([(gone, null, FlightStage.Cruise)], AwayRows(_store.LoadUnfinished()!));
        Reopen();
        var id = _session.FlightId!;
        Assert.Equal(CommandResult.Ok, _session.EndAsIncomplete(id, At(_t + 3600)));
        var flight = _store.Load(id)!;
        Assert.Equal(FlightStatus.Incomplete, flight.Status);
        Assert.Equal([(gone, _store.LoadTrack(id)[^1].At, FlightStage.Cruise)], AwayRows(flight));
        Assert.DoesNotContain(flight.Gaps, g => g.To is null);
    }

    [Fact]
    public void A_connection_that_ends_by_itself_is_a_stretch_too_and_one_the_flight_ends_in_ends_with_it()
    {
        Cruise();
        Drop();
        Assert.True(Flight(_t).Away!.Unasked);
        Assert.Null(Assert.Single(Flight(_t).Aways!).To);
        Assert.NotNull(BackBy);
        Second(30);
        var id = _session.FlightId!;
        var from = _t;
        Seconds(120, t => Air(Math.Max(600, 25000 - (t - from) * 200), t, 100));
        var lon = -25 + _t * 0.001;
        Seconds(10, _ => Ground(30, true, lon: lon));
        Seconds(10, _ => Ground(0, false, lon: lon));
        Assert.Equal(FlightStatus.Completed, Flight(_t).Status);
        _session.Shutdown(At(_t));
        var stretch = Assert.Single(_store.Load(id)!.State.Aways);
        Assert.True(stretch.To is not null && stretch.ToShare > stretch.FromShare, $"{stretch}");
        var (result, debrief) = _session.Debrief(id, At(_t));
        Assert.Equal(CommandResult.Ok, result);
        Assert.Equal(stretch, Assert.Single(debrief!.Aways));
        Assert.Equal([(stretch.From, stretch.To, FlightStage.Cruise)], AwayRows(_store.Load(id)!));
    }

    [Fact]
    public void Offline_before_the_flight_is_moved_there_is_no_time_to_be_back_by()
    {
        OnStand();
        // Engines running, not moved, and a controller online: once moved, the time would be now.
        Seconds(20, _ => Ground(0, true));
        _plugin = Off;
        Seconds(1, _ => Ground(0, true));
        Feed(null, "SUEO_FSS");
        Seconds(1, _ => Ground(0, true));
        var away = Flight(_t).Away!;
        Assert.Equal(("away", true, "SUEO_FSS"), (away.Step, away.Offline, away.Here?.Callsign));
        Assert.Null(away.BackBy);
    }

    [Fact]
    public void Between_two_looks_at_the_ATC_the_time_stands_still_and_does_not_run_away()
    {
        Cruise();
        Leave();
        var ahead = new Station("XEQQ_CTR", "134.350", StationKind.Centre, null, null, [new("XEQQ", [[[-23, -36, -20, -36, -20, -34, -23, -34]]])], null, []);
        var ticket = _session.NetworkRequest()!;
        _session.ApplyNetwork(ticket, new(new NetworkRead<NetworkFeed>.Got(Plugins.VatsimPlugged.Online(At(_t), null) with { Atc = [ahead] }, At(_t))), At(_t));
        var first = BackBy!;
        Assert.Equal("atc", first.By);
        Assert.InRange((first.About - At(_t)).TotalMinutes, 2, 15);
        Second(10);
        // Under the plan's 327 kt it loses less than a second in ten.
        Assert.InRange((BackBy!.About - first.About).TotalSeconds, 0, 1);
        Assert.Equal(first.Nm - 300 / 360d, BackBy.Nm, 3);
    }

    [Fact]
    public void A_flight_completed_by_a_late_answer_ends_its_stretch_where_and_when_it_ended()
    {
        OnTheProgramsFile();
        Cruise();
        Leave();
        Second(5);
        _session.Shutdown(At(_t));
        Reopen();
        Connect(_t);
        var from = _t;
        Seconds(120, t => Air(Math.Max(600, 25000 - (t - from) * 200), t, 100));
        var lon = -25 + _t * 0.001;
        Seconds(10, _ => Ground(30, true, lon: lon));
        Seconds(10, _ => Ground(0, false, lon: lon));
        var parked = _t;
        // The pilot answers an hour later.
        _t += 3600;
        var id = _session.FlightId!;
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        Turn();
        _session.Shutdown(At(_t));
        var flight = _store.Load(id)!;
        Assert.Equal(FlightStatus.Completed, flight.Status);
        var stretch = Assert.Single(flight.State.Aways);
        Assert.Equal(flight.EndedAt, stretch.To);
        Assert.True(stretch.To <= At(parked) && stretch.ToShare > stretch.FromShare, $"{stretch}");
    }

    [Fact]
    public void A_connection_that_ends_while_wayPoint_is_closed_on_the_return_is_a_stretch_of_its_own()
    {
        OnTheProgramsFile();
        Cruise();
        Leave();
        Second(150);
        Return();
        _plugin = Off;
        RestartNow();
        Second();
        var seen = At(_t);
        Assert.True(Flight(_t).Away!.Offline);
        _plugin = Connected;
        Second(2);
        _session.Shutdown(At(_t));
        var all = _store.LoadUnfinished()!.State.Aways;
        Assert.Equal(2, all.Count);
        Assert.Equal((false, true), (all[0].SinceUnknown, all[1].SinceUnknown));
        Assert.True(all[0].To < all[1].From && all[1].From <= seen && all[1].To > all[1].From, string.Join("; ", all));
    }
}
