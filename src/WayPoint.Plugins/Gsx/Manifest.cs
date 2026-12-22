using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Gsx;

public sealed class GsxPlugin : IPlugin
{
    public PluginManifest Manifest { get; } = new("gsx", "GSX", PluginKind.App, "1.0.13", PluginManifest.CurrentContract, "truck", "sand",
        "Boarding, refuel and pushback progress.")
    {
        Capabilities = [Capability.SimRead],
        Variables =
        [
            new("refuel", "L:FSDT_GSX_REFUELING_STATE", "number", 0, 65535) { FixtureField = "gsxRefuel" },
            new("boarding", "L:FSDT_GSX_BOARDING_STATE", "number", 0, 65535) { FixtureField = "gsxBoarding" },
            new("boarded", "L:FSDT_GSX_NUMPASSENGERS_BOARDING_TOTAL", "number", 0, 65535) { FixtureField = "gsxBoarded" },
            // The cargo while boarding runs: expected, not seen live yet. An absent one reads 0, so a 0 says nothing.
            new("cargo", "L:FSDT_GSX_BOARDING_CARGO_PERCENT", "number", 0, 100) { FixtureField = "gsxCargo" },
        ],
    };
}
