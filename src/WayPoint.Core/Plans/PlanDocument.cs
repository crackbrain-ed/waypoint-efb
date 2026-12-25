using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Plans;

/// <summary>The flight plan as the core has it, whichever planner made it. A value the plan does not carry is null.</summary>
/// <param name="Alternate">Empty when the plan says that it has none; null when it says nothing of one.</param>
public sealed record PlanSummary(
    string RequestId, string? StaticId, DateTimeOffset MadeAt, bool InPounds, PlanAirport Origin, PlanAirport Destination,
    string? Alternate, string? Callsign, string? AircraftIcao, string? Registration, double? InitialAltitudeFt,
    PlanTimesRaw Times, PlanFuel Fuel, int? PaxCount, IReadOnlyList<PlanFix> Fixes)
{
    /// <summary>These are not needed to accept a plan.</summary>
    public string? OriginRunway { get; init; }
    public string? DestinationRunway { get; init; }
    /// <summary>The local time against UTC in minutes, as the plan has it. See <see cref="Airports.LocalTimes"/>.</summary>
    public int? OriginZone { get; init; }
    public int? DestinationZone { get; init; }
    public bool ZonesCountSummer { get; init; }
    public string? Route { get; init; }
    /// <summary>The airline's ICAO code and the flight number, as the plan states them.</summary>
    public string? Airline { get; init; }
    public string? FlightNumber { get; init; }
    /// <summary>The planner's prefilled filing addresses, by the key a network declares for its own: untrusted, see <see cref="Network.FilingLink"/>.</summary>
    public System.Collections.Immutable.ImmutableDictionary<string, string> FilingLinks { get; init; } = System.Collections.Immutable.ImmutableDictionary<string, string>.Empty;
    /// <summary>The whole plan to read; null unless it is on one of the planner's own hosts.</summary>
    public string? Ofp { get; init; }
}
