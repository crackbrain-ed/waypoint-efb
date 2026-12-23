using WayPoint.Core.Aircraft;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Plans;

/// <param name="Field">callsign, from, to, aircraft or registration.</param>
/// <param name="CantCompare">One side is missing: it is not said to differ.</param>
public sealed record MatchDifference(string Field, string Booked, string Planned, bool CantCompare = false);

/// <summary>The plan the airline dispatched against the booking: callsign, airports and aircraft. "Route" means the airport pair: a booking carries no route string to compare.</summary>
public static class PlanBookingMatch
{
    public static IReadOnlyList<MatchDifference> Judge(PlanSummary plan, StartInfo start, FlightPick pick)
    {
        List<MatchDifference> found = [];
        void Compare(string field, string? booked, string? planned)
        {
            if (Plain(booked) is not { } b || Plain(planned) is not { } p)
                found.Add(new(field, booked ?? "nothing", planned ?? "nothing", CantCompare: true));
            else if (b != p) found.Add(new(field, booked!, planned!));
        }
        // The list names a flight by its number, the plan by its ATC callsign as well: either one matching is a match.
        var number = plan.Airline is not null && plan.FlightNumber is not null ? plan.Airline + plan.FlightNumber : null;
        var booked = pick.Row?.Callsign ?? pick.Callsign;
        var planCallsign = Plain(booked) is { } wanted && Plain(number) == wanted ? number : plan.Callsign ?? number;
        Compare("callsign", booked, planCallsign);
        Compare("from", start.From, plan.Origin.Icao);
        Compare("to", start.To ?? pick.Row?.To, plan.Destination.Icao);
        // The booking's aircraft type is not always known; the registration is what the picker chose.
        if (pick.AircraftType is not null) Compare("aircraft", pick.AircraftType, plan.AircraftIcao);
        Compare("registration", pick.Registration, plan.Registration);
        return found;
    }

    /// <summary>Case, hyphens and spaces do not count.</summary>
    private static string? Plain(string? text)
    {
        var plain = new string((text ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        return plain.Length == 0 ? null : plain;
    }
}
