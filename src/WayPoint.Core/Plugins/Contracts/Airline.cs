using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>How the plan that comes with a booking is told from another.</summary>
public enum PlanMatch { Tag, Values }

/// <summary>What an airline says of itself once. A part it leaves out is not offered.</summary>
public sealed record AirlineFacts
{
    /// <summary>The plan of a booking comes through the airline, matched this way; null when the pilot makes it.</summary>
    public PlanMatch? PlanOfBooking { get; init; }
    /// <summary>With <see cref="PlanMatch.Tag"/>: how the tag of such a plan begins. Digits and nothing else follow it, and they are not read.</summary>
    public string? PlanTag { get; init; }
    /// <summary>A booking on its site has a button that sends the plan to the flying network, named "Send to" and the network: the pilot can file there.</summary>
    public bool SendsPlans { get; init; }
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

// The three presses on an airline's page. Each is given the page for one press, which the core wrote: the plugin only asks for it.
// Whether it was pressed is told from what the page itself returned, by its "done": true or false. Anything else can't be told.

/// <summary><c>action.book</c>, by the airline. It books one new flight; nothing of a booking that exists is touched.</summary>
public interface IBooksFlights : IAct
{
    /// <param name="flight">What the page was found to hold.</param>
    /// <param name="page">Its command is <c>{"do":"press","origin","path","from","to","reg","pilot","seen":{…}}</c>, with every value of <see cref="BookingLook"/> the look showed.
    /// The script presses only while the page still shows exactly these and is not open for another username than <c>pilot</c>, and returns
    /// <c>{"done","airline"}</c>, the airline as "same", "other" or "unread".</param>
    Task<Answer<ActState>> BookAsync(BookingHandOver flight, IOpenForm page, CancellationToken ct);
}

/// <summary><c>action.jumpseat</c>, by the airline.</summary>
public interface IJumpseats : IAct
{
    /// <param name="page">Its command is <c>{"do":"press","icao","from","pilot","origin","host","path"}</c>. The script returns <c>{"done","same","at"}</c>:
    /// whether the page is open for this username, and where it has the pilot.</param>
    Task<Answer<ActState>> JumpseatAsync(string airport, IOpenForm page, CancellationToken ct);
}

/// <summary><c>action.switchAirline</c>, by the airline: to another one of the pilot's own account.</summary>
public interface ISwitchesAirlines : IAct
{
    /// <param name="airline">Its name, as the choice page showed it.</param>
    /// <param name="page">Its command is <c>{"do":"pick","origin","path","id","name","prefix"}</c>. The script returns <c>{"done"}</c>.</param>
    Task<Answer<ActState>> SwitchAsync(string airline, IOpenForm page, CancellationToken ct);
}

/// <summary><c>action.file</c> through the airline: it sends the plan of a booking on to the flying network.</summary>
public interface ISendsPlans : IAct
{
    Task<Answer<ActState>> SendAsync(SendingHandOver booking, CancellationToken ct);
}
