using WayPoint.Core.Closing;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>wayPoint restarted at each point of a flight's end: the next step is made in full, and none is made twice.</summary>
public sealed class EndKeptTests : EndRunsSetUp
{
    private const string Sky = ProgramId.ActiveSky, Pega = ProgramId.Pegasus;
    private ToolClosing _closing = new();
    private readonly List<string> _closed = [];
    private ClosingWait? _guard = new(null);
    private bool _simRuns = true;
    private DateTimeOffset _started;

    private SavedState Kept => _store.Load(_id)!.State;
    private string _id = "";
    private AskView? Leave => Now.Flight?.Asks?.SingleOrDefault(a => a.Id == AskIds.Shown(AskId.Disconnect));

    private void Land(string name = "returned-flight-second", bool late = false, string scenario = Tools.VamsysVatsim)
    {
        Fly(name, trackedLate: late, scenario: scenario);
        _id = Id;
    }

    private void Again(bool sim = true)
    {
        Restart();
        (_closing, _started, _simRuns) = (new(), _now, sim);
        if (sim) _session.Handle(new SimConnected(_now, "Example sim"));
    }

    private void MsfsCloses()
    {
        _session.Handle(new SimClosed(_now));
        _simRuns = false;
    }

    /// <summary>Seconds of the closing as the worker makes them: what is to be asked is in the file before it is asked.</summary>
    private void Closing(int seconds, bool answers = true, LeftOpen? left = null)
    {
        for (var i = 0; i < seconds; i++)
        {
            _now = _now.AddSeconds(1);
            _session.Tick(_now);
            if (_session.TakeAppsOpen(_now) is { } open) _closing.StillOpen(open);
            if (_session.TakeAppsLeft(_now) is { } asked) _closing.GoOn(asked);
            Dictionary<string, bool?> running = new() { [Sky] = !answers || left is not null || !_closed.Contains(Sky), [Pega] = !_closed.Contains(Pega) };
            var guard = _session.ReportSettled is { } settled ? ClosingRules.WithReportSettled(_guard, settled.Report) : _guard;
            var ask = _closing.Step(new([Sky, Pega], true, _simRuns, _session.OffBlocksUnfinished(), running, new Dictionary<string, ClosingWait?> { [Pega] = guard })
                { SimLinked = _session.SimLinked, EndWaits = _session.EndWaits, AtGate = _session.KeptAtGate }, _now - T0);
            Seen();
            foreach (var tool in ask)
            {
                if (Now.Flight is not null) Assert.Contains(tool, Kept.Ended!.Apps!.Asked);
                _closed.Add(tool);
                if (answers) _closing.Answered(_closing.View()!.Round, tool, tool == Sky && left is { } why ? new(CloseResult.LeftOpen, why) : new(CloseResult.Closed));
            }
            Seen();
        }
    }

    [Fact]
    public void An_app_left_open_is_still_told_after_Done_and_a_restart_and_is_not_asked_again()
    {
        Land();
        Look(3, Looks.Empty.Told());
        Assert.Equal(CommandResult.Ok, _session.ReportSent(_id, _now));
        Closing(3);
        MsfsCloses();
        Closing(45, left: LeftOpen.Declined);
        Assert.Equal(CommandResult.Ok, _session.Done(_id, _now));
        Closing(2, left: LeftOpen.Declined);
        ClosingToolView Told() => Assert.Single(_closing.View()!.Tools);
        var (before, asked) = (Told(), _closed.Count);
        Assert.Equal((Sky, "leftOpen", "declined"), (before.Id, before.State, before.Why));
        Again(sim: false);
        Closing(60, left: LeftOpen.Declined);
        Assert.Equal((before, asked), (Told(), _closed.Count));
        // The flight itself is as it was: put away, and among the flown ones.
        Assert.Equal((true, false), (Now.Flight!.Closed, Now.FlightOpen));
        Assert.Contains(Now.Recent, r => r.Id == _id);
        // Closed by the pilot, nothing of it is told any more, nor after the next start.
        Closing(5);
        Assert.Null(_closing.View());
        Assert.Null(Kept.Ended!.Apps!.Left);
    }

