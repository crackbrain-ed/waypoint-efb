using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>The pilot comes back to wayPoint with the booking step open: one look at the airline. It books nothing.</summary>
public sealed partial class FlightSession
{
    /// <summary>A return that waits for its look. In memory only, as all of it: a restart looks at nothing.</summary>
    private string? _back;
    private (string Flight, DateTimeOffset Since)? _backReads;
    private (string Flight, ListsAt? Why)? _backSaid;

    /// <summary>The app may read the airline by itself, and its list named the pilot as the flight began.</summary>
    public bool BackCounts { get; set; }

    /// <summary>The pilot books, not wayPoint.</summary>
    private bool BooksByHand => !(BooksForMe && ValuesToBook() is not null);

    private bool BackWanted(StoredFlight flight) => BackCounts && !ActsHeld && !OnlyLooks && !PilotBooked && !OnFoundBooking && BookingWanted(flight.Id)
        && flight is { Active: false, Start: { From: not "", To: not null } }
        && BookingStepOf(flight.Id)?.At is var at && (at == BookingAt.Closed || (BooksByHand && at is null or BookingAt.Yours));

    /// <summary>wayPoint's page is in front again.</summary>
    /// <returns>False: nothing is looked at, or a look is under way already.</returns>
    public bool CameBack(string id)
    {
        if (_flight is not { } flight || flight.Id != id || _backReads is not null) return false;
        _presses.Again();
        _back = BackWanted(flight) ? id : null;
        return _back is not null;
    }

    private bool BackDue => _back is { } id && _flight is { Status: FlightStatus.Open } flight && flight.Id == id && BackWanted(flight);

    public void LeaveBack() => _back = null;

    /// <summary>The look under way is one of these.</summary>
    public bool BackReads(string id) => _backReads is { } look && look.Flight == id;

    /// <summary>The pilot has gone on since it began: "I've booked it", "Skip booking", "Stop Dispatch".</summary>
    public bool BackOver => _backReads is { } look && (_flight is not { Status: FlightStatus.Open } flight || flight.Id != look.Flight || !BackWanted(flight));

    /// <returns>True: the booking is there, and its plan is read next.</returns>
    public bool BackRead(string id, StandingSeen seen, DateTimeOffset now)
    {
        var over = BackOver;
        _backReads = null;
        if (over || _flight is not { } flight || flight.Id != id) return false;
        var its = seen.Open is { From: { } from, To: { } to } ? (from, to) == (flight.Start!.From, flight.Start.To) : (bool?)null;
        var old = seen.Made == false || (seen.Number is { } there && FlownAt(there) is not null);
        if (seen is { At: ListsAt.Ready, SamePilot: true, Number: { } number, Made: true } && its == true && !old) return Booked(id, number, now);
        // Cut short, or not begun at the site's limit: what was said before still stands.
        if (seen.At is ListsAt.None or ListsAt.Reading) return false;
        ListsAt? why = seen.At != ListsAt.Ready ? seen.At
            : !seen.SamePilot ? seen.PilotUnread ? ListsAt.Unreadable : ListsAt.None
            : seen.Open is null ? seen.Whole ? ListsAt.Ready : ListsAt.Unreadable
            : its == false || old ? ListsAt.Ready
            : seen.NoTurn ? seen.RouteUnread
            : its is null || seen.Number is null ? ListsAt.Unreadable
            // This flight's airports, and nobody can tell whether it was open before.
            : null;
        _backSaid = (id, why);
        return false;
    }

    private BackView? BackNow(StoredFlight flight) => BackReads(flight.Id) ? new(true, _backReads!.Value.Since, null, false)
        : !BackWanted(flight) ? null : new(false, null, _backSaid is { } said && said.Flight == flight.Id ? said.Why : null, BooksByHand) { Unsure = _backSaid is { Why: null } doubt && doubt.Flight == flight.Id };
}
