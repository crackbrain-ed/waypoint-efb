using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Gsx;

public sealed class GsxPlugin : IPlugin, IGroundHandling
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
            // The cargo while boarding runs: expected, not seen live yet.
            new("cargo", "L:FSDT_GSX_BOARDING_CARGO_PERCENT", "number", 0, 100) { FixtureField = "gsxCargo" },
        ],
    };

    /// <summary>An absent variable reads 0: that is no state, and no percent.</summary>
    public Answer<HandlingStatus> Read(OwnValues own)
    {
        var boarding = State(own.Whole("boarding"));
        return Answer.Of(new HandlingStatus(State(own.Whole("refuel")), boarding)
        {
            Boarded = own.Whole("boarded") is >= 0 and var boarded ? boarded : null,
            CargoPercent = boarding == HandlingState.Running && own.Whole("cargo") is >= 1 and <= 100 and var cargo ? cargo : null,
        });
    }

    private static HandlingState? State(int? number) => number switch
    {
        1 => HandlingState.NotCalled,
        2 => HandlingState.NotAvailable,
        3 => HandlingState.Bypassed,
        4 => HandlingState.Called,
        5 => HandlingState.Running,
        6 => HandlingState.Done,
        _ => null,
    };
}