    [Fact]
    public void One_of_the_pilots_own_apps_left_open_keeps_the_run_it_had()
    {
        Land();
        Look(3, Looks.Empty.Told());
        Assert.Equal(CommandResult.Ok, _session.ReportSent(_id, _now));
        LeftKept left = new("abc", "declined", true, App: true, new(4711, 638_700_000_000, @"C:\Example\tool.exe"));
        _session.ClosingSeen(null, StepCase.Made, false, kept: new(AppsAt.Closed, ["abc"]) { Left = [left] });
        Assert.Equal(CommandResult.Ok, _session.Done(_id, _now));
        Again(sim: false);
        Assert.Equal([left], _session.TakeAppsOpen(_now)!);
        Assert.Null(_session.TakeAppsOpen(_now));
        WayPoint.Core.Apps.AppStarts starts = new();
        starts.RanBefore(left.Id, left.Run!);
        Assert.Equal(left.Run, starts.Runs["abc"]);
    }

    private void Seen() => _session.ClosingSeen(_closing.View(), _closing.Over, _closing.Holds, kept: _closing.Kept);

    [Fact]
    public void With_the_report_open_nothing_is_pressed_or_disconnected_and_the_rest_follows_its_answer()
    {
        Land();
        Look(3, AtItsEnd);
        Again();
        Look(90, AtItsEnd);
        Look(90, Looks.Summary.Told());
        Assert.Equal((0, _started, true), (_acts.Count, Now.Flight!.StartedAgainAt, Now.Flight.EndOpen));
        Assert.Equal(CommandResult.Ok, _session.ReportSent(_id, _now));
        Look(9, Looks.Empty.Told());
        Assert.Empty(_acts);
        Look(20, Looks.Empty.Told());
        Assert.Equal(["Disconnect"], _acts);
        Assert.NotNull(Kept.Client!.OffAt);
        Assert.Equal((_id, null), (Now.Flight!.Id, Now.Flight.StartedAgainAt));
        // Nothing is left of it but its page.
        Again();
        Assert.Equal((_id, true, null), (Now.Flight!.Id, Now.Flight.AllOver, Now.Flight.StartedAgainAt));
    }

    [Fact]
    public void A_disconnect_cut_in_its_countdown_counts_in_full_and_one_that_was_asked_is_not_asked_again()
    {
        Land(scenario: Tools.SimBriefVatsim);
        Look(7, AtItsEnd);
        Assert.NotNull(Leave!.Countdown);
        Again();
        Look(10, AtItsEnd);
        Assert.Empty(_acts);
        Look(1, AtItsEnd);
        Assert.Equal(["Disconnect"], _acts);
        // It went out, and the client never said what came of it.
        _client = Connected;
        _session.Shutdown(_now);
        Again();
        Look(60, AtItsEnd);
        Assert.Equal((1, "Not known if vPilot disconnected. Look there."), (_acts.Count, Leave!.Line));
        _client = new ClientState.Disconnected();
        Look(2, AtItsEnd);
        Assert.NotNull(Kept.Client!.OffAt);
        Again();
        Assert.Equal((_id, true), (Now.Flight!.Id, Now.Flight.AllOver));
    }

    [Fact]
    public void A_disconnect_the_pilot_stopped_leaves_the_client_on_after_a_restart()
    {
        Land(scenario: Tools.SimBriefVatsim);
        Look(5, AtItsEnd);
        Assert.Equal(CommandResult.Ok, _session.StopClient(_id, Leave!.Countdown!.Round, _now));
        Assert.True(Kept.Client is { LeftOn: true, DisconnectUsedAt: not null, OffAt: null });
        _setup = _setup with { CloseTools = true };
        Again();
        Assert.Equal(_id, _session.FlightId);
        Look(60, AtItsEnd);
        Assert.Equal((0, null), (_acts.Count, Leave?.Countdown));
    }

