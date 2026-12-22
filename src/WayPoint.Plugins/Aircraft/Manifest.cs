using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Aircraft;

/// <summary>Holds what is read of an aircraft's own until each aircraft has its profile. The pilot is not shown it.</summary>
public sealed class AircraftPlugin : IPlugin
{
    public PluginManifest Manifest { get; } = new("aircraft", "Aircraft", PluginKind.Aircraft, "1.0.13", PluginManifest.CurrentContract, "plane", "azure",
        "The parking brake from the aircraft's own switch.")
    {
        // The Fenix's switch, read on every aircraft.
        Variables = [new("parkingBrakeSwitch", "L:S_MIP_PARKING_BRAKE", "number", 0, 1) { SetsParkingBrake = true }],
    };
}
