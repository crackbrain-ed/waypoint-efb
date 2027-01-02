using WayPoint.Core.Aircraft;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Session;

namespace WayPoint.Core.Insights;

/// <summary>PlannedAirport: after a diversion, on to where that flight was going.</summary>
public enum SuggestedKind { None, Booking, WayBack, PlannedAirport }

/// <summary>PlaceUnknown: nobody knows where the aircraft stands. BookingUnread: a booking is open, and its airports were not read.</summary>
public enum NoSuggestion { Reading, NoFlight, PlaceUnknown, NoWayBack, BookingElsewhere, BookingUnread, OtherPlan }

/// <summary>NotOpen: read since the last flight, and none is open. One: the one that was read, and the airline may hold others. MoreMayBeOpen: the one that was read is flown.</summary>
public enum BookingsKnown { NotKnown, NotOpen, One, MoreMayBeOpen }

/// <param name="From">Of a booking its own airport, else where the aircraft stands. Null: not known, or nothing is to be filled in.</param>
/// <param name="Why">With None alone.</param>
public sealed record SuggestionView(SuggestedKind Kind, string? From, string? To, NoSuggestion? Why, BookingsKnown Bookings)
{
    /// <summary>How the last flight was flown. Null with a booking, which says its own.</summary>
    public string? Scenario { get; init; }
    /// <summary>The airline's code in the last flight's callsign. Null: it was of no airline, or its callsign names none.</summary>
    public string? Airline { get; init; }
    public string? Registration { get; init; }
    public string? AircraftType { get; init; }
}

/// <summary>A jumpseat since. To null: pressed, and nobody knows where the pilot is now.</summary>
public sealed record Moved(string? To, DateTimeOffset At);

/// <param name="Flown">The open booking is that of a flight already flown.</param>
/// <param name="OtherPlan">A plan is made already and not flown, or a look goes on for a flight that was pressed.</param>
public sealed record SuggestionFacts(FlyNextView Next, OwnFlights Own, AirlineSeen? Airline, bool Flown, bool OtherPlan, Moved? Moved = null);

/// <summary>Which flight to fill in after the last one: a booking open from here, on to the planned airport after a diversion, else the way back. No clock and no I/O.</summary>
public static class Suggestion
{
    /// <summary>Where the pilot is: where a jumpseat since took them, else where the aircraft stands. Null: not known.</summary>
    public static string? Here(SuggestionFacts facts) => MovedSince(facts, facts.Own.Rows is [.., var last] ? last : null) is { } moved ? moved.To : facts.Next.Stand.Code;

    public static SuggestionView Of(SuggestionFacts facts, PlacesFlown places)
    {
        var (next, own) = (facts.Next, facts.Own);
        var last = own.Rows.Count == 0 ? null : own.Rows[^1];
        var bookings = BookingsOf(facts, last);
        SuggestionView None(NoSuggestion why, string? from = null) => new(SuggestedKind.None, from, null, why, bookings);

        var moved = MovedSince(facts, last);
        if ((moved is null ? next.Stand.Code : moved.To) is not { } at)
            return None(moved is not null ? NoSuggestion.PlaceUnknown : next.Stand.Reason switch { "reading" => NoSuggestion.Reading, "noFlight" => NoSuggestion.NoFlight, _ => NoSuggestion.PlaceUnknown });
        if (bookings == BookingsKnown.One)
            return facts.Airline!.Open is not { From: { } from, To: { } to } ? None(NoSuggestion.BookingUnread)
                : places.Same(from, at) ? new(SuggestedKind.Booking, from, to, null, bookings) : None(NoSuggestion.BookingElsewhere);
        if (facts.OtherPlan) return None(NoSuggestion.OtherPlan);
        if (own.ToCome > 0 || last?.Flight is { PlanUnread: true, PlanGivenUp: false }) return None(NoSuggestion.Reading, at);
        // One that never left the ground came from nowhere else.
        if (last is null || (last.Flight.TakeOff ?? last.Flight.Landed) is null || !FlyNext.CameHere(own, places, at)) return None(NoSuggestion.NoWayBack, at);

        var flight = last.Flight;
        SuggestionView On(SuggestedKind kind, string to) => new(kind, at, to, null, bookings)
        {
            Scenario = flight.Scenario, Airline = flight.On.Booked ? FlightPick.SplitCallsign(flight.Callsign)?.Airline : null,
            Registration = FlightPick.ParseRegistration(flight.Registration), AircraftType = flight.Type,
        };
        // Back where it began it was no diversion. A planned airport nobody can place may be this one under another code.
        var returned = flight.Judged is { Kind: EndKind.Returned } || (places.StartOf(last) is { } began && places.Same(began, at));
        if (!returned && flight.Destination is { } planned && places.Knows(planned) && places.PositionOf(planned) is not null && !places.Same(planned, at))
            return On(SuggestedKind.PlannedAirport, planned);
        return next.Offers.FirstOrDefault(o => o.Kind == FlyNext.Way) is { } way ? On(SuggestedKind.WayBack, way.To) : None(NoSuggestion.NoWayBack, at);
    }

    private static DateTimeOffset? EndOf(BookRow? last) => last?.Flight is { } flown ? flown.OnBlocks ?? flown.Landed ?? flown.At : null;

    /// <summary>The jumpseat, where nothing was flown after it. With a flight that can't be read nobody knows which came last.</summary>
    private static Moved? MovedSince(SuggestionFacts facts, BookRow? last)
    {
        var own = facts.Own;
        if (facts.Moved is not { } moved || moved.At <= EndOf(last) || own.ToCome > 0 || own.Unfinished.Any(u => u > moved.At)) return null;
        return (last is null ? own.Unreadable > 0 : last.UnreadableAfter) ? moved with { To = null } : moved;
    }

    private static BookingsKnown BookingsOf(SuggestionFacts facts, BookRow? last)
    {
        // While it is read again the last reading counts.
        if (facts.Airline is not { At: ListsAt.Ready or ListsAt.Reading, Old: false, ReadAt: { } read } seen
            || read <= EndOf(last)) return BookingsKnown.NotKnown;
        return seen.Open is null ? seen is { Whole: true, Aged: false } ? BookingsKnown.NotOpen : BookingsKnown.NotKnown : facts.Flown ? BookingsKnown.MoreMayBeOpen : BookingsKnown.One;
    }
}