    [Fact]
    public void With_the_client_closed_while_wayPoint_was_away_no_step_is_left_to_name_the_restart()
    {
        Land(scenario: Tools.SimBriefVatsim);
        Look(2, AtItsEnd);
        Again();
        Assert.Equal(_started, Now.Flight!.StartedAgainAt);
        _client = new ClientState.None();
        Look(2, AtItsEnd);
        Assert.Equal((_id, null), (Now.Flight!.Id, Now.Flight.StartedAgainAt));
    }

    [Theory]
    [InlineData("put away")]
    [InlineData("another evening")]
    [InlineData("the clock set back")]
    [InlineData("another place")]
    [InlineData("MSFS started again")]
    public void What_is_no_longer_this_flights_end_does_not_go_on(string what)
    {
        Land(scenario: Tools.SimBriefVatsim);
        Look(2, AtItsEnd);
        if (what == "put away") Assert.Equal(CommandResult.Ok, _session.Done(_id, _now));
        if (what is "another evening" or "the clock set back" or "MSFS started again")
        {
            _session.Shutdown(_now);
            var began = _now.AddHours(-4);
            if (what == "MSFS started again")
            {
                var file = _store.Load(_id)!;
                file.State.SimStartedAt = began;
                _store.Save(new(file, [], [], []));
                began = _now;
            }
            _now = what == "another evening" ? _now.AddHours(3) : what == "the clock set back" ? _now.AddDays(-1) : _now;
            _store.Dispose();
            _store = QuickStore.Open(_folder.Db);
            _session = Open();
            _session.Handle(new SimConnected(_now, "Example sim") { StartedAt = began });
        }
        else Again();
        if (what == "another place") _last = _last with { Latitude = _last.Latitude + 1 };
        Look(60, AtItsEnd);
        Assert.NotEqual(_id, _session.FlightId);
        Assert.Empty(_acts);
    }

    [Fact]
    public void Apps_cut_in_their_countdown_count_in_full_and_close_once()
    {
        Land();
        Assert.Equal(CommandResult.Ok, _session.ReportSent(_id, _now));
        Closing(1);
        MsfsCloses();
        Closing(20);
        Assert.Equal((AppsAt.Open, 0), (Kept.Ended!.Apps!.Is, _closed.Count));
        Again(sim: false);
        Closing(30);
        Assert.Empty(_closed);
        Closing(3);
        Assert.Equal([Sky, Pega], _closed);
        Assert.Equal(AppsAt.Closed, Kept.Ended!.Apps!.Is);
        Again(sim: false);
        Closing(60);
        Assert.Equal(2, _closed.Count);
    }

