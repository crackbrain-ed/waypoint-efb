using WayPoint.Core.Booking.Lists;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>A finished flight is put away without a press once nothing of it is open. Its page stays until the pilot flies on or the next flight begins.</summary>
public sealed class PutAwayByItselfTests : EndRunsSetUp
{
    private static readonly TrackerLook Nothing = Looks.Empty.Told();
    private static readonly ClientState Off = new ClientState.Disconnected();
    private string _id = "";

    private SavedState Kept => _store.Load(_id)!.State;
    private DateTimeOffset? Over => Kept.Ended?.OverAt;

    private void Land(string scenario = Tools.VamsysVatsim, string name = "returned-flight-second", bool connects = true, bool late = false, bool handles = false)
    {
        _setup = _setup with { ConnectForMe = connects, HandleTracker = handles };
        Fly(name, scenario: scenario, trackedLate: late, atTheGate: () => { if (scenario != Tools.SimBriefOffline) Feed(true); });
        _id = Id;
    }

    /// <summary>A new answer of the network, with the pilot in it or not.</summary>
    private void Feed(bool online) => _session.ApplyNetwork(_session.NetworkRequest()!, new(new NetworkRead<NetworkFeed>.Got(new(_now, online ? [NetFacts.Pilot()] : [], [], []), _now)), _now);

    private void StillOpen(int seconds = 1)
    {
        Look(seconds, Nothing);
        Assert.Equal((_id, false, true, null), (Now.Flight!.Id, Now.Flight.AllOver, Now.FlightOpen, Over));
        Assert.Null(Now.Suggestion);
    }

    /// <summary>Put away, and its page stands with the way to the next flight.</summary>
    private void PutAway(int seconds = 2)
    {
        Look(seconds, Nothing);
        PageStands();
        Assert.Empty(_acts);
    }

    private void PageStands()
    {
        Assert.Equal((_id, true, false, true, false), (Now.Flight!.Id, Now.Flight.AllOver, Now.Flight.Closed, Now.Flight.OnStand, Now.FlightOpen));
        Assert.NotNull(Over);
        // The next flight is filled in beside the page that stands.
        Assert.NotNull(Now.Suggestion);
    }

    private void Again(bool sim = true)
    {
        Restart();
        if (sim) _session.Handle(new SimConnected(_now, "Example sim"));
    }

    [Theory, InlineData(true), InlineData(false)]
    public void It_waits_for_the_report_and_for_the_disconnect_whichever_comes_first(bool reportFirst)
    {
        Land();
        StillOpen(3);
        if (reportFirst) Assert.Equal(CommandResult.Ok, _session.ReportSent(_id, _now));
        else _client = Off;
        StillOpen(reportFirst ? 3 : 60);
        // An open report is asked about as before, and "Done" alone doesn't pass it over.
        Assert.Equal(!reportFirst, Now.Flight!.EndOpen);
        if (reportFirst) _client = Off;
        else Assert.Equal(CommandResult.Ok, _session.ReportSent(_id, _now));
        PutAway();
        Assert.Equal(ReportIs.Sent, Kept.Report!.Is);
    }

    [Theory, InlineData("It's sent"), InlineData("Finish without it"), InlineData("nobody is signed in to the airline")]
    public void A_report_not_seen_as_sent_is_not_passed_over(string what)
    {
        Land(late: true);
        if (what.StartsWith("nobody", StringComparison.Ordinal)) _session.AirlineSeen(new(ListsAt.SignedOut, false, false, null, null, null));
        _client = Off;
        StillOpen(7200);
        Assert.NotNull(Now.Flight!.Report);
        if (what == "Finish without it")
        {
            Assert.Equal(CommandResult.Ok, _session.Done(_id, _now, without: true));
            Look(5, Nothing);
            Assert.Equal((true, null), (Now.Flight!.Closed, Over));
            return;
        }
        Assert.Equal(CommandResult.Ok, _session.DoneAsk(_id, AskId.TrackerComplete, _now));
        PutAway();
    }

