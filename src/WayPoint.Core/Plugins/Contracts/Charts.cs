namespace WayPoint.Core.Plugins.Contracts;

/// <summary>What a charts page is told of the flight: nothing but the way.</summary>
/// <param name="Route">The plan's route text, without the airports; null when the plan has none.</param>
public sealed record ChartsRoute(string From, string To, string? Route);

/// <summary>Where the pilot opens the charts of a route. The link is pressed by the pilot and never opened by wayPoint.</summary>
public interface ICharts : IRole
{
    /// <summary>A link on one of <see cref="PluginManifest.LinkHosts"/>. A pure function: it is asked with the plan's view.</summary>
    Answer<string> Link(ChartsRoute route);
}
