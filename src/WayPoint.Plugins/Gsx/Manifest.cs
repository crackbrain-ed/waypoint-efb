using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Gsx;

public sealed class GsxPlugin : IPlugin
{
    public PluginManifest Manifest { get; } = new("gsx", "GSX", PluginKind.App, "1.0.13", PluginManifest.CurrentContract, "truck", "sand",
        "Boarding, refuel and pushback progress.");
}
