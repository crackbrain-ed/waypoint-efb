using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Plans;

/// <summary>The flight plan as the core has it, whichever planner made it. A value the plan does not carry is null.</summary>
public sealed record PlanSummary(
    string RequestId, string? StaticId, DateTimeOffset MadeAt, bool InPounds, PlanAirport Origin, PlanAirport Destination,
    string? Alternate, string? Callsign, string? AircraftIcao, string? Registration, double? InitialAltitudeFt,
    PlanTimesRaw Times, PlanFuel Fuel, int? PaxCount, IReadOnlyList<PlanFix> Fixes)
{
    /// <summary>These are not needed to accept a plan.</summary>
    public string? OriginRunway { get; init; }
    public string? DestinationRunway { get; init; }
    public string? Route { get; init; }
    /// <summary>The airline's ICAO code and the flight number, as the plan states them.</summary>
    public string? Airline { get; init; }
    public string? FlightNumber { get; init; }
    /// <summary>The planner's prefilled filing address for the network of the flight: untrusted, see <see cref="Network.FilingAddress"/>.</summary>
    public string? FilingLink { get; init; }
    /// <summary>The whole plan to read; null unless it is on one of the planner's own hosts.</summary>
    public string? Ofp { get; init; }
}