    [Fact]
    public void A_report_that_shows_as_not_sent_after_all_is_seen_before_and_after()
    {
        Land(handles: true);
        _client = Off;
        Log(TrackerSign.ReportSending);
        Assert.Equal(ReportIs.MayBeSent, Kept.Report!.Is);
        StillOpen(110);
        PutAway(15);
        // Its window comes late, and still has the flight.
        var at = _now - T0;
        for (var i = 0; i < 20; i++) _session.TrackerTurn(_now = _now.AddSeconds(1), at += TimeSpan.FromSeconds(1), true, true, AtItsEnd, _session.TrackerLogNow());
        _session.Tick(_now);
        Assert.Equal((false, true, null), (Now.Flight!.AllOver, Now.FlightOpen, Over));
        Assert.NotNull(Now.Flight.Report);
        Assert.Equal(CommandResult.Ok, _session.DoneAsk(_id, AskId.TrackerComplete, _now));
        PutAway();
    }

    [Fact]
    public void Without_a_network_or_a_report_it_is_put_away_on_the_stand_and_not_before()
    {
        var stood = false;
        foreach (var signal in Flown.Fixture("returned-flight-second.jsonl").Signals().TakeWhile(s => s is not SimClosed))
        {
            var later = TimeSpan.FromMinutes(stood ? 30 : 0);
            _session.Handle(signal is SimSampled { Sample: var its } ? new SimSampled(signal.At + later, its) : signal);
            _session.Tick(_now = signal.At + later);
            if (signal is not SimSampled { Sample: var read }) continue;
            _last = read;
            if (_session.FlightId is null) Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.JustFly), _now));
            _id = Id;
            if (Now.Flight!.AllOver) break;
            // Stopped on the taxiway with an engine running, for half an hour.
            if (read is not { OnGround: true, GroundSpeedKt: > 3 and < 20 } || Now.Stage.Id != WayPoint.Core.Stages.FlightStage.TaxiIn || stood) continue;
            stood = true;
            for (var i = 0; i < 1800; i++)
            {
                _session.Handle(new SimSampled(_now = _now.AddSeconds(1), read with { GroundSpeedKt = 0 }));
                _session.Tick(_now);
                Assert.False(Now.Flight!.AllOver);
            }
        }
        PageStands();
        Assert.True(stood && _last is { OnGround: true, GroundSpeedKt: < 1 } && _last.EnginesRunning!.All(e => e != true));
    }

    [Theory, InlineData(true), InlineData(false)]
    public void Without_the_plugin_two_answers_of_the_network_without_the_pilot_are_needed(bool answers)
    {
        Land(Tools.SimBriefVatsim, connects: false);
        _client = new ClientState.None();
        Feed(true);
        StillOpen(20);
        if (answers) Feed(false);
        StillOpen(20);
        if (!answers)
        {
            // No answer at all says nothing of the connection.
            StillOpen(7200);
            return;
        }
        Feed(false);
        PutAway();
    }

    [Fact]
    public void Staying_connected_by_choice_it_stays_open_until_the_pilot_is_off()
    {
        Land(Tools.SimBriefVatsim);
        _setup = _setup with { OfPlugins = new Dictionary<string, System.Text.Json.JsonElement> { ["vpilotDisconnectAfter"] = System.Text.Json.JsonSerializer.SerializeToElement("after5") } };
        for (var i = 0; i < 300 && Now.ParkedDisconnect?.At is null; i++) StillOpen();
        Assert.Equal(CommandResult.Ok, _session.StayConnected(_id, _now));
        StillOpen(3600);
        _client = Off;
        PutAway();
    }

    [Fact]
    public void A_flight_that_ended_elsewhere_waits_for_the_answer_to_its_question()
    {
        Land(name: "returned-flight");
        _client = Off;
        StillOpen(600);
        Assert.NotNull(Now.Flight!.EndQuestion);
        Assert.Equal(CommandResult.Ok, _session.AnswerEnd(_id, EndSaid.NoReport, _now));
        PutAway();
    }

    [Fact]
    public void A_flight_cut_in_the_air_is_never_put_away()
    {
        _setup = _setup with { HandleTracker = false };
        foreach (var signal in Flown.Fixture("returned-flight-second.jsonl").Signals())
        {
            _session.Handle(signal);
            _session.Tick(_now = signal.At);
            if (_session.FlightId is null) Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.JustFly), _now));
            if (signal is SimSampled { Sample: { OnGround: false, PressureAltitudeFt: > 5000 } }) break;
        }
        _id = Id;
        _session.Handle(new SimClosed(_now = _now.AddSeconds(1)));
        for (var i = 0; i < 600; i++) _session.Tick(_now = _now.AddSeconds(1));
        Assert.Equal((FlightStatus.Interrupted, true, null), (Now.Flight!.Status, Now.FlightOpen, Kept.Ended?.OverAt));
    }

    [Theory, InlineData("apps being closed"), InlineData("apps asked about"), InlineData("away"), InlineData("a disconnect on its way")]
    public void Nothing_of_its_own_is_left_when_it_is_put_away(string what)
    {
        Land(Tools.SimBriefVatsim);
        _client = Off;
        if (what == "away")
        {
            _session.Shutdown(_now);
            var file = _store.Load(_id)!;
            file.State.Away = new(_now, "XAMPLE1", "XTWN", null, null, null, false);
            _store.Save(new(file, [], [], []));
            _store.Dispose();
            (_store = QuickStore.Open(_folder.Db)).Load(_id);
            _session = Open();
            _session.Tick(_now = _now.AddSeconds(1));
            Assert.Null(Over);
            PutAway();
            Assert.NotNull(Kept.Away!.EndedAt);
            return;
        }
        if (what == "a disconnect on its way")
        {
            _client = Connected;
            for (var i = 0; i < 60 && _acts.Count == 0; i++) Look(1, Nothing);
            if (_acts.Count == 0) Assert.False(_session.DisconnectAtEnd(_id, _now, _now - T0, _client).Command!.Connect);
            _session.Tick(_now = _now.AddSeconds(1));
            Assert.Null(Over);
            (_client, _) = (Off, _acts.Remove("Disconnect"));
            PutAway(3);
            return;
        }
        _session.Handle(new SimClosed(_now));
        _session.ClosingSeen(new(what == "apps asked about" ? "asks" : "countdown", 1, 30, []), holds: true);
        StillOpen(60);
        _session.ClosingSeen(null);
        PutAway();
    }

    [Theory, InlineData("before"), InlineData("between"), InlineData("after"), InlineData("a day after"), InlineData("after, MSFS closed")]
    public void Over_a_restart_it_is_put_away_once_and_its_page_stays(string when)
    {
        Land();
        if (when != "before") Assert.Equal(CommandResult.Ok, _session.ReportSent(_id, _now));
        StillOpen(5);
        if (when is "before" or "between")
        {
            Again();
            StillOpen(5);
            if (when == "before") Assert.Equal(CommandResult.Ok, _session.ReportSent(_id, _now));
            _client = Off;
            PutAway(2);
            return;
        }
        _client = Off;
        PutAway();
        var was = System.Text.Json.JsonSerializer.Serialize(Kept);
        for (var i = 0; i < 2; i++)
        {
            if (when == "a day after") _now = _now.AddDays(1);
            Again(sim: !when.EndsWith("closed", StringComparison.Ordinal));
            PutAway(200);
            Assert.Equal(was, System.Text.Json.JsonSerializer.Serialize(Kept));
        }
        Assert.Equal(CommandResult.Ok, _session.Done(_id, _now));
        Assert.Equal((true, false), (Now.Flight!.Closed, Now.FlightOpen));
        Assert.NotNull(Now.Offer);
        Again();
        Assert.Null(_session.FlightId);
    }

    [Theory]
    [InlineData("a Dispatch", false), InlineData("an engine", false), InlineData("loaded again", false)]
    [InlineData("a Dispatch", true), InlineData("an engine", true), InlineData("loaded again", true)]
    public void The_page_goes_with_the_next_flight(string next, bool restarted)
    {
        Land(Tools.SimBriefOffline);
        PutAway();
        Assert.NotNull(Now.Offer);
        if (restarted) Again();
        Look(2, Nothing);
        if (next == "a Dispatch") Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.SimBriefOffline), _now));
        if (next == "loaded again") _session.Handle(new SimFlightLoaded(_now, false, false));
        if (next == "an engine") _last = _last with { EnginesRunning = [true, false, null, null] };
        Look(3, Nothing);
        Assert.NotEqual(_id, Id);
        _session.Shutdown(_now);
        Assert.False(Kept.Ended!.OnStand);
    }

    /// <summary>The same as after "Done": what wayPoint started is closed once, and nothing of the others.</summary>
    [Theory]
    [InlineData("by itself", 0, true), InlineData("by itself", 0, false), InlineData("by itself", 3, true), InlineData("by itself, nothing started", 0, true)]
    [InlineData("Done", 0, true), InlineData("Done", 0, false), InlineData("Done", 3, true)]
    public void What_wayPoint_started_is_closed_after_a_restart_too(string how, int hours, bool closes)
    {
        _setup = _setup with { CloseTools = closes };
        RunKept run = new("abc", new(4711, 638_700_000_000, @"C:\Example\tool.exe"));
        RunKept[] started = how.EndsWith("started", StringComparison.Ordinal) ? [] : [run];
        void Closing(AppsAt at) => _session.ClosingSeen(null, kept: new(at, ["abc"]));
        Land(Tools.SimBriefOffline);
        Assert.Empty(_session.TakeRuns());
        PutAway();
        _session.KeepRuns(started, _now);
        if (how == "Done") Assert.Equal(CommandResult.Ok, _session.Done(_id, _now));
        _session.Shutdown(_now);
        _now = _now.AddHours(hours);
        _store.Dispose();
        _store = QuickStore.Open(_folder.Db);
        _session = Open();
        _session.Handle(new SimConnected(_now, "Example sim"));
        Look(2, Nothing);
        Assert.Equal(started, _session.TakeRuns());
        if (started.Length == 0) return;
        _session.KeepRuns(started, _now);
        Assert.Null(_session.TakeAppsLeft(_now));
        if (how != "Done") PageStands();
        // MSFS closes, and a restart cuts the round.
        _session.Handle(new SimClosed(_now));
        Closing(AppsAt.Open);
        Again(sim: false);
        Assert.Equal(["abc"], _session.TakeAppsLeft(_now)!);
        Assert.Equal(started, _session.TakeRuns());
        Closing(AppsAt.Closed);
        _session.KeepRuns([], _now);
        Again(sim: false);
        Assert.Null(_session.TakeAppsLeft(_now));
        Assert.Empty(_session.TakeRuns());
        if (how != "Done") PageStands();
    }

    [Fact]
    public void After_a_restart_its_page_goes_when_MSFS_was_started_again()
    {
        Land(Tools.SimBriefOffline);
        PutAway();
        _session.Shutdown(_now);
        var file = _store.Load(_id)!;
        file.State.SimStartedAt = _now.AddHours(-4);
        _store.Save(new(file, [], [], []));
        _session = Open();
        _session.Handle(new SimConnected(_now, "Example sim") { StartedAt = _now });
        Look(3, Nothing);
        Assert.NotEqual(_id, Id);
    }

    [Theory, InlineData("the tracker starts again"), InlineData("the aircraft is slewed away")]
    public void What_comes_after_it_was_put_away_changes_nothing_of_how_it_ended(string what)
    {
        Land();
        _client = Off;
        Assert.Equal(CommandResult.Ok, _session.ReportSent(_id, _now));
        PutAway();
        var (end, marks) = (Kept.End, Kept.ReportMarks);
        Assert.True(end!.Final);
        if (what.StartsWith("the tracker", StringComparison.Ordinal)) Log(TrackerSign.TrackingStarted);
        else _last = _last with { Slew = true, Latitude = _last.Latitude + 1 };
        Look(3, Nothing);
        _session.Shutdown(_now);
        Assert.Equal(end, Kept.End);
        if (what.StartsWith("the tracker", StringComparison.Ordinal)) Assert.Equal(marks, Kept.ReportMarks);
    }

    [Theory, InlineData("Done"), InlineData("Fly on"), InlineData("a planned flight")]
    public void What_the_pilot_did_first_stands(string what)
    {
        Land();
        Assert.Equal(CommandResult.Ok, _session.ReportSent(_id, _now));
        StillOpen();
        if (what == "Done") Assert.Equal(CommandResult.Ok, _session.Done(_id, _now));
        if (what == "Fly on") Assert.Equal(CommandResult.Ok, _session.FlyOn(_id, false, _now, _now - T0, _client).Result);
        if (what == "a planned flight") Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.SimBriefOffline), _now));
        _client = Off;
        Look(60, Nothing);
        Assert.Equal((false, null), (Kept.Ended!.OnStand, Over));
        Assert.Equal(what != "a planned flight", Now.Flight!.Closed);
    }
}
