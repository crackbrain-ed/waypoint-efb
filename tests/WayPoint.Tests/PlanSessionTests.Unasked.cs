using WayPoint.Core.Network;
using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.NetworkClient;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public abstract partial class PlanSessionSetUp
{
    protected static readonly VPilotCommand Asks = new(true, "XAMPLE1", "XTWN");
    protected AwayView? Away => Flight(_t).Away;
    protected AwayRecord? Record => _store.LoadUnfinished()!.State.Away;

    protected void Drop()
    {
        _plugin = Off;
        Second();
    }

    protected void Seconds(int seconds, Func<int, SimSample> sample)
    {
        for (var i = 0; i < seconds; i++)
        {
            Go(1, sample);
            Turn();
        }
    }

    /// <summary>On the stand, filed, and connected as VATSIM's data shows it.</summary>
    protected void OnStand()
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
    protected void Reconnect(string then = "lookingForPlan")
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

    protected void RestartNow()
    {
        _session.Shutdown(At(_t));
        Reopen();
        Connect(_t);
        Second(3);
        Assert.Equal(CommandResult.Ok, _session.Resume(_session.FlightId!, At(_t)));
    }
}

/// <summary>A connection to VATSIM that ended without wayPoint's doing: Reconnect and Stay off, by the session.</summary>
public sealed class PlanSessionUnaskedTests : PlanSessionSetUp
{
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
    public void Off_the_network_after_a_rejected_take_off_the_ask_waits_for_the_five_minutes()
    {
        OnStand();
        Taxi();
        var from = _t;
        Seconds(20, t => Ground(40 + (t - from) * 5, true, lon: -25 + t * 1e-5));
        var slow = _t;
        Func<int, SimSample> taxies = t => Ground(10, true, lon: -25 + t * 1e-5);
        Seconds(10, taxies);
        Assert.True(Flight(_t).AfterRejected);
        _plugin = Off;
        Seconds(slow + 299 - _t, taxies);
        Assert.Equal((true, null), (Flight(_t).Quiet, Away));
        Seconds(2, taxies);
        Assert.Equal((false, true), (Flight(_t).Quiet, Away?.Unasked));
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
        OnTheProgramsFile();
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
        Feeds(Pilot(Filed with { FiledAt = null }), 2);
        Assert.Equal(("back", true), (Step, Away!.Filed));
    }

