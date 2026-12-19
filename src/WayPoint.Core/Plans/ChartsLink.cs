namespace WayPoint.Core.Plans;

/// <summary>
/// Navigraph Charts' own import page, in the pilot's browser. Each opening makes a new flight in the pilot's Navigraph list,
/// so it is a link to press and is never opened by wayPoint.
/// </summary>
public static class ChartsLink
{
    /// <summary>The whole route, or the two airports where the plan has no route text; null without both airports.</summary>
    public static string? Of(PlanSummary plan)
    {
        var (from, to) = (plan.Origin.Icao, plan.Destination.Icao);
        if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to)) return null;
        var route = string.IsNullOrWhiteSpace(plan.Route) ? $"{from} {to}" : $"{from} {plan.Route.Trim()} {to}";
        return "https://charts.navigraph.com/flights/import?route=" + Uri.EscapeDataString(route);
    }
}
