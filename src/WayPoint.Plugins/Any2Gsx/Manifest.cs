using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Any2Gsx;

public sealed class Any2GsxPlugin : IPlugin
{
    public PluginManifest Manifest { get; } = new("any2gsx", "Any2GSX", PluginKind.App, "1.0.13", PluginManifest.CurrentContract, "fuel", "copper",
        "The loading phase, and which plan it holds.")
    {
        Capabilities = [Capability.SimRead],
        Variables = [new("port", "L:ANY2GSX_API_PORT", "number", 0, 65535) { FixtureField = "any2gsxPort" }],
    };
}