    [Fact]
    public void An_app_that_was_asked_is_not_asked_again_and_the_tracker_waits_for_its_report()
    {
        Land();
        _guard = new("notReported");
        Closing(1);
        MsfsCloses();
        Closing(33, answers: false);
        Assert.Equal([Sky], _closed);
        Again(sim: false);
        Closing(120, answers: false);
        Assert.Equal([Sky], _closed);
        Assert.Contains(_closing.View()!.Tools, t => t is { Id: Pega, State: "waiting", Why: "notReported" });
        Assert.Contains(_closing.View()!.Tools, t => t is { Id: Sky, State: "leftOpen", Why: "stillOpen" });
        // The pilot's word lets it go.
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(_id, AskId.TrackerComplete, _now));
        Closing(5, answers: false);
        Assert.Equal([Sky, Pega], _closed);
    }

    [Theory]
    [InlineData("kept open")]
    [InlineData("a new Dispatch")]
    [InlineData("too long ago")]
    [InlineData("the clock set back")]
    public void Apps_that_stay_open_stay_open_after_a_restart(string what)
    {
        Land();
        Assert.Equal(CommandResult.Ok, _session.ReportSent(_id, _now));
        Closing(1);
        MsfsCloses();
        Closing(10);
        if (what == "kept open") Assert.True(_closing.Keep(_closing.View()!.Round));
        Seen();
        if (what == "a new Dispatch")
        {
            Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysVatsim), _now));
            Assert.Equal(CommandResult.Ok, _session.Cancel(Id, _now));
        }
        if (what is "kept open" or "a new Dispatch") Assert.Equal(AppsAt.KeptOpen, Kept.Ended!.Apps!.Is);
        _session.Shutdown(_now);
        if (what == "too long ago") _now = _now.AddMinutes(31);
        if (what == "the clock set back") _now = _now.AddDays(-1);
        Again(sim: false);
        Closing(60);
        Assert.Empty(_closed);
    }

    [Fact]
    public void With_the_question_of_the_end_open_nothing_goes_on_before_its_answer()
    {
        Land("returned-flight");
        Closing(1);
        MsfsCloses();
        Closing(40);
        Again(sim: false);
        Closing(60);
        Look(60, AtItsEnd);
        Assert.Equal((0, 0, true, EndWhy.Returned), (_closed.Count, _acts.Count, _session.EndWaits, Now.Flight!.EndQuestion!.Why));
        Assert.Equal(CommandResult.Ok, _session.AnswerEnd(_id, EndSaid.NoReport, _now));
        Closing(35);
        Assert.Equal([Sky, Pega], _closed);
        Again(sim: false);
        Closing(60);
        Assert.Equal((2, EndSaid.NoReport), (_closed.Count, Kept.EndAnswer!.Said));
    }

    [Theory]
    [InlineData(EndSaid.SendIt, false)]
    [InlineData(EndSaid.SendIt, true)]
    [InlineData(EndSaid.NoReport, false)]
    [InlineData(EndSaid.NoReport, true)]
    public void Answered_after_MSFS_closed_the_flight_comes_back_on_its_stand(EndSaid said, bool closed)
    {
        Land("returned-flight");
        Closing(1);
        MsfsCloses();
        Closing(40);
        Assert.Equal(CommandResult.Ok, _session.AnswerEnd(_id, said, _now));
        if (closed && said == EndSaid.SendIt) Assert.Equal(CommandResult.Ok, _session.ReportSent(_id, _now));
        if (closed) Closing(40);
        Assert.Equal((true, closed ? AppsAt.Closed : AppsAt.Open), (Kept.Ended!.OnStand, Kept.Ended.Apps!.Is));
        Again(sim: false);
        var open = said == EndSaid.SendIt && !closed;
        Assert.Equal((_id, false, open, open), (Now.Flight!.Id, Now.Flight.Closed, _session.EndWaits, Now.Flight.Report is not null));
        Closing(60);
        Look(10, AtItsEnd);
        Assert.Equal((open ? 0 : 2, 0), (_closed.Count, _acts.Count));
        // The client is still connected as this flight, and the page's way on takes it off.
        Assert.Equal(!open, Now.Flight!.DisconnectsOnNext);
        if (!open) return;
        Assert.Equal(CommandResult.Ok, _session.ReportSent(_id, _now));
        Closing(40);
        Assert.Equal([Sky, Pega], _closed);
    }

    [Theory, InlineData(true), InlineData(false)]
    public void A_flight_file_of_an_older_version_opens_as_before(bool reportOpen)
    {
        Land();
        Look(2, AtItsEnd);
        if (!reportOpen) Assert.Equal(CommandResult.Ok, _session.ReportSent(_id, _now));
        _session.Shutdown(_now);
        var old = _store.Load(_id)!;
        old.State.Ended = null;
        _store.Save(new(old, [], [], []));
        _store.Dispose();
        _store = QuickStore.Open(_folder.Db);
        _session = Open();
        _session.Handle(new SimConnected(_now, "Example sim"));
        Assert.Equal(reportOpen ? _id : null, _session.FlightId);
        if (!reportOpen) return;
        Assert.Null(Now.Flight!.StartedAgainAt);
        Assert.Equal(CommandResult.Ok, _session.ReportSent(_id, _now));
        Look(60, Looks.Empty.Told());
        Assert.Empty(_acts);
        Assert.NotNull(Kept.Ended!.OverAt);
    }
}
