using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>An engine, a movement or a new load while the end of a flight still runs is the next flight, and the old end stays its own.</summary>
public sealed class NextMovementTests : ReportKeptSetUp
{
    private string _old = "";
    private SimSample Engines => _parked with { EnginesRunning = [true, true, null, null] };

    private void Next(string how)
    {
        if (how == "load") _session.Handle(new SimFlightLoaded(At(++_now), false, false));
        _parked = how switch { "engine" => Engines, "movement" => _parked with { GroundSpeedKt = 8 }, _ => _parked };
        Second();
        Assert.NotEqual(_old, _session.FlightId);
    }

    private string Completed()
    {
        var id = Fly();
        Log(TrackerSign.Completed);
        return id;
    }

    private void Submitted()
    {
        _old = Completed();
        Assert.Equal(TrackerStep.Complete, Turns(End()));
        Assert.Equal(TrackerStep.Submit, Turns(Looks.Summary));
    }

    /// <summary>What the worker does each second for a report on its way out.</summary>
    private void Follow(PegasusLook look, params TrackerSign[] signs)
    {
        for (var i = 0; i < 5; i++)
        {
            Second();
            var at = TimeSpan.FromSeconds(_now);
            Assert.Null(_session.TrackerTurn(At(_now), at, true, true, look.Told(), _session.TrackerLogNow()));
            if (_session.OvertakenWants(At(_now), at) is not { } wants) continue;
            Assert.Equal((_old, "pegasus"), (wants.FlightId, wants.Tracker));
            _session.TrackerArrived(_old, new(true, signs), At(_now));
            signs = [];
            _session.OvertakenSeen(_old, true, look.Told(), _session.OvertakenLog(_old), At(_now), at);
        }
    }

    private FlightReport Report(string id) => _store.Load(id)!.State.Report!;

    [Theory]
    [InlineData("engine")]
    [InlineData("movement")]
    [InlineData("load")]
    public void The_rows_go_to_the_next_flight_and_the_old_report_and_its_correction_keep_their_id(string how)
    {
        _old = Fly();
        _session.Tick(At(++_now));
        _session.Shutdown(At(_now));
        var (rows, ended) = (_store.LoadTrack(_old).Count, _store.Load(_old)!.EndedAt);
        var began = _now + 1;
        Next(how);
        for (var i = 0; i < 60; i++) Second();
        Assert.Null(Snap().Flight!.Report);
        _session.Shutdown(At(_now));

        var next = _session.FlightId!;
        Assert.Equal((rows, ended, FlightStatus.Completed), (_store.LoadTrack(_old).Count, _store.Load(_old)!.EndedAt, _store.Load(_old)!.Status));
        Assert.True(_store.LoadTrack(next).Count > 0);
        Assert.True(_store.Load(next)!.StartedAt >= At(began));
        Assert.Equal((FlightStatus.Open, null), (_store.Load(next)!.Status, _store.Load(next)!.State.Report));
        Assert.Equal((_old, "XAMPLE1"), (Snap().UnsentReportFlight, Snap().UnsentReport));
        Assert.True(_session.ReminderOpens(_old));

        Assert.Equal(CommandResult.Ok, _session.CorrectEnd(_old, new(EndAs.Stopped, null, null), At(_now)));
        Assert.Equal(CommandResult.NoFlight, _session.SendReport(_old, At(_now)));
        Assert.Equal(CommandResult.Ok, _session.ReportSent(_old, At(_now)));
        Assert.Equal((ReportIs.Sent, SaidBy.Pilot), (Report(_old).Is, Report(_old).By));
        Assert.NotNull(_store.Load(_old)!.State.Corrected);
        Assert.Equal((null, null), (_store.Load(next)!.State.Corrected, _store.Load(next)!.State.Report));
        Assert.Equal((next, null), (_session.FlightId, Snap().UnsentReportFlight));
    }

    /// <summary>Its Complete Flight counts down, or was just pressed: neither goes on over the next flight.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Nothing_more_is_pressed_for_the_old_end(bool completed)
    {
        _old = Completed();
        if (completed) Assert.Equal(TrackerStep.Complete, Turns(End()));
        else
        {
            for (var i = 0; i < 90 && Snap().Tracker is null; i++) Assert.Null(Turns(End(), 1));
            Assert.Equal("complete", Snap().Tracker!.Step);
        }
        var given = _presses;
        Next("engine");
        foreach (var look in new[] { End(), Looks.Summary, End(FlightMatch.Differs) }) Assert.Null(Turns(look, 40));
        Assert.Equal(given, _presses);
        Assert.False(_session.StillHandling(_old, TrackerStep.Complete, At(_now)));
        Assert.False(_session.StillHandling(_old, TrackerStep.Submit, At(_now)));
        Assert.Equal(_old, Snap().UnsentReportFlight);
    }

