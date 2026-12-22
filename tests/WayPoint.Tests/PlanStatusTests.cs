using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Tests.Plugins;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The one status line in "The plan", in its order: the problem wins.</summary>
public sealed partial class PlanFlowTests
{
    private static (string State, string Line)? Line(PlanFlow flow) =>
        flow.ReadView.Status is { } s ? (s.State, s.Line) : null;

    private static readonly (string, string)? Current = ("current", "Plan is current");
    private static readonly (string, string)? CantTell = ("cantTell", "Plan not read again yet");
    private static readonly (string, string)? OtherFlight = ("otherFlight", "SimBrief's latest plan is another flight");
    private static readonly (string, string)? OtherInAny2Gsx = ("any2GsxOther", "Any2GSX holds another plan");
    private static readonly (string, string)? NewerForThis = ("cantTell", "Can't tell: SimBrief has a newer plan for this flight");

    private static PlanAnswer NewerTonight(PlanFlow flow) => new PlanAnswer.Got(flow.Picked! with { RequestId = "900000077" }, "{}");

    [Fact]
    public void There_is_no_status_without_a_plan_while_the_plan_is_asked_for_or_after_not_this_time()
    {
        Assert.Null(Line(Flow()));
        var differs = Flow();
        differs.Read(Plans.Read("differs.json", Static), At(40));
        Assert.Null(Line(differs));
        var skipped = Flow();
        skipped.Skip(AskId.MakePlan, At(1));
        Assert.Null(Line(skipped));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_plan_just_read_is_current_until_any2gsx_holds_another(bool ticked)
    {
        var flow = ticked ? Picked() : Picked(ProgramId.SimBrief, ProgramId.Msfs2024);
        Assert.Equal(Current, Line(flow));
        foreach (var silent in new[] { WayPoint.Core.Plugins.Contracts.Answer.CantTell<WayPoint.Core.Plugins.Contracts.LoadingStatus>("off"), Status(0), Status(900000002) })
        {
            flow.LoaderSaid(silent, At(41));
            Assert.Equal(Current, Line(flow));
        }
        flow.LoaderSaid(Status(5), At(42));
        Assert.Equal(ticked ? OtherInAny2Gsx : Current, Line(flow));
    }

    [Fact]
    public void Another_flight_in_simbrief_wins_over_any2gsx_and_any2gsx_over_a_newer_plan_for_this_flight()
    {
        var other = Picked();
        other.LoaderSaid(Status(5), At(41));
        other.Read(Plans.Read("older.json", Static), At(50));
        Assert.Equal(OtherFlight, Line(other));

        var newer = Picked();
        newer.Read(NewerTonight(newer), At(50));
        Assert.Equal(NewerForThis, Line(newer));
        newer.LoaderSaid(Status(900000002), At(51));
        Assert.Equal(NewerForThis, Line(newer));
        newer.LoaderSaid(Status(5), At(52));
        Assert.Equal(OtherInAny2Gsx, Line(newer));
    }

    [Fact]
    public void A_plan_from_the_file_is_no_reading_and_a_failed_read_says_nothing()
    {
        var first = Picked();
        PlanFlow Restored()
        {
            var flow = Flow();
            flow.Restore(first.Record, first.Rewrite().Select((e, i) => new EventRow(i, e.At, e.Kind, e.Detail, 0)).ToList());
            return flow;
        }

        var flow = Restored();
        Assert.Equal(CantTell, Line(flow));
        flow.Read(new PlanAnswer.Got(flow.Picked!, "{}"), At(60));
        Assert.Equal(Current, Line(flow));
        flow.Checking();
        Assert.Equal(Current, Line(flow));
        flow.Read(new PlanAnswer.NoAnswer("No answer from SimBrief"), At(70));
        Assert.Equal(CantTell, Line(flow));
        flow.Checking();
        Assert.Equal(CantTell, Line(flow));

        var held = Restored();
        held.LoaderSaid(Status(900000002), At(60));
        Assert.Equal(Current, Line(held));
    }
}
