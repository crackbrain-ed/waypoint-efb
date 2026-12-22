using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.ActiveSky;

public sealed class ActiveSkyPlugin : IPlugin
{
    public PluginManifest Manifest { get; } = new("activeSky", "Active Sky", PluginKind.App, "1.0.13", PluginManifest.CurrentContract, "cloud", "cyan",
        "Started for you before MSFS, so the weather is ready.");
}