    [Theory]
    [InlineData("engine")]
    [InlineData("load")]
    public void A_report_on_its_way_out_is_still_seen_sent_and_only_for_its_flight(string how)
    {
        Submitted();
        Next(how);
        Assert.Equal((ReportIs.MayBeSent, _old), (Report(_old).Is, Snap().UnsentReportFlight));
        Assert.True(_session.LeftOpen(At(_now)) is { MayBeSent: true, Callsign: "XAMPLE1" });
        Follow(Looks.Empty, TrackerSign.ReportSending);
        Assert.Equal((ReportIs.Sent, SaidBy.TrackerLog), (Report(_old).Is, Report(_old).By));
        Assert.Equal((null, null), (Snap().UnsentReportFlight, _session.LeftOpen(At(_now))));
        Assert.Null(Snap().Flight!.Report);
        _session.Shutdown(At(_now));
        Assert.Null(_store.Load(_session.FlightId!)!.State.Report);
    }

    [Theory]
    [InlineData("no line")]
    [InlineData("another flight in the window")]
    [InlineData("the next one is tracked")]
    [InlineData("answered")]
    [InlineData("late")]
    public void What_is_not_proven_for_the_old_flight_stays_the_pilots(string what)
    {
        Submitted();
        Next("engine");
        if (what == "answered") Assert.Equal(CommandResult.Ok, _session.ReportSent(_old, At(_now)));
        if (what == "late") _now += 130;
        Follow(what.StartsWith("another", StringComparison.Ordinal) ? End(FlightMatch.Differs) : Looks.Empty,
            what switch { "no line" => [], "the next one is tracked" => [TrackerSign.TrackingStarted, TrackerSign.ReportSending], _ => [TrackerSign.ReportSending] });
        Assert.Equal(what == "answered" ? (ReportIs.Sent, SaidBy.Pilot) : (ReportIs.MayBeSent, SaidBy.WayPoint), (Report(_old).Is, Report(_old).By));
        Assert.Equal(what == "answered" ? null : _old, Snap().UnsentReportFlight);
    }

    [Fact]
    public void A_Submit_that_was_not_made_is_written_on_its_own_flight()
    {
        Submitted();
        Next("engine");
        _session.TrackerAnswered(_old, TrackerStep.Submit, new(PressResult.NotPressed), TimeSpan.FromSeconds(_now));
        Assert.Equal((ReportIs.NotSent, SaidBy.WayPoint), (Report(_old).Is, Report(_old).By));
        Assert.Equal((_old, false), (Snap().UnsentReportFlight, _session.LeftOpen(At(_now))!.MayBeSent));
        Assert.Null(_session.OvertakenWants(At(_now), TimeSpan.FromSeconds(_now)));
        _session.Shutdown(At(_now));
        Assert.Null(_store.Load(_session.FlightId!)!.State.Report);
    }

    [Fact]
    public void An_exit_asks_for_the_report_until_it_is_answered()
    {
        _old = Completed();
        Assert.Equal((new EndLeftOpen(false, true, false, true, "XAMPLE1", "Pegasus"), true), (_session.LeftOpen(At(_now)), _session.EndAsksPilot));
        Next("engine");
        // The next flight is under way, so a closed window keeps wayPoint running.
        Assert.Equal((new EndLeftOpen(false, true, false, false, "XAMPLE1", "Pegasus"), false, true), (_session.LeftOpen(At(_now)), _session.EndAsksPilot, _session.FlightUnderWay));
        Assert.Equal(CommandResult.Ok, _session.ReportSent(_old, At(_now)));
        Assert.Null(_session.LeftOpen(At(_now)));
    }

    /// <summary>A Dispatch, unlike a movement, is the pilot's own step past the reminder on the same page.</summary>
    [Fact]
    public void A_Dispatch_over_the_reminder_leaves_nothing_for_an_exit_to_ask()
    {
        _old = Completed();
        Next("load");
        Assert.NotNull(_session.LeftOpen(At(_now)));
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysOffline), At(++_now)));
        Assert.Equal((null, _old), (_session.LeftOpen(At(_now)), Snap().UnsentReportFlight));
    }
}

