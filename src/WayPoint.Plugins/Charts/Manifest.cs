using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Charts;

public sealed class ChartsPlugin : IPlugin
{
    public PluginManifest Manifest { get; } = new("charts", "Navigraph Charts", PluginKind.Network, "1.0.13", PluginManifest.CurrentContract, "map", "azure",
        "Opens tonight's route in Navigraph Charts, in your browser.");
}
