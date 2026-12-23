using WayPoint.Core.Network;
using WayPoint.Core.Plans;

namespace WayPoint.Tests.Plugins;

/// <summary>A planner that gives no alternate has not said that there is none.</summary>
public sealed class AlternateNotToldTests
{
    [Fact]
    public void An_alternate_the_planner_does_not_give_can_t_be_told()
    {
        PlanSummary plan = Tests.Plans.Read("matching.json", "wp-1").Plan with { Alternate = null };
        var filed = new Filing("WPT101", plan.Origin.Icao, plan.Destination.Icao, "XEXC", null, null, null, null);
        var verdict = FilingComparison.Judge(plan, filed);
        Assert.DoesNotContain(verdict.Differences, d => d.Field == "alternate");
        Assert.Contains("alternate", verdict.CantTell);
    }
}
