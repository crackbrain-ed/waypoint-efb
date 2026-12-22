using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Forecast;

public sealed class ForecastPlugin : IPlugin
{
    public PluginManifest Manifest { get; } = new("forecast", "Forecast", PluginKind.Network, "1.0.13", PluginManifest.CurrentContract, "cloud", "slate",
        "The forecast and the warnings, from aviationweather.gov.")
    {
        Capabilities = [Capability.OutsideHttp],
        // Three reads a flight at its plan, and three at the top of descent.
        Sites = [new("RealWeather", "aviationweather.gov", TimeSpan.FromSeconds(1), 24, 96, "read the forecast", "read") { Hosts = ["aviationweather.gov"] }],
    };
}
