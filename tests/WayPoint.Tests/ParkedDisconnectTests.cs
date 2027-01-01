using System.Text.Json;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.Tracking;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The disconnect after parking: only after the whole time parked, only after a whole warning, and once.</summary>
public sealed class ParkedDisconnectTests : EndRunsSetUp
{
    private static readonly TrackerLook Nothing = Looks.Empty.Told();
    private string _id = "";

    private WayPoint.Core.NetworkClient.ParkedDisconnectView? Said => Now.ParkedDisconnect;
    private bool Warns => Said?.At is not null;
    private SavedState Kept => _store.Load(_id)!.State;

    private void After(string value) => _setup = _setup with { OfPlugins = new Dictionary<string, JsonElement> { ["vpilotDisconnectAfter"] = JsonSerializer.SerializeToElement(value) } };

    private void Land(string after = "after5", string name = "returned-flight-second", string scenario = Tools.SimBriefVatsim)
    {
        After(after);
        Fly(name, scenario: scenario, atTheGate: Online);
        _id = Id;
    }

    /// <summary>The network shows the pilot online.</summary>
    private void Online() => _session.ApplyNetwork(_session.NetworkRequest()!, new(new NetworkRead<NetworkFeed>.Got(new(_now, [NetFacts.Pilot()], [], []), _now)), _now);

    private bool Reminded => Now.Flight!.Asks.Any(a => a.Id == "disconnect");

    /// <summary>Looks until this is so. The seconds it took; -1 when it never was.</summary>
    private int Until(Func<bool> so, int most = 2000, TrackerLook? look = null)
    {
        for (var i = 1; i <= most; i++)
        {
            Look(1, look ?? Nothing);
            if (so()) return i;
        }
        return -1;
    }

    private void Warned()
    {
        Assert.InRange(Until(() => Warns), 175, 185);
        Assert.Empty(_acts);
    }

    /// <summary>The time began anew: no warning, and nothing before all of it.</summary>
    private void Anew()
    {
        Assert.False(Warns);
        Look(170, Nothing);
        Assert.Equal((0, false), (_acts.Count, Warns));
        Assert.InRange(Until(() => _acts.Count > 0), 120, 135);
    }

    [Theory]
    [InlineData("after5", 5), InlineData("after30", 30)]
    public void After_the_minutes_it_disconnects_once_and_the_last_two_are_a_warning(string after, int minutes)
    {
        Land(after);
        Assert.InRange(Until(() => Warns), minutes * 60 - 125, minutes * 60 - 115);
        Assert.Equal((_id, "vPilot", "XAMPLE1", _now.AddMinutes(2)), (Said!.FlightId, Said.Client, Said.Callsign, Said.At));
        Assert.InRange(Until(() => _acts.Count > 0), 118, 122);
        Assert.NotNull(Kept.Ended!.TimerAt);
        Assert.True(Now.DisconnectGoes);
        Look(3, Nothing);
        Assert.False(Now.DisconnectGoes);
        Assert.Equal((null, Kept.Client!.OffAt), (Said!.At, Said.DoneAt));
        Assert.NotNull(Said.DoneAt);
        // Connected again by the pilot, it is the pilot's.
        _client = Connected;
        Look(2400, Nothing);
        Assert.Equal((1, null), (_acts.Count, Said));
        // Nor is its end wayPoint's.
        _client = new ClientState.Disconnected();
        Look(3, Nothing);
        Assert.Null(Said);
    }

    [Theory]
    [InlineData(false), InlineData(true)]
    public void A_connection_that_goes_on_after_the_disconnect_and_ends_later_is_not_said_to_be_ended_by_wayPoint(bool ended)
    {
        Land(name: "returned-flight");
        Warned();
        if (ended) Assert.Equal(CommandResult.Ok, _session.End(_id, _now));
        Assert.InRange(Until(() => _acts.Count > 0), 118, 122);
        _client = Connected;
        Look(40, Nothing);
        _client = new ClientState.Disconnected();
        Look(3, Nothing);
        Assert.Equal((1, null), (_acts.Count, Said));
    }

