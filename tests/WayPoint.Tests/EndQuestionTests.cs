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
            var state = ((StoredFlight)typeof(FlightSession).GetField("_flight", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(_session)!).State;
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
                _ => state.ReportMarks,
            };
        });
        Assert.Equal((why, true, false, null), (Asked!.Why, Asked.AsksReport, Asked.Later, Asked.SendItAt));
    }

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
        var (result, command) = _session.DisconnectAtEnd(Id, _now, _now - T0, _client);
        Assert.Equal((CommandResult.Ok, false), (result, command!.Connect));
        _client = new ClientState.Disconnected();
        Look(60, AtItsEnd);
        Assert.Equal((why, false, false), (Asked!.Why, Asked.Connected, Asked.CanDisconnect));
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
        Assert.Equal((null, null), (_session.FlightId, Now.UnsentReport));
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
        Assert.Equal(CommandResult.AskClosed, _session.AnswerEnd(Id, EndSaid.NoReport, _now));
        Assert.Equal(CommandResult.Ok, _session.End(Id, _now));
    }
}
