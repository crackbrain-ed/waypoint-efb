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

/// <summary>
/// To the flying network: the plan to file, each value as its own form shows it, after the core found it to agree with the plan.
/// The form is to hold these at the press, and no others.
/// </summary>
/// <param name="Alternate">Empty for a plan without one.</param>
/// <param name="Equipment">This and those after it are null where the form has no such field.</param>
public sealed record FilingHandOver(string Callsign, string AircraftType, string From, string To, string Alternate, string Level, string OffBlock,
    string Route, string? Equipment, string? Transponder, string? Speed, string? Enroute, string? Endurance, string? PersonsOnBoard, string? Remarks);

/// <summary>To the airline: the flight to book.</summary>
/// <param name="Network">A name of the flying network it is flown on; null when it is flown on none.</param>
public sealed record BookingHandOver(string From, string To, string Registration, string? Callsign, DateTimeOffset? DepartsAt, string? Network);

/// <summary>To the airline: which plan it is to send on, and to where.</summary>
/// <param name="Booking">The airline's own number of the booking.</param>
/// <param name="NetworkKey">The key the flying network declared.</param>
public sealed record SendingHandOver(string Booking, string NetworkKey);