    [Fact]
    public void After_a_wait_the_warning_stands_for_two_whole_minutes_again()
    {
        var (timer, at) = (new WayPoint.Core.NetworkClient.ParkedDisconnect(), TimeSpan.Zero);
        int Looks(bool waits, int most)
        {
            for (var i = 1; i <= most; i++)
                if (timer.Step("flight", TimeSpan.FromMinutes(5), waits, at += TimeSpan.FromSeconds(1), T0 + at)) return i;
            return -1;
        }
        Assert.Equal((-1, true), (Looks(false, 250), timer.At is not null));
        Assert.Equal((-1, null), (Looks(true, 5), timer.At));
        Assert.InRange(Looks(false, 500), 120, 122);
    }

    [Fact]
    public void The_reminder_waits_while_the_time_runs()
    {
        Land("after30");
        Look(700, Nothing);
        Online();
        Assert.Equal((false, true), (Reminded, Now.DisconnectComes));
        After("never");
        Look(1, Nothing);
        Online();
        Assert.True(Reminded);
    }

    [Fact]
    public void Once_the_reminder_is_passed_over_no_time_runs()
    {
        Land("never");
        Look(700, Nothing);
        Online();
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(_id, AskId.Disconnect, _now));
        After("after5");
        Look(900, Nothing);
        Assert.Equal((0, null, false), (_acts.Count, Said, Now.DisconnectComes));
    }

    [Fact]
    public void Never_disconnects_nothing_and_at_the_stand_is_as_before()
    {
        Land("never");
        Look(3600, Nothing);
        Assert.Equal((0, null, false), (_acts.Count, Said, Now.DisconnectComes));
        After("atStand");
        Assert.InRange(Until(() => _acts.Count > 0), 10, 13);
    }

    [Fact]
    public void An_open_flight_at_the_gate_is_left_alone_and_a_new_Dispatch_ends_the_warning()
    {
        Land();
        Warned();
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.SimBriefVatsim), _now));
        Look(3600, Nothing);
        Assert.Equal((0, null, false), (_acts.Count, Said, Now.DisconnectComes));
        Assert.NotEqual(_id, Id);
    }

    [Theory]
    [InlineData("engine 1 unread"), InlineData("no engine read"), InlineData("engine on"), InlineData("speed unread")]
    [InlineData("1 kt"), InlineData("ground unread"), InlineData("in the air")]
    public void What_is_not_read_as_parked_takes_the_warning_back_and_the_time_begins_anew(string what)
    {
        Land();
        Warned();
        var parked = _last;
        _last = what switch
        {
            "engine 1 unread" => parked with { EnginesRunning = [null, false, null, null] }, "no engine read" => parked with { EnginesRunning = new bool?[4] },
            "engine on" => parked with { EnginesRunning = [true, false, null, null] }, "speed unread" => parked with { GroundSpeedKt = null },
            "1 kt" => parked with { GroundSpeedKt = 1 }, "ground unread" => parked with { OnGround = null }, _ => parked with { OnGround = false },
        };
        Look(1, Nothing);
        Assert.Null(Said);
        Look(900, Nothing);
        Assert.Empty(_acts);
        _last = parked;
        Look(1, Nothing);
        // With an engine on the next flight began.
        if (what != "engine on") Anew();
        else Assert.Equal((-1, false), (Until(() => _acts.Count > 0, 900), Id == _id));
    }

    [Fact]
    public void Time_not_looked_at_is_not_parked_time_and_silence_or_a_restart_begins_anew()
    {
        Land();
        Look(30, Nothing);
        for (var i = 0; i < 6; i++)
        {
            // MSFS says that it stands there, and wayPoint did not look for twenty minutes.
            _now = _now.AddMinutes(20);
            _session.Handle(new SimSampled(_now, _last));
            Assert.Null(_session.ClientTurn(_now, _now - T0, true, _client));
        }
        Assert.False(Warns);
        Assert.InRange(Until(() => Warns), 130, 150);
        // Silent: the last reading is no reading of now.
        for (var i = 0; i < 600; i++) Assert.Null(_session.ClientTurn(_now = _now.AddSeconds(1), _now - T0, true, _client));
        Look(1, Nothing);
        Warned();
        Restart();
        _session.Handle(new SimConnected(_now, "Example sim"));
        Look(1, Nothing);
        Anew();
    }

    [Fact]
    public void Only_this_flights_connection_with_an_aircraft_is_disconnected()
    {
        Land();
        foreach (var other in new ClientState[] { new ClientState.Connected("XAMPLE2", "XTWN"), new ClientState.Connected("XAMPLE1", null!), new ClientState.None() })
        {
            _client = other;
            Look(900, Nothing);
            Assert.Equal((0, null), (_acts.Count, Said));
        }
        _client = Connected;
        Warned();
        _client = new ClientState.Connected("XAMPLE2", "XTWN");
        Look(300, Nothing);
        Assert.Equal((0, null), (_acts.Count, Said));
    }

    [Fact]
    public void A_shorter_time_still_warns_for_two_minutes_and_a_longer_one_takes_the_warning_back()
    {
        Land("after30");
        Look(1200, Nothing);
        After("after5");
        Look(1, Nothing);
        Assert.True(Warns);
        After("after30");
        Look(1, Nothing);
        Assert.Null(Said);
        After("after10");
        Look(119, Nothing);
        Assert.Empty(_acts);
        Assert.InRange(Until(() => _acts.Count > 0), 1, 5);
    }

    [Fact]
    public void Stay_connected_holds_when_the_setting_becomes_at_the_stand()
    {
        Land();
        Warned();
        Assert.Equal(CommandResult.Ok, _session.StayConnected(_id, _now));
        After("atStand");
        Look(60, Nothing);
        Assert.Empty(_acts);
    }

    [Fact]
    public void Stay_connected_is_in_the_file_first_and_holds_over_a_restart()
    {
        FailsOnce? failing = null;
        _session = new(new FlightRecorder(failing = new(_store)), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup, plugins: BuiltIns());
        Land();
        Assert.Equal(CommandResult.ClientOver, _session.StayConnected(_id, _now));
        Warned();
        failing.Fail = true;
        Assert.Equal((CommandResult.StoreUnavailable, true), (_session.StayConnected(_id, _now), Warns));
        Assert.Equal(CommandResult.Ok, _session.StayConnected(_id, _now));
        Assert.Equal((null, _now), (Said, Kept.Ended!.StayedAt));
        // Pressed again, on the phone or in the notification: the same answer, and nothing new in the file.
        var stayed = _now;
        Look(1, Nothing);
        Assert.Equal((CommandResult.Ok, stayed), (_session.StayConnected(_id, _now), Kept.Ended!.StayedAt));
        Look(1200, Nothing);
        Restart();
        _session.Handle(new SimConnected(_now, "Example sim"));
        Look(700, Nothing);
        After("after5");
        Look(700, Nothing);
        Assert.Equal((0, null, _id), (_acts.Count, Said, _session.FlightId));
        // What is left is the pilot's.
        Online();
        Assert.Equal((true, null), (Reminded, Now.Flight!.StartedAgainAt));
        Assert.Equal(CommandResult.Ok, _session.DisconnectAtEnd(_id, _now, _now - T0, _client).Result);
    }

    [Theory]
    [InlineData("engine on"), InlineData("stays"), InlineData("never"), InlineData("new Dispatch")]
    public void What_changed_after_the_decision_takes_the_command_back(string what)
    {
        Land();
        Warned();
        (string FlightId, WayPoint.Core.NetworkClient.ClientCommand Command)? sent = null;
        for (var i = 0; sent is null && i < 200; i++)
        {
            _session.Handle(new SimSampled(_now = _now.AddSeconds(1), _last));
            sent = _session.ClientTurn(_now, _now - T0, true, _client);
        }
        Assert.Equal((_id, false), (sent!.Value.FlightId, sent.Value.Command.Connect));
        Assert.True(_session.IsTimed(_id) && _session.StillWants(_id, false, default));
        if (what == "engine on") _session.Handle(new SimSampled(_now, _last with { EnginesRunning = [true, null, null, null] }));
        if (what == "stays") Assert.Equal(CommandResult.Ok, _session.StayConnected(_id, _now));
        if (what == "never") After("never");
        if (what == "new Dispatch") _session.Start(Plans.Start(Tools.SimBriefVatsim), _now);
        Assert.False(_session.StillWants(_id, false, default));
        _session.NotSent(_id, false, _now);
        Assert.False(_session.IsTimed(_id));
        if (what is not ("stays" or "never")) return;
        // The file says that nothing was disconnected.
        _session.Shutdown(_now);
        Assert.Null(Kept.Ended?.TimerAt);
    }

    [Fact]
    public void While_the_question_of_the_end_stands_only_the_connection_ends()
    {
        Land(name: "returned-flight", scenario: Tools.VamsysVatsim);
        Look(1, AtItsEnd);
        var (asked, report) = (Now.Flight!.EndQuestion!, Kept.Report);
        Assert.True(asked.DisconnectsFirst);
        Assert.InRange(Until(() => _acts.Count > 0, look: AtItsEnd), 298, 304);
        Look(600, AtItsEnd);
        Assert.Equal((asked with { Connected = false, CanDisconnect = false }, report, true), (Now.Flight.EndQuestion, Kept.Report, _session.EndWaits));
        Assert.Equal(("Disconnect", FlightStatus.Open), (Assert.Single(_acts), Now.Flight.Status));
        Assert.NotNull(Said!.DoneAt);
    }

    [Fact]
    public void The_report_at_work_and_the_closing_of_the_programs_go_first()
    {
        Land(scenario: Tools.VamsysVatsim);
        // The client's clock alone: the tracker would have stopped waiting by then.
        for (var i = 0; !Warns && i < 200; i++) _session.ClientTurn(_now, TimeSpan.FromSeconds(2 * i), true, _client);
        Assert.True(Warns);
        Assert.InRange(Until(() => !Warns, 30, AtItsEnd), 1, 30);
        Assert.Equal((0, null, true), (_acts.Count, Said, Now.DisconnectComes));
        Look(60, AtItsEnd);
        Assert.Equal(["Complete"], _acts);
        _session.ClosingSeen(null, holds: true);
        Look(900, Nothing);
        Assert.DoesNotContain("Disconnect", _acts);
    }

    /// <summary>A flight put away before the warning is still connected: its minutes, its warning and its one disconnect come.</summary>
    [Theory]
    [InlineData(false), InlineData(true)]
    public void After_Done_before_the_warning_its_time_goes_on(bool stays)
    {
        Land("after30");
        Look(180, Nothing);
        Assert.Equal((CommandResult.Ok, false), (_session.Done(_id, _now), Warns));
        Assert.Equal((true, true), (Now.Flight!.Closed, Now.FlightOpen));
        Assert.InRange(Until(() => Warns), 1480, 1510);
        Assert.Equal((_id, 0), (Said!.FlightId, _acts.Count));
        if (stays) Assert.Equal(CommandResult.Ok, _session.StayConnected(_id, _now));
        else
        {
            Assert.InRange(Until(() => _acts.Count > 0), 118, 122);
            Assert.True(Now.FlightOpen);
        }
        Look(600, Nothing);
        Assert.False(Now.FlightOpen);
        Assert.Equal((stays ? 0 : 1, !stays), (_acts.Count, Said?.DoneAt is not null));
    }

    [Theory]
    [InlineData("runs"), InlineData("stays"), InlineData("loads"), InlineData("now")]
    [InlineData("stayed before"), InlineData("disconnected before")]
    public void After_End_this_flight_its_time_goes_on(string what)
    {
        Land(name: "returned-flight");
        Warned();
        if (what == "stayed before") Assert.Equal(CommandResult.Ok, _session.StayConnected(_id, _now));
        if (what == "disconnected before")
        {
            Assert.InRange(Until(() => _acts.Count > 0), 118, 122);
            Look(3, Nothing);
            _client = Connected;
            Look(3, Nothing);
            _acts.Clear();
        }
        Assert.Equal((CommandResult.Ok, what.EndsWith("before", StringComparison.Ordinal) ? null : _id), (_session.End(_id, _now), Said?.FlightId));
        if (what == "stays") Assert.Equal(CommandResult.Ok, _session.StayConnected(_id, _now));
        if (what == "loads") _session.Handle(new SimFlightLoaded(_now, false, false));
        if (what == "now") Assert.False(_session.DisconnectAtEnd(_id, _now, _now - T0, _client).Command!.Connect);
        if (what == "runs")
        {
            Assert.InRange(Until(() => _acts.Count > 0), 100, 125);
            Assert.True(Now.DisconnectGoes);
            Look(3, Nothing);
            Assert.False(Now.DisconnectGoes);
        }
        Look(600, Nothing);
        Assert.Equal(what == "runs" ? 1 : 0, _acts.Count);
        Assert.Equal(what == "runs", Said?.DoneAt is not null);
    }
}
