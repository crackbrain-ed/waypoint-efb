using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>How the plan that comes with a booking is told from another.</summary>
public enum PlanMatch { Tag, Values }

/// <summary>What an airline says of itself once. A part it leaves out is not offered.</summary>
public sealed record AirlineFacts
{
    /// <summary>The plan of a booking comes through the airline, matched this way; null when the pilot makes it.</summary>
    public PlanMatch? PlanOfBooking { get; init; }
}

/// <summary>One flight the airline offers. A value its list does not have is null.</summary>
public sealed record AirlineFlight(string? Callsign, string From, string To, ImmutableList<string> AircraftTypes, DateTimeOffset? DepartsAt);

public sealed record AirlineAircraft(string Registration, string? AircraftType, bool Taken);

/// <summary>The pilot's claim on a flight.</summary>
/// <param name="Number">The airline's own number of it: handed to no other service.</param>
public sealed record AirlineBooking(string Number, string? Callsign, string From, string To, string? Registration, DateTimeOffset? DepartsAt);

/// <summary>The airline a flight is flown for. Every part is optional. There is no member to cancel or change a booking.</summary>
public interface IAirline : IRole
{
    AirlineFacts Facts { get; }

    /// <summary>The airport the airline has the pilot at.</summary>
    Task<Answer<string>> PlaceAsync(CancellationToken ct) => Answer.NoneAsync<string>();

    Task<Answer<ImmutableList<AirlineFlight>>> FlightsAsync(string from, CancellationToken ct) => Answer.NoneAsync<ImmutableList<AirlineFlight>>();

    Task<Answer<ImmutableList<AirlineAircraft>>> AircraftAsync(AirlineFlight flight, CancellationToken ct) =>
        Answer.NoneAsync<ImmutableList<AirlineAircraft>>();

    /// <summary>The pilot's open bookings; empty when there are none.</summary>
    Task<Answer<ImmutableList<AirlineBooking>>> BookingsAsync(CancellationToken ct) => Answer.NoneAsync<ImmutableList<AirlineBooking>>();

    /// <summary>The names of the airlines in the pilot's one account.</summary>
    Task<Answer<ImmutableList<string>>> AirlinesAsync(CancellationToken ct) => Answer.NoneAsync<ImmutableList<string>>();

    Task<Answer<ImmutableList<ServiceEvent>>> EventsAsync(CancellationToken ct) => Answer.NoneAsync<ImmutableList<ServiceEvent>>();
}

/// <summary><c>action.book</c>, by the airline.</summary>
public interface IBooksFlights : IAct
{
    Task<Answer<ActState>> BookAsync(BookingHandOver flight, CancellationToken ct);
}

/// <summary><c>action.jumpseat</c>, by the airline.</summary>
public interface IJumpseats : IAct
{
    Task<Answer<ActState>> JumpseatAsync(string airport, CancellationToken ct);
}

/// <summary><c>action.file</c> through the airline: it sends the plan of a booking on to the flying network.</summary>
public interface ISendsPlans : IAct
{
    Task<Answer<ActState>> SendAsync(SendingHandOver booking, CancellationToken ct);
}
