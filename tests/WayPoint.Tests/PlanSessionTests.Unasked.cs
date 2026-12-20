using WayPoint.Core.Network;
using WayPoint.Core.Notifications;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.VPilot;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>A connection to VATSIM that ended without wayPoint's doing: Reconnect and Stay off, by the session.</summary>
public sealed partial class PlanSessionTests
{
    private static readonly VPilotCommand Asks = new(true, "XAMPLE1", "XTWN");
    private AwayView? Away => Flight(_t).Away;
    private AwayRecord? Record => _store.LoadUnfinished()!.State.Away;

    private void Drop()
    {
        _plugin = Off;
        Second();
    }

    private void Seconds(int seconds, Func<int, SimSample> sample)
    {
        for (var i = 0; i < seconds; i++)
        {
            Go(1, sample);
            Turn();
        }
    }

    /// <summary>On the stand, filed, and connected as VATSIM's data shows it.</summary>
    private void OnStand()
    {
        Online();
        _setup = _setup with { ConnectForMe = true, FileForMe = true };
        Filings(Filed);
        Feed(null);
        _plugin = Connected;
        Seconds(2, _ => Ground());
        Feed(Pilot());
        Assert.Equal("seen", AskState("connect"));
        Seconds(2, _ => Ground());
    }

    /// <summary>Nobody is online here, and vPilot connects.</summary>
    private void Reconnect(string then = "lookingForPlan")
    {
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Back));
        Second();
        Feed(null);
        Second();
        Assert.Equal(Asks, Assert.Single(_asked));
        _plugin = Connected;
        Second();
        Assert.Equal(then, Step);
    }

    private void RestartNow()
    {
        _session.Shutdown(At(_t));
        Reopen();
        Connect(_t);
        Second(3);
        Assert.Equal(CommandResult.Ok, _session.Resume(_session.FlightId!, At(_t)));
    }

    [Theory]
    [InlineData("prepare")]
    [InlineData("taxiOut")]
    [InlineData("climb")]
    [InlineData("cruise")]
    [InlineData("descent")]
    public void A_dropped_connection_sends_vPilot_nothing_until_Reconnect(string stage)
    {
        Func<int, SimSample> flies = _ => Ground();
        if (stage is "cruise" or "descent")
        {
            Cruise();
            flies = t => Air(25000, t);
        }
        else OnStand();
        if (stage is "taxiOut" or "climb") Taxi();
        if (stage == "taxiOut") flies = t => Ground(10, true, lon: -25 + t * 1e-5);
        if (stage == "climb")
        {
            Climb();
            Go(150, t => Air(8000, t));
            flies = t => Air(8000, t);
        }
        if (stage == "descent")
        {
            var from = _t;
            Go(180, t => Air(25000 - (t - from) * 30, t));
            Assert.Equal(FlightStage.Descent, At_(_t).Stage.Id);
            var low = _t;
            flies = t => Air(19600 - (t - low) * 10, t);
        }
        _plugin = Off;
        Seconds(60, flies);
        Assert.Equal(("away", true, true, false), (Step, Away!.Unasked, Away.Offline, Away.Quiet));
        Assert.NotNull(OffAlert);
        Assert.EndsWith("Reconnect or stay off on the flight page.", OffAlert!.Body);
        Assert.Empty(_asked);
        Assert.Empty(_jobs);
        Assert.DoesNotContain(Flight(_t).Asks, a => a.Countdown is not null);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Back));
        Seconds(1, flies);
        Feed(null);
        Seconds(2, flies);
        Assert.Equal((Asks, "connecting"), (Assert.Single(_asked), Step));
    }

    [Fact]
    public void Reconnect_with_the_plan_still_there_only_connects()
    {
        Cruise();
        Drop();
        var left = Away!.Since;
        Second(150);
        Reconnect();
        Assert.Null(OffAlert);
        Feeds(Pilot(), 1);
        Assert.Equal(("back", "4021", true), (Step, Away!.Squawk, Away.Unasked));
        Assert.Empty(_jobs);
        Second(130);
        Assert.Null(Away);
        // It ends a second time: a new one.
        Drop();
        Assert.Equal("away", Step);
        Assert.True(Away!.Since > left);
        Assert.NotNull(OffAlert);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_dropped_connection_files_the_missing_plan_once_also_after_a_restart(bool restart)
    {
        Cruise();
        Drop();
        Second(150);
        Reconnect();
        Feeds(NoPlan, 2);
        Assert.Equal("filing", Step);
        Assert.True(_session.MayFile(_session.FlightId!, Assert.Single(_jobs).PlanId, At(_t)));
        Assert.False(_session.MayFile(_session.FlightId!, _jobs[0].PlanId, At(_t)));
        _jobs.Clear();
        if (restart) RestartNow();
        Feeds(NoPlan, 12);
        Assert.Equal("filingUnknown", Step);
        // Off once more in the same return: what was filed stays the one filing.
        Drop();
        Second(150);
        _asked.Clear();
        Reconnect("filingUnknown");
        Feeds(NoPlan, 12);
        Assert.Empty(_jobs);
        Assert.Equal("filingUnknown", Step);
    }

    [Fact]
    public void Reconnect_with_another_plan_there_lets_the_pilot_choose()
    {
        Cruise();
        Drop();
        Second(150);
        Reconnect();
        Feeds(Pilot(Filed with { FiledAt = null, Route = "XAAAB XZZZZ" }), 2);
        Assert.Equal(("planChanged", "XAAAB XZZZZ", "XAAAB XAAAC XAAAD XAAAE"), (Step, Away!.Mine, Away.Theirs));
        Assert.Empty(_jobs);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Keep));
        Second();
        Assert.Equal("back", Step);
    }

    [Fact]
    public void Reconnect_without_VATSIMs_data_asks_before_it_connects_and_then_cant_tell_the_plan()
    {
        Cruise();
        Second(90);
        Drop();
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Back));
        Second(30);
        Assert.Equal("checking", Step);
        Second(31);
        Assert.Equal("cantTellAtc", Step);
        Assert.Empty(_asked);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Connect));
        Second();
        Assert.Single(_asked);
        _plugin = Connected;
        Second(181);
        Assert.Equal("planUnread", Step);
        Assert.Empty(_jobs);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reconnected_by_hand_with_the_plan_gone_files_nothing_until_File_is_pressed(bool stayedOff)
    {
        Cruise();
        Drop();
        if (stayedOff) Press(AwayPress.Stay);
        Second(150);
        _plugin = Connected;
        Second();
        // The quiet line is gone, and nobody is told that they stayed away.
        Assert.Equal(("lookingForPlan", false, false), (Step, Away!.Quiet, Away.Offline));
        Assert.Null(Flight(_t).Alerts);
        Feeds(NoPlan, 6);
        Assert.Equal(("planGone", false), (Step, Away!.FileByHand));
        Assert.Empty(_jobs);
        Assert.Empty(_asked);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.File));
        Second(2);
        Assert.Single(_jobs);
        Assert.Equal("filing", Step);
    }

    [Fact]
    public void After_a_restart_no_filing_goes_without_a_press_either()
    {
        Cruise();
        Drop();
        RestartNow();
        Second(150);
        Assert.Equal(("away", false), (Step, Away!.SinceUnknown));
        Assert.Null(OffAlert);
        _plugin = Connected;
        Second();
        Feeds(NoPlan, 3);
        Assert.Equal("planGone", Step);
        // Read before the restart, and kept.
        Assert.Equal("XAAAB XAAAC XAAAD XAAAE", Away!.Mine);
        Assert.Empty(_jobs);
        Assert.Empty(_asked);
    }

    [Fact]
    public void Stay_off_is_quiet_survives_a_restart_and_leaves_the_way_back()
    {
        Cruise();
        Drop();
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Stay));
        Assert.Equal(("away", true), (Step, Away!.Quiet));
        Assert.Null(OffAlert);
        Assert.Null(Flight(_t).OffSince);
        // Pressed on another device too.
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Stay));
        // VATSIM's data still shows the pilot for a while, then not: no new end.
        Feeds(Pilot(), 1);
        Feeds(null, 5);
        Assert.Null(Flight(_t).Alerts?.FirstOrDefault(a => a.Kind == ToastKind.OffVatsim));
        RestartNow();
        Second(5);
        Assert.True(Away!.Quiet);
        Assert.Empty(_asked);
        Reconnect();
        Feeds(Pilot(), 1);
        Assert.Equal("back", Step);
    }

    [Fact]
    public void Stay_off_is_there_in_every_step_until_connected()
    {
        Cruise();
        Drop();
        Press(AwayPress.Back);
        Second();
        Assert.Equal("checking", Step);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Cancel));
        Assert.True(Away!.Quiet);
        Press(AwayPress.Back);
        Feed(null);
        Second();
        Assert.Equal("connecting", Step);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Cancel));
        Assert.True(Away!.Quiet);
        // The connect lands all the same: no press covers a filing any more.
        Second(150);
        _plugin = Connected;
        Second();
        Feeds(NoPlan, 3);
        Assert.Equal("planGone", Step);
        Assert.Empty(_jobs);
    }

    [Fact]
    public void Nobody_is_called_away_and_the_usual_ATC_alerts_go_on()
    {
        Cruise();
        Drop();
        for (var i = 0; i < 3; i++)
        {
            Second(15);
            Feed(null, i == 0 ? [] : ["XEXB_TWR", "SUEO_FSS"]);
            Second();
        }
        Assert.Empty(Told);
        Assert.Contains("XEXB_TWR is online", Flight(_t).Alerts!.Select(a => a.Title));
    }

    [Theory]
    [InlineData("refused")]
    [InlineData("silent")]
    [InlineData("no plugin")]
    [InlineData("old plugin")]
    public void A_connect_that_does_not_come_ends_at_Connect_in_vPilot_with_a_way_on(string why)
    {
        Cruise();
        Drop();
        if (why == "no plugin") _plugin = new VPilotState.None();
        if (why == "old plugin") _plugin = new VPilotState.Old();
        Second();
        Assert.Equal(why.EndsWith("plugin"), Away!.NoPlugin);
        Assert.Equal(why switch
        {
            "no plugin" => "wayPoint's plugin is not attached to vPilot.",
            "old plugin" => "vPilot has an older wayPoint plugin: connect in vPilot, then start it again.", _ => null,
        }, Away.Why);
        Press(AwayPress.Back);
        Feed(null);
        Second();
        if (why == "refused") _session.VPilotAnswered(_session.FlightId!, true, VPilotAnswer.Failed);
        if (why == "silent") Second(31);
        Assert.Equal("connectByHand", Step);
        Assert.NotNull(Away!.Line);
        Assert.Equal(why.EndsWith("plugin") ? 0 : 1, _asked.Count);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Cancel));
        Second(40);
        Assert.Equal(("away", true), (Step, Away!.Quiet));
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Back));
        Assert.Equal("checking", Step);
    }

    [Fact]
    public void Without_the_plugin_two_feeds_ask_and_the_pilots_own_connect_goes_on()
    {
        Cruise();
        _plugin = new VPilotState.None();
        Feeds(Pilot(), 1);
        Feeds(null, 1);
        Assert.Null(Away);
        Feeds(null, 1);
        Assert.Equal(("away", true), (Step, Away!.NoPlugin));
        Press(AwayPress.Back);
        Feed(null);
        Second();
        Assert.Equal("connectByHand", Step);
        Feeds(null, 7);
        Feeds(Pilot(), 1);
        Assert.Equal("back", Step);
        Assert.Empty(_asked);
    }

    [Fact]
    public void Another_callsign_is_named_closes_nothing_and_ends_only_by_a_second_press()
    {
        Cruise();
        Drop();
        var since = Away!.Since;
        _plugin = new VPilotState.Connected("XAMPLE9", "XTWN");
        Second(3);
        Assert.Equal(("away", "XAMPLE9", true), (Step, Away!.Observer, Away.Offline));
        Press(AwayPress.Back);
        Feed(null);
        Second(2);
        Assert.Equal(("connectedAs", "XAMPLE9"), (Step, Away!.Observer));
        Assert.Empty(_asked);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Connect));
        Second();
        Assert.Equal(new VPilotCommand(false), Assert.Single(_asked));
        // wayPoint's own disconnect: no alert, no new ask.
        _plugin = Off;
        Second();
        Assert.Equal([new(false), Asks], _asked);
        Assert.Equal(("connecting", since), (Step, Away!.Since));
        Assert.Null(Flight(_t).OffSince);
        Assert.Null(Flight(_t).Alerts);
        _plugin = Connected;
        Second(150);
        Feeds(Pilot(), 1);
        Assert.Equal("back", Step);
        Assert.Null(Flight(_t).Alerts);
        // What ends after that is not wayPoint's own.
        Drop();
        Assert.Equal("away", Step);
    }

    [Fact]
    public void A_callsign_that_is_no_callsign_is_not_shown()
    {
        Cruise();
        Drop();
        _plugin = new VPilotState.Connected("<b>X</b>", "XTWN");
        Second();
        Assert.Equal("another callsign", Away!.Observer);
        Press(AwayPress.Back);
        Feed(null);
        Second(2);
        Assert.Equal(("connectedAs", null), (Step, Away!.Observer));
    }

    [Fact]
    public void Two_Reconnect_presses_connect_once()
    {
        Cruise();
        Drop();
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Back));
        Assert.Equal(CommandResult.AwayOver, Press(AwayPress.Back));
        Feed(null);
        Second();
        Assert.Equal(CommandResult.AwayOver, Press(AwayPress.Back));
        Second(5);
        Assert.Single(_asked);
    }

    [Theory]
    [InlineData("connected by hand")]
    [InlineData("landed")]
    [InlineData("another flight")]
    public void A_Reconnect_press_that_comes_late_does_nothing(string why)
    {
        Cruise();
        Drop();
        var id = _session.FlightId!;
        if (why == "connected by hand") _plugin = Connected;
        if (why == "landed") Land();
        if (why == "another flight")
        {
            _session.End(id, At(_t));
            _session.Start(OnVatsim, At(_t));
        }
        Turn();
        foreach (var press in new[] { AwayPress.Back, AwayPress.Connect, AwayPress.File })
            Assert.Equal(why == "connected by hand" ? CommandResult.AwayOver : CommandResult.NoFlight, _session.PressAway(id, press, At(_t)));
        Turn();
        Assert.Empty(_asked);
        Assert.Empty(_jobs);
    }

    [Theory]
    [InlineData("asking")]
    [InlineData("stays off")]
    [InlineData("connecting")]
    [InlineData("plan gone")]
    public void On_the_stand_after_landing_it_stops_asking(string at)
    {
        Cruise();
        Drop();
        if (at == "stays off") Press(AwayPress.Stay);
        if (at == "connecting")
        {
            Press(AwayPress.Back);
            Second();
        }
        if (at == "plan gone")
        {
            Second(150);
            _plugin = Connected;
            Second();
            Feeds(NoPlan, 3);
            Assert.Equal("planGone", Step);
        }
        Land();
        Turn();
        Assert.Equal(FlightStatus.Completed, Flight(_t).Status);
        Assert.Equal((null, null, null), (Away, Flight(_t).OffSince, OffAlert));
        var id = _session.FlightId!;
        foreach (var press in Enum.GetValues<AwayPress>()) Assert.Equal(CommandResult.NoFlight, _session.PressAway(id, press, At(_t)));
        for (var i = 0; i < 5; i++)
        {
            Feed(at == "plan gone" ? NoPlan : null);
            Seconds(15, _ => Ground(0, false, lon: -25));
        }
        Assert.DoesNotContain(_asked, c => c.Connect);
        Assert.Empty(_jobs);
        Assert.Equal((null, null), (Away, OffAlert));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_end_while_standing_after_landing_is_never_asked_about(bool plugin)
    {
        Cruise();
        if (!plugin)
        {
            _plugin = new VPilotState.None();
            Feeds(Pilot(), 1);
        }
        var lon = -25 + _t * 0.001;
        SimSample Rolls(int t) => Ground(30, true, lon: lon);
        SimSample Stands(int t) => Ground(0, true, lon: lon);
        Seconds(15, Rolls);
        Assert.Equal(FlightStage.TaxiIn, At_(_t).Stage.Id);
        Seconds(15, Stands);
        if (plugin) _plugin = Off;
        else Feed(null);
        Seconds(15, Stands);
        // The speed jumps, and VATSIM's data still shows the pilot, or does not.
        Seconds(5, Rolls);
        Feed(plugin ? Pilot() : null);
        if (plugin) _plugin = new VPilotState.None();
        for (var i = 0; i < 3; i++)
        {
            Seconds(16, Rolls);
            Feed(null);
        }
        // Airborne again, as a detector that changed its mind would have it, and out of every critical phase.
        Go(240, t => Air(8000, t));
        Turn();
        Assert.False(Flight(_t).Quiet);
        Assert.Equal((null, null, null), (Away, Flight(_t).OffSince, OffAlert));
        Assert.Null(Record);
    }

    [Fact]
    public void An_end_while_the_plan_is_looked_for_on_the_stand_lets_the_ask_go()
    {
        Cruise();
        Drop();
        Second(150);
        Reconnect();
        var lon = -25 + _t * 0.001;
        Seconds(15, _ => Ground(30, true, lon: lon));
        Seconds(5, _ => Ground(0, true, lon: lon));
        _plugin = Off;
        Seconds(5, _ => Ground(0, true, lon: lon));
        Assert.Equal((null, null), (Away, OffAlert));
        Assert.Equal(CommandResult.AwayOver, Press(AwayPress.Back));
    }

    [Fact]
    public void In_a_critical_phase_the_end_is_kept_and_asked_about_afterwards()
    {
        OnStand();
        Taxi();
        Turn();
        Climb();
        Assert.True(Flight(_t).Quiet);
        _plugin = Off;
        Turn();
        Assert.Equal((null, null, null), (Away, Flight(_t).OffSince, Flight(_t).Alerts));
        Assert.True(_session.IsAway);
        Seconds(150, t => Air(8000, t));
        Assert.Equal("away", Step);
        Assert.NotNull(OffAlert);
        // Shown once, it stays through the next one.
        Go(60, t => Air(2000, t, agl: 1000));
        Assert.True(Flight(_t).Quiet);
        Assert.Equal("away", Step);
    }

    [Fact]
    public void Over_before_the_critical_phase_is_it_is_not_told_at_all()
    {
        OnStand();
        Taxi();
        Turn();
        Climb();
        _plugin = Off;
        Turn();
        _plugin = Connected;
        Turn();
        Assert.Null(Away);
        Go(120, t => Air(500, t));
        Feed(Pilot());
        Turn();
        Assert.False(_session.IsAway);
        Seconds(60, t => Air(8000, t));
        Assert.Null(Away);
    }

    [Fact]
    public void Before_the_flight_was_filed_or_seen_connected_the_usual_asks_are_the_way()
    {
        Online();
        _setup = _setup with { ConnectForMe = true, FileForMe = true };
        VPilot(Connected);
        VPilot(Off);
        Assert.Null(Away);
        Filings(Filed);
        Feed(null);
        Assert.Equal("current", AskState("connect"));
        VPilot(Connected);
        VPilot(Off);
        Assert.Null(Away);
        Assert.Equal("current", AskState("connect"));
    }

    [Fact]
    public void On_the_stand_the_flight_before_going_off_is_no_end_of_this_one()
    {
        Online();
        Filings(Filed);
        _plugin = new VPilotState.None();
        foreach (var pilot in new[] { Pilot() with { Callsign = "XAMPLE9" }, null, null, null })
        {
            Seconds(15, _ => Ground());
            Feed(pilot);
        }
        Turn();
        Assert.Null(Away);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_end_while_wayPoint_was_closed_is_asked_about_without_a_time(bool plugin)
    {
        Cruise();
        RestartNow();
        if (plugin) Drop();
        else
        {
            _plugin = new VPilotState.None();
            Feeds(null, 2);
        }
        Assert.Equal(("away", true), (Step, Away!.SinceUnknown));
        Assert.StartsWith("Can't tell since when: wayPoint was closed.", OffAlert!.Body);
        Assert.Empty(_asked);
    }

    [Fact]
    public void Still_connected_after_a_restart_the_next_end_has_its_time()
    {
        Cruise();
        RestartNow();
        _plugin = Connected;
        Second(5);
        Assert.Null(Away);
        Drop();
        Assert.Equal(("away", false), (Step, Away!.SinceUnknown));
    }

    [Fact]
    public void WayPoints_own_disconnect_and_the_stand_raise_no_ask()
    {
        Cruise();
        Leave();
        Feeds(null, 5);
        Assert.Equal((false, null), (Away!.Unasked, OffAlert));
        Return();
        Second(120);
        Feeds(Pilot(), 1);
        Assert.Equal("back", Step);
        Land();
        Turn();
        _plugin = Off;
        Seconds(5, _ => Ground(0, false, lon: -25));
        Assert.Equal((null, null), (Away, OffAlert));
    }

    [Fact]
    public void A_flight_file_from_before_reads_as_a_time_away_the_pilot_chose()
    {
        var old = System.Text.Json.JsonSerializer.Deserialize<AwayRecord>(
            """{"LeftAt":"2026-01-10T10:00:00+00:00","Callsign":"XAMPLE1","Type":"XTWN","Selcal":null,"Squawk":null,"Seen":null,"SeenDiffered":false}""")!;
        Assert.Equal((false, false), (old.Unasked, old.SinceUnknown));
    }
}
