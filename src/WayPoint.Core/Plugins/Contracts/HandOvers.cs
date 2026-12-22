namespace WayPoint.Core.Plugins.Contracts;

// Where one service's result is another's input, the core builds one of these. Each holds only what the receiving role needs.
// No pilot's id, name, sign-in, secret or booking number is in one, but for the airline's own number that goes back to it.

/// <summary>
/// To the plan source: the flight a plan is to be made for, each value as its own page shows it, after the core found it to be
/// what was sent. A value that was not sent is null.
/// </summary>
/// <param name="Airframe">The plan source's own key of the airframe the pilot chose there. It stands in the type's field, and the type is null then.</param>
/// <param name="Tag">Drawn by wayPoint, to know the plan by; null where the page takes none.</param>
public sealed record PlanningHandOver(string From, string To, string? AircraftType, string? Registration, string? Airframe, string? Callsign,
    string? AirlineCode, string? FlightNumber, string? DepartsHour, string? DepartsMinute, string? Tag);

/// <summary>To the flying network: the plan to file.</summary>
/// <param name="Link">The plan's own filing link for this network, checked by the core to be on one of its hosts.</param>
public sealed record FilingHandOver(string Callsign, string From, string To, string? Alternate, string? AircraftType, string? Level, string? Route,
    string? Remarks, DateTimeOffset? DepartsAt, TimeSpan? Enroute, TimeSpan? Endurance, int? PersonsOnBoard, string? Link);

/// <summary>To the airline: the flight to book.</summary>
/// <param name="Network">A name of the flying network it is flown on; null when it is flown on none.</param>
public sealed record BookingHandOver(string From, string To, string Registration, string? Callsign, DateTimeOffset? DepartsAt, string? Network);

/// <summary>To the airline: which plan it is to send on, and to where.</summary>
/// <param name="Booking">The airline's own number of the booking.</param>
/// <param name="NetworkKey">The key the flying network declared.</param>
public sealed record SendingHandOver(string Booking, string NetworkKey);
