using System.Reflection;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The question at the end of a flight that did not end as planned, or whose report is in doubt.</summary>
public sealed class EndQuestionTests : EndRunsSetUp
{
    /// <summary>To the question of the end, with this reason. A doubt is put into the flight while it is in the air, as what was seen of it.</summary>
    private void FlyInto(EndWhy why)
    {
        Fly(why == EndWhy.Returned ? "returned-flight" : "returned-flight-second", trackedLate: why == EndWhy.TrackedLate, inTheAir: () =>
        {
            var state = Held;
            var marks = state.ReportMarks ?? new();
            if (why == EndWhy.TrackedBefore) state.TrackedBefore = true;
            if (why == EndWhy.LeftElsewhere) state.LeftFrom = new(-30, -25);
            if (why == EndWhy.LandedElsewhereFirst) state.FirstLanding = new("XEXC", _now, true);
            state.ReportMarks = why switch
            {
                EndWhy.SlewedDown => marks with { SlewedDown = true },
                EndWhy.Slewed => marks with { Slewed = new(-35, -20, false) },
                EndWhy.Interrupted => marks with { Interrupted = true },
                EndWhy.Froze => marks with { Froze = true },
                EndWhy.TrackerGone => marks with { TrackerGone = true },
                _ => state.ReportMarks,
            };
        });
        Assert.Equal((why, true, false, null), (Asked!.Why, Asked.AsksReport, Asked.Later, Asked.SendItAt));
    }

    /// <summary>"Disconnect now" did not work: it is said beside the question, and may be pressed again.</summary>
    private void DisconnectFails()
    {
        Assert.Equal(CommandResult.Ok, _session.DisconnectAtEnd(Id, _now, _now - T0, _client).Result);
        Assert.Null(Asked!.DisconnectSaid);
        _session.ClientAnswered(Id, false, ClientAnswer.Failed);
        Look(5, AtItsEnd);
        Assert.Equal(("vPilot did not disconnect. Disconnect there.", true), (Asked!.DisconnectSaid, Asked.CanDisconnect));
    }

    private SavedState Held => ((StoredFlight)typeof(FlightSession).GetField("_flight", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_session)!).State;
    private EndQuestionView? Asked => Now.Flight!.EndQuestion;
    private SavedState Kept => _store.Load(Id)!.State;

    [Theory]
    [InlineData(EndWhy.Returned)]
    [InlineData(EndWhy.TrackedBefore)]
    [InlineData(EndWhy.SlewedDown)]
    [InlineData(EndWhy.Slewed)]
    [InlineData(EndWhy.LeftElsewhere)]
    [InlineData(EndWhy.LandedElsewhereFirst)]
    [InlineData(EndWhy.Interrupted)]
    [InlineData(EndWhy.Froze)]
    [InlineData(EndWhy.TrackedLate)]
    [InlineData(EndWhy.TrackerGone)]
    public void Until_the_question_is_answered_nothing_is_sent_disconnected_or_closed(EndWhy why)
    {
        FlyInto(why);
        Assert.Contains(Now.Steps!, s => s.Step == StepId.EndQuestion);
        Look(90, AtItsEnd);
        Assert.Equal((why == EndWhy.Returned ? "XEXA" : "XEXB", "XEXB", "Pegasus", "vPilot", true, true),
            (Asked!.Landed, Asked.Planned, Asked.Tracker, Asked.Client, Asked.Connected, Asked.CanDisconnect));
        // "Later" is no answer.
        Assert.Equal(CommandResult.Ok, _session.EndLater(Id));
        Look(90, Looks.Summary.Told());
        Assert.Equal((true, 0, true), (Asked!.Later, _acts.Count, _session.EndWaits));

        // The disconnect that the pilot asks for is the only thing that goes.
        var before = Kept.Report;
        DisconnectFails();
        var (result, command) = _session.DisconnectAtEnd(Id, _now, _now - T0, _client);
        Assert.Equal((CommandResult.Ok, false), (result, command!.Connect));
        // Pressed again before the client answered.
        Assert.Equal((CommandResult.AskClosed, null), _session.DisconnectAtEnd(Id, _now, _now - T0, _client));
        _client = new ClientState.Disconnected();
        Look(60, AtItsEnd);
        Assert.Equal((why, false, false, null), (Asked!.Why, Asked.Connected, Asked.CanDisconnect, Asked.DisconnectSaid));
        Assert.Equal((0, true, before), (_acts.Count, _session.EndWaits, Kept.Report));
        Assert.NotNull(Kept.Client!.DisconnectUsedAt);

        _session.Handle(new SimClosed(_now));
        Look(60, AtItsEnd);
        Assert.Equal((0, true), (_acts.Count, _session.EndWaits));
    }

