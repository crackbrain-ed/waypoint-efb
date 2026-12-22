using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Plans;

/// <summary>Where the pilot opens the charts of a plan's route: a link to press, never opened by wayPoint.</summary>
public static class ChartsLink
{
    /// <summary>The plugin's link; null without a plugin, without both airports, and for one that leads anywhere but to its own page.</summary>
    /// <param name="settled">False: the plugin could not tell this time.</param>
    public static string? Of(PlanSummary plan, Filled<ICharts>? charts, out bool settled)
    {
        settled = true;
        if (charts is null) return null;
        var said = charts.Ask(p => p.Link(new(plan.Origin.Icao, plan.Destination.Icao, plan.Route)));
        settled = said.Known || !said.Given;
        return said.Is(out var link) ? PluginLink.Of(charts.Plugin.Manifest!, link) : null;
    }
}
