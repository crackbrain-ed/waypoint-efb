using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Vatsim;

public sealed partial class VatsimPlugin : IFlyingNetwork
{
    /// <summary>A pilot may leave VATSIM in cruise and come back.</summary>
    public FlyingNetworkFacts Facts { get; } = new() { Names = ["VATSIM"], Clients = ["vpilot"], StepAway = true, Filing = DoneBy.Page, FilingLinkKey = "vatsim", EventsSite = "VatsimEvents" };

    /// <summary>By the end of its name.</summary>
    public Answer<NetworkStationKind> KindOf(string station) => Answer.Of(Kind(station));

    internal static NetworkStationKind Kind(string station) => station[(station.LastIndexOf('_') + 1)..] switch
    {
        _ when !station.Contains('_') => NetworkStationKind.Other,
        "DEL" => NetworkStationKind.Delivery,
        "GND" => NetworkStationKind.Ground,
        "TWR" => NetworkStationKind.Tower,
        "DEP" => NetworkStationKind.Departure,
        "APP" => NetworkStationKind.Approach,
        "CTR" => NetworkStationKind.Centre,
        "FSS" => NetworkStationKind.FlightService,
        "SUP" => NetworkStationKind.Supervisor,
        "ATIS" => NetworkStationKind.Atis,
        _ => NetworkStationKind.Other,
    };
}