    [Theory]
    [InlineData(EndWhy.Returned)]
    [InlineData(EndWhy.TrackedLate)]
    public void After_Send_it_the_pilot_sends_the_report_and_the_end_runs_once_it_is_out(EndWhy why)
    {
        FlyInto(why);
        Assert.Equal(CommandResult.Ok, _session.AnswerEnd(Id, EndSaid.SendIt, _now));
        var at = _now;
        Assert.Equal((FlightStatus.Completed, at), (Now.Flight!.Status, Asked!.SendItAt));
        Look(90, AtItsEnd);
        Look(90, Looks.Summary.Told());
        Assert.Equal((0, true), (_acts.Count, _session.EndWaits));
        Assert.Equal(CommandResult.AskClosed, _session.AnswerEnd(Id, EndSaid.SendIt, _now));
        Assert.NotEqual(CommandResult.Ok, _session.SendReport(Id, _now));
        Assert.Equal(CommandResult.Ok, _session.ReportSent(Id, _now));
        Look(60, Looks.Empty.Told());
        Assert.Equal(["Disconnect"], _acts);
        Assert.Equal((null, false, ReportIs.Sent, new EndAnswer(EndSaid.SendIt, at)), (Asked, _session.EndWaits, Kept.Report!.Is, Kept.EndAnswer));
    }

    [Fact]
    public void After_Send_it_no_press_leaves_when_the_doubt_is_gone()
    {
        FlyInto(EndWhy.TrackedLate);
        Assert.Equal(CommandResult.Ok, _session.AnswerEnd(Id, EndSaid.SendIt, _now));
        Held.ReportMarks = null;
        Look(90, AtItsEnd);
        Look(90, Looks.Summary.Told());
        Assert.True(Held.End!.Final);
        Assert.Equal((0, true), (_acts.Count, _session.EndWaits));
    }

    [Fact]
    public void After_a_restart_the_pilots_disconnect_goes_for_a_flight_held_for_its_report_and_nothing_else()
    {
        FlyInto(EndWhy.TrackedLate);
        Restart();
        Look(60, AtItsEnd);
        Assert.Equal((0, true, true), (_acts.Count, Asked!.Connected, Asked.CanDisconnect));
        var before = Kept.Report;
        DisconnectFails();
        var (result, command) = _session.DisconnectAtEnd(Id, _now, _now - T0, _client);
        Assert.Equal((CommandResult.Ok, false), (result, command!.Connect));
        Look(5, AtItsEnd);
        Assert.Equal((CommandResult.AskClosed, null), _session.DisconnectAtEnd(Id, _now, _now - T0, _client));
        _client = new ClientState.Disconnected();
        Look(60, AtItsEnd);
        Assert.Equal((EndWhy.TrackedLate, false, false), (Asked!.Why, Asked.Connected, Asked.CanDisconnect));
        Assert.Equal((0, true, before, null), (_acts.Count, _session.EndWaits, Kept.Report, Kept.EndAnswer));
    }

