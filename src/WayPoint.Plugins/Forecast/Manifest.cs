using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Forecast;

public sealed class ForecastPlugin : IPlugin
{
    public PluginManifest Manifest { get; } = new("forecast", "Forecast", PluginKind.Network, "1.0.13", PluginManifest.CurrentContract, "cloud", "slate",
        "The forecast and the warnings, from aviationweather.gov.");
}