    /// <summary>
    /// K19 with K20: a kept plan that can't be read now files nothing. Read again, a press that was used stays "can't
    /// tell".
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void With_a_kept_plan_that_cant_be_read_nothing_is_filed(bool pressed)
    {
        OnTheProgramsFile();
        Online();
        _setup = _setup with { FileForMe = true };
        Second();
        Feed((NetworkPilot?)null);
        Second();
        Feed((NetworkPilot?)null);
        Second();
        var job = Assert.Single(_jobs);
        var id = _session.FlightId!;
        if (pressed) Assert.True(_session.MayFile(id, job.PlanId, At(_t)));
        Assert.Equal(pressed, _session.StillFiles(id, job.PlanId, "vatsim", At(_t)));
        Assert.False(_session.StillFiles(id, job.PlanId, "examplenet", At(_t)));
        Assert.False(_session.StillFiles(id, "other", "vatsim", At(_t)));
        _session.Shutdown(At(_t));
        _jobs.Clear();

        ReopenFile();
        _session = New(_store, plugins: Plugins.TestPlugin.Started([new WayPoint.Plugins.Vatsim.VatsimPlugin()]).Registry);
        // The flight goes on, but for its plan.
        Connect(_t);
        Second(3);
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        Second(5);
        Assert.Equal((FlightStatus.Open, null), (Flight(_t).Status, Flight(_t).Plan));
        Assert.Empty(_jobs);
        Assert.Equal((false, false, false), (_session.FilingHeld(id), _session.MayFile(id, job.PlanId, At(_t)), _session.StillFiles(id, job.PlanId, "vatsim", At(_t))));

        RestartNow();
        Second();
        Feed((NetworkPilot?)null);
        Second();
        Feed((NetworkPilot?)null);
        Second();
        Assert.Empty(_jobs);
        // Not pressed, it says so: wayPoint lost sight of the aircraft with the restart, so it files no more.
        Assert.StartsWith(pressed ? "wayPoint doesn't know if" : "wayPoint did not file", Flight(_t).Asks.Single(a => a.Id == "submitFiling").Line);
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
        Assert.Equal(("back", false), (Step, Away!.Filed));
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
        OnTheProgramsFile();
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
        OnTheProgramsFile();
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
        Assert.Null(Flight(_t).Alerts?.FirstOrDefault(a => a.Kind == ToastKind.OffNetwork));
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
        if (why == "refused") _session.ClientAnswered(_session.FlightId!, true, VPilotAnswer.Failed);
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

    /// <summary>A later logon tells the pilot's own connect from the one that ended; else the wait does.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Without_the_plugin_two_feeds_ask_and_the_pilots_own_connect_goes_on(bool told)
    {
        if (told) _since = At(0);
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
        if (told) _since = At(_t);
        else Feeds(null, 7);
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
        OnTheProgramsFile();
        Cruise();
        RestartNow();
        if (plugin) Drop();
        else
        {
            _plugin = new VPilotState.None();
            Feeds(null, 2);
        }
        Assert.Equal(("away", true), (Step, Away!.SinceUnknown));
        Assert.StartsWith("It ended while wayPoint was not watching.", OffAlert!.Body);
        Assert.Empty(_asked);
    }

    [Fact]
    public void Still_connected_after_a_restart_the_next_end_has_its_time()
    {
        OnTheProgramsFile();
        Cruise();
        RestartNow();
        _plugin = Connected;
        Second(5);
        Assert.Null(Away);
        Drop();
        Assert.Equal(("away", false), (Step, Away!.SinceUnknown));
    }

    [Fact]
    public void An_end_while_the_sim_was_closed_is_asked_about_after_Resume()
    {
        Cruise();
        _session.Handle(new SimClosed(At(_t)));
        _plugin = Off;
        for (var i = 0; i < 20; i++, _t++) Turn();
        Assert.Equal((FlightStatus.Interrupted, null), (Flight(_t).Status, Away));
        Assert.Equal(CommandResult.Ok, _session.Resume(_session.FlightId!, At(_t)));
        Connect(_t);
        Second(5);
        Assert.Equal(FlightStatus.Open, Flight(_t).Status);
        Assert.Equal(("away", true), (Step, Away!.SinceUnknown));
        Assert.Empty(_asked);
    }

    [Fact]
    public void Still_connected_after_Resume_nothing_is_asked()
    {
        Cruise();
        _session.Handle(new SimClosed(At(_t)));
        for (var i = 0; i < 20; i++, _t++) Turn();
        _session.Resume(_session.FlightId!, At(_t));
        Connect(_t);
        Second(5);
        Assert.Null(Away);
    }

    [Fact]
    public void An_end_in_the_approach_shows_while_taxiing_in_and_not_before()
    {
        Cruise();
        var from = _t;
        Seconds(600, t => Air(25000 - (t - from) * 38, t, agl: Math.Max(500, 24000 - (t - from) * 38)));
        Assert.Equal((FlightStage.Approach, true), (At_(_t).Stage.Id, Flight(_t).Quiet));
        _plugin = Off;
        Seconds(5, t => Air(2200, t, agl: 1000));
        Assert.Null(Away);
        Assert.NotNull(Record);
        var lon = -25 + _t * 0.001;
        // The landing roll is still part of it.
        Seconds(6, _ => Ground(90, true, lon: lon));
        Assert.Null(Away);
        Seconds(15, _ => Ground(15, true, lon: lon));
        Assert.Equal(FlightStage.TaxiIn, At_(_t).Stage.Id);
        Assert.Equal("away", Step);
        Assert.False(Flight(_t).Quiet);
        Assert.NotNull(OffAlert);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Without_a_plan_read_on_the_connection_the_filing_is_compared(bool same)
    {
        OnTheProgramsFile();
        Cruise();
        Filings(Filed);
        RestartNow();
        _plugin = Off;
        Second();
        Second(150);
        Reconnect();
        Feeds(Pilot(Filed with { FiledAt = null, Route = same ? Filed.Route : "XAAAB XZZZZ" }), 1);
        if (same) Assert.Equal("back", Step);
        else Assert.Equal(("planChanged", true, "XAAAB XZZZZ", Filed.Route), (Step, Away!.SeenFiled, Away.Mine, Away.Theirs));
        Assert.Empty(_jobs);
    }

    [Fact]
    public void Stay_connected_after_a_refused_disconnect_does_not_hide_the_next_end()
    {
        Cruise();
        Press(AwayPress.Leave);
        Turn();
        _session.ClientAnswered(_session.FlightId!, false, VPilotAnswer.Failed);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Stay));
        Second(5);
        Assert.Null(Away);
        Drop();
        Assert.Equal(("away", true), (Step, Away!.Unasked));
        Assert.NotNull(OffAlert);
    }