    [Theory, InlineData(false), InlineData(true)]
    public void A_Dispatch_after_a_report_in_doubt_leaves_its_question_as_the_reminder_and_its_answer_in_the_file(bool answered)
    {
        FlyInto(EndWhy.TrackedLate);
        var id = Id;
        if (answered) Assert.Equal(CommandResult.Ok, _session.AnswerEnd(id, EndSaid.SendIt, _now));
        var answer = Kept.EndAnswer;
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysVatsim), _now));
        Assert.NotEqual(id, Id);
        var left = _store.Load(id)!.State;
        Assert.Equal((id, null, answer, answered, true), (Now.UnsentReportFlight, Asked, left.EndAnswer, left.EndAnswer is not null, left.Report!.Open));
        Assert.Equal(CommandResult.Ok, _session.ReportSent(id, _now));
        left = _store.Load(id)!.State;
        Assert.Equal((null, answer, ReportIs.Sent), (Now.UnsentReportFlight, left.EndAnswer, left.Report!.Is));
    }

    [Theory]
    [InlineData(EndWhy.Returned, false)]
    [InlineData(EndWhy.TrackedLate, false)]
    [InlineData(EndWhy.Returned, true)]
    public void No_report_makes_the_end_final_and_the_rest_of_it_runs(EndWhy why, bool afterSendIt)
    {
        FlyInto(why);
        if (afterSendIt) Assert.Equal(CommandResult.Ok, _session.AnswerEnd(Id, EndSaid.SendIt, _now));
        Assert.Equal(CommandResult.Ok, afterSendIt ? _session.SkipAsk(Id, AskId.TrackerComplete, _now) : _session.AnswerEnd(Id, EndSaid.NoReport, _now));
        Assert.Equal((ReportIs.None, SaidBy.Pilot), (Kept.Report!.Is, Kept.Report.By));
        Assert.Equal((true, SaidBy.Pilot, EndSaid.NoReport), (Kept.End!.Final, Kept.End.FinalBy, Kept.EndAnswer!.Said));
        Assert.Equal((null, null, false), (Asked, Now.Flight!.Report, _session.EndWaits));
        Look(60, AtItsEnd);
        Assert.Equal(["Disconnect"], _acts);
        Assert.Equal(CommandResult.Ok, _session.Done(Id, _now));
        Assert.Null(Now.UnsentReport);
    }

    [Theory]
    [InlineData(EndWhy.Returned)]
    [InlineData(EndWhy.TrackedLate)]
    public void The_question_stands_again_after_a_restart_and_an_answer_is_not_asked_for_twice(EndWhy why)
    {
        FlyInto(why);
        var id = Id;
        _session.EndLater(id);
        Restart();
        Assert.Equal((id, why, false), (Id, Asked!.Why, Asked.Later));
        Assert.Equal(CommandResult.Ok, _session.AnswerEnd(id, EndSaid.SendIt, _now));
        var answer = Kept.EndAnswer;
        Restart();
        Assert.Equal((id, answer!.At, answer), (Id, Asked!.SendItAt, Kept.EndAnswer));
        Assert.Equal(CommandResult.AskClosed, _session.AnswerEnd(id, EndSaid.NoReport, _now));
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.TrackerComplete, _now));
        Restart();
        // The client is still connected, so the flight is there for that alone.
        Assert.Equal((id, null, null, _now), (Id, Asked, Now.UnsentReport, Now.Flight!.StartedAgainAt));
    }

    [Fact]
    public void An_answer_for_another_flight_is_refused_and_a_Dispatch_names_the_question_first()
    {
        FlyInto(EndWhy.Returned);
        foreach (var said in Enum.GetValues<EndSaid>()) Assert.Equal(CommandResult.NoFlight, _session.AnswerEnd("example-9", said, _now));
        Assert.Equal(CommandResult.NoFlight, _session.EndLater("example-9"));
        Assert.Equal((CommandResult.NoFlight, null), _session.DisconnectAtEnd("example-9", _now, _now - T0, _client));
        Assert.Equal((EndWhy.Returned, false, null, null), (Asked!.Why, Asked.Later, Kept.EndAnswer, Kept.Client?.DisconnectUsedAt));

        Assert.Equal(CommandResult.EndAsked, _session.Start(Plans.Start(Tools.VamsysVatsim), _now));
        Assert.Equal(CommandResult.Ok, _session.AnswerEnd(Id, EndSaid.NoReport, _now));
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysVatsim), _now));
    }

    [Fact]
    public void Without_a_tracker_the_question_asks_for_no_report()
    {
        Fly("returned-flight", scenario: Tools.SimBriefVatsim);
        Assert.Equal((EndWhy.Returned, false, null), (Asked!.Why, Asked.AsksReport, Asked.Tracker));
        Assert.Equal(CommandResult.EndAsked, _session.Start(Plans.Start(Tools.VamsysVatsim), _now));
        Assert.Equal(CommandResult.AskClosed, _session.AnswerEnd(Id, EndSaid.NoReport, _now));
        Assert.Equal(CommandResult.Ok, _session.End(Id, _now));
    }
}