/// <summary>The client and the question at the end of a flight that another one began over.</summary>
public sealed class NextMovementEndTests : EndRunsSetUp
{
    [Fact]
    public void The_client_the_next_flight_uses_is_not_disconnected_for_the_last_one()
    {
        Fly("returned-flight-second", scenario: Tools.SimBriefVatsim);
        var old = Id;
        Look(2, AtItsEnd);
        Assert.Empty(_acts);
        _last = _last with { EnginesRunning = [true, true, null, null] };
        Look(90, AtItsEnd);
        Assert.NotEqual(old, Id);
        Assert.Empty(_acts);
        Assert.Equal((false, null), (_session.Disconnecting, Now.StillConnected));
    }

    [Fact]
    public void An_unanswered_question_is_what_an_exit_asks_about()
    {
        Fly("returned-flight");
        Look(3, AtItsEnd);
        Assert.NotNull(Now.Flight!.EndQuestion);
        Assert.True(_session.LeftOpen(_now) is { Asks: true, Report: true, Callsign: "XAMPLE1" });
        Assert.True(_session.EndAsksPilot);
        Assert.Equal(CommandResult.Ok, _session.AnswerEnd(Id, EndSaid.NoReport, _now));
        Assert.Equal((null, false), (_session.LeftOpen(_now), _session.EndAsksPilot));
    }

    /// <summary>It is the same flight still, and an exit would stop its recording: no question of its end says that.</summary>
    [Fact]
    public void Parked_elsewhere_with_its_engines_on_again_the_flight_is_under_way()
    {
        Fly("returned-flight");
        Look(3, AtItsEnd);
        var (id, parked) = (Id, _last);
        _last = parked with { EnginesRunning = [true, true, null, null] };
        Look(1, AtItsEnd);
        Assert.Equal((id, null, false, true), (Id, _session.LeftOpen(_now), _session.EndAsksPilot, _session.FlightUnderWay));
        _last = parked;
        Look(1, AtItsEnd);
        Assert.True(_session.EndAsksPilot);
    }

    [Fact]
    public void Parked_as_planned_with_the_question_open_an_engine_start_is_the_next_flight()
    {
        Fly("returned-flight-second", trackedLate: true);
        Look(3, AtItsEnd);
        var old = Id;
        Assert.NotNull(Now.Flight!.EndQuestion);
        _last = _last with { EnginesRunning = [true, true, null, null] };
        Look(1, AtItsEnd);
        Assert.NotEqual(old, Id);
        Assert.Equal((old, null), (Now.UnsentReportFlight, Now.Flight!.EndQuestion));
    }

    /// <summary>The pilot sent it while parked elsewhere, and another aircraft moved before the window was looked at again.</summary>
    [Fact]
    public void A_report_sent_while_parked_elsewhere_is_proven_over_the_next_flight()
    {
        Fly("returned-flight");
        Look(10, AtItsEnd);
        var old = Id;
        Log(TrackerSign.ReportSending);
        Look(1, AtItsEnd);
        _session.Handle(new SimClosed(_now));
        _session.Handle(new SimConnected(_now, "MSFS 2024"));
        _session.Handle(new SimRunning(_now, true));
        _last = _last with { AircraftTitle = "Example Propliner", Latitude = _last.Latitude + 1 };
        Look(3, AtItsEnd);
        Assert.Equal(old, Id);
        _last = _last with { GroundSpeedKt = 10 };
        Look(1, AtItsEnd);
        Assert.NotEqual(old, Id);
        Assert.Equal((FlightStatus.Completed, ReportIs.MayBeSent), (_store.Load(old)!.Status, _store.Load(old)!.State.Report!.Is));
        for (var i = 0; i < 5; i++)
        {
            Look(1, AtItsEnd);
            if (_session.OvertakenWants(_now, _now - T0) is { } wants) _session.OvertakenSeen(wants.FlightId, true, Looks.Empty.Told(), _session.OvertakenLog(old), _now, _now - T0);
        }
        Assert.Equal((ReportIs.Sent, SaidBy.TrackerLog), (_store.Load(old)!.State.Report!.Is, _store.Load(old)!.State.Report!.By));
        Assert.Null(Now.Flight!.Report);
    }
}