    [Fact]
    public void Off_by_hand_minutes_after_Step_away_was_refused_is_still_no_end_to_tell()
    {
        Cruise();
        Press(AwayPress.Leave);
        Turn();
        _session.ClientAnswered(_session.FlightId!, false, VPilotAnswer.Failed);
        Second(90);
        Assert.Equal("leaveByHand", Step);
        _plugin = Off;
        Second(3);
        Assert.Equal(("away", false), (Step, Away!.Unasked));
        Assert.Equal((null, null), (Flight(_t).OffSince, OffAlert));
    }

    [Fact]
    public void A_pilot_who_passed_over_the_filing_is_asked_before_the_first_one()
    {
        Online();
        _setup = _setup with { ConnectForMe = true, FileForMe = true };
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(_session.FlightId!, AskId.SubmitFiling, At(_t)));
        Feed(NoPlan);
        VPilot(Connected);
        Taxi();
        Climb();
        Seconds(150, t => Air(8000, t));
        Feed(NoPlan);
        Second();
        Drop();
        Assert.Equal(("away", "asks"), (Step, Away!.IfGone));
        Second(150);
        Reconnect();
        Feeds(NoPlan, 4);
        Assert.Equal(("planGone", null), (Step, Away!.Mine));
        Assert.Empty(_jobs);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.File));
        Second(2);
        Assert.Single(_jobs);
    }

    [Theory]
    [InlineData("files")]
    [InlineData("asks")]
    [InlineData("filed")]
    [InlineData("byHand")]
    public void The_ask_says_what_becomes_of_a_missing_plan(string what)
    {
        Cruise(files: what != "byHand");
        if (what == "asks") Feeds(Pilot(Filed with { FiledAt = null, Route = "XAAAB XZZZZ" }), 1);
        Drop();
        if (what == "filed")
        {
            Second(150);
            Reconnect();
            Feeds(NoPlan, 2);
            Assert.True(_session.MayFile(_session.FlightId!, Assert.Single(_jobs).PlanId, At(_t)));
            Drop();
        }
        Assert.Equal(("away", what), (Step, Away!.IfGone));
    }

    /// <summary>While the plan is looked for, that it is filed is said only where no press is needed for it.</summary>
    [Theory]
    [InlineData("files", "files", "filing")]
    [InlineData("asks", null, "planGone")]
    [InlineData("byHand", null, "planByHand")]
    [InlineData("connected by hand", null, "planGone")]
    public void While_it_looks_for_the_plan_it_promises_only_the_filing_it_makes(string what, string? said, string then)
    {
        Cruise(files: what != "byHand");
        if (what == "asks") Feeds(Pilot(Filed with { FiledAt = null, Route = "XAAAB XZZZZ" }), 1);
        Drop();
        Second(150);
        if (what == "connected by hand") { _plugin = Connected; Second(); }
        else Reconnect();
        Assert.Equal(("lookingForPlan", said), (Step, Away!.IfGone));
        Feeds(NoPlan, 3);
        Assert.Equal(then, Step);
        Assert.Equal(said is null ? 0 : 1, _jobs.Count);
    }

    [Fact]
    public void The_pilots_own_filing_is_said_when_it_drops_again()
    {
        Cruise();
        Drop();
        Second(150);
        _plugin = Connected;
        Second();
        Feeds(NoPlan, 3);
        Assert.Equal("planGone", Step);
        Assert.Equal(CommandResult.Ok, _session.OpenFilingWindow(_session.FlightId!, true, new NotTold()).Item1);
        Drop();
        Assert.Equal(("away", "byHand"), (Step, Away!.IfGone));
    }

    [Fact]
    public void Another_callsign_is_said_after_Stay_off_too()
    {
        Cruise();
        Drop();
        Press(AwayPress.Stay);
        _plugin = new VPilotState.Connected("XAMPLE9", "XTWN");
        Second(2);
        Assert.Equal((true, "XAMPLE9"), (Away!.Quiet, Away.Observer));
    }

    [Fact]
    public void A_connect_that_comes_after_Stay_off_is_told()
    {
        Cruise();
        Drop();
        Press(AwayPress.Back);
        Feed(null);
        Second();
        Assert.Equal("connecting", Step);
        Assert.Equal(CommandResult.Ok, Press(AwayPress.Cancel));
        Assert.True(Away!.Quiet);
        _plugin = Connected;
        Second();
        Assert.Equal(("You are on VATSIM again", "vPilot connected as XAMPLE1 after you chose Stay off."), (OffAlert!.Title, OffAlert.Body));
        Assert.True(OffAlert.Connected);
        Assert.False(Away!.Quiet);
        Assert.Empty(_jobs);
    }

    /// <summary>The plan with other airports is held, filed and connected, and the corrected one is read.</summary>
    private ReadTicket WithOtherPlan()
    {
        WithVatsim();
        _setup = _setup with { ConnectForMe = true, FileForMe = true };
        Connect(0);
        Assert.Equal(CommandResult.Ok, _session.Start(OnVatsim, At(0)));
        var ticket = _session.PressedTicket();
        _session.PlanArrived(ticket, Plans.Read("differs.json", SimBriefAddress.StaticId(ticket.FlightId)), At(1));
        _t = 2;
        Go(5, _ => Ground());
        Filings(Filed);
        Feed(null);
        _plugin = Connected;
        Seconds(2, _ => Ground());
        Feed(Pilot());
        Seconds(2, _ => Ground());
        return _session.PlanRead(ticket.FlightId, ReadReason.MadeThePlan).Ticket!;
    }

    private PlanAnswer.Got Corrected(string callsign)
    {
        var read = Plans.Read("matching.json", SimBriefAddress.StaticId(_session.FlightId!));
        return read with { Plan = read.Plan with { Callsign = callsign, MadeAt = At(_t) } };
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Another_plan_after_off_blocks_makes_the_question_about_it(bool stays)
    {
        var ticket = WithOtherPlan();
        Taxi();
        _plugin = Off;
        Seconds(2, _ => Ground(10, true));
        Assert.Equal(("away", "XAMPLE1"), (Step, Away!.Callsign));
        if (stays) Press(AwayPress.Stay);
        _session.PlanArrived(ticket, Corrected("XAMPLE7"), At(_t));
        var since = Away!.Since;
        Seconds(2, _ => Ground(10, true));
        Assert.Equal(("away", "XAMPLE7", stays, since), (Step, Away!.Callsign, Away.Quiet, Away.Since));
        Press(AwayPress.Back);
        Feed(null);
        Seconds(2, _ => Ground(10, true));
        Assert.Equal(new VPilotCommand(true, "XAMPLE7", "XTWN"), Assert.Single(_asked));
    }

    /// <summary>An airline flight's older plan, taken by hand, filed and flown with; then vAMSYS makes the new one.</summary>
    [Fact]
    public void Another_plan_on_the_stand_puts_the_question_away_and_its_filing_is_asked_for()
    {
        WithVatsim();
        _setup = _setup with { ConnectForMe = true, Airline = AirlineSite.Parse("airline.example") };
        Connect(0);
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysVatsim), At(0)));
        var id = _session.FlightId!;
        ReadTicket Ticket() => new(id, _session.Generation, ReadReason.Start, new ReadContext(true), _setup.Planner!);
        PlanAnswer.Got Made(string request, double at)
        {
            var read = Plans.Read("vamsys.json");
            return read with { Plan = read.Plan with { RequestId = request, MadeAt = At(at) } };
        }
        _session.PlanArrived(Ticket(), Made("900000001", -7200), At(1));
        Assert.Equal(CommandResult.Ok, _session.UseOffered(id, "900000001", At(1)));
        _t = 2;
        Go(5, _ => Ground());
        Filings(Filed with { FiledAt = At(-100) });
        _plugin = Connected;
        Feed(Pilot());
        Seconds(3, _ => Ground());
        _plugin = Off;
        Seconds(2, _ => Ground());
        Assert.Equal("away", Step);
        _session.PlanArrived(Ticket(), Made("900000005", _t), At(_t));
        Seconds(2, _ => Ground());
        Assert.Equal((null, null), (Away, OffAlert));
        Assert.Equal("current", AskState("submitFiling"));
    }

    [Fact]
    public void No_countdown_beside_the_question_where_the_connect_was_never_asked_for()
    {
        Online();
        _setup = _setup with { ConnectForMe = true, FileForMe = true };
        _plugin = Connected;
        Feed(Pilot());
        Seconds(2, _ => Ground());
        Filings(Filed);
        Seconds(2, _ => Ground());
        Feed(Pilot());
        _plugin = Off;
        Seconds(60, _ => Ground());
        Feed(null);
        Seconds(60, _ => Ground());
        Assert.Equal("away", Step);
        Assert.DoesNotContain(Flight(_t).Asks, a => a.Countdown is not null);
        Assert.Empty(_asked);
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
        Assert.Equal((false, false, null), (old.Unasked, old.SinceUnknown, old.SeenSince));
    }
}
