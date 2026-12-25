using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Charts;

/// <summary>
/// Navigraph Charts' own import page. Each opening makes a new flight in the pilot's Navigraph list, so it is a link to press.
/// </summary>
public sealed class ChartsPlugin : IPlugin, ICharts
{
    private const string Host = "charts.navigraph.com";

    public PluginManifest Manifest { get; } = new("charts", "Navigraph Charts", PluginKind.Network, "1.0.13", PluginManifest.CurrentContract, "map", "azure",
        "Opens tonight's route in Navigraph Charts, in your browser.") { LinkHosts = [Host], WhenOff = "No Charts link anywhere, whatever \"Show the Charts button\" in Look says." };

    /// <summary>The whole route, or the two airports where the plan has no route text; none without both airports.</summary>
    public Answer<string> Link(ChartsRoute route)
    {
        var (from, to) = (route.From, route.To);
        if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to)) return Answer.NotGiven<string>();
        var way = string.IsNullOrWhiteSpace(route.Route) ? $"{from} {to}" : $"{from} {route.Route.Trim()} {to}";
        return Answer.Of($"https://{Host}/flights/import?route=" + Uri.EscapeDataString(way));
    }
}
