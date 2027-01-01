using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Recording;
using WayPoint.Core.Tracking;

namespace WayPoint.Core.Session;

public enum BookingStands { Reading, Stands, Gone, Changed, NotKnown }

/// <summary>What makes wayPoint look at the booking again, each once in a flight.</summary>
public enum StandingLook { TrackerStart, TrackerEmpty }

/// <summary>Kept with the flight: a restart looks no second time and keeps the question.</summary>
/// <param name="Why">With <see cref="BookingStands.NotKnown"/>; None: the reading can't be held against this flight.</param>
/// <param name="From">With <see cref="BookingStands.Changed"/>: the airports booked now, null where they are still the flight's.</param>
public sealed record BookingStanding(IReadOnlyList<StandingLook> Made, BookingStands At = BookingStands.NotKnown, ListsAt Why = ListsAt.NoAnswer,
    DateTimeOffset? ReadAt = null, string? From = null, string? To = null, bool OtherNumber = false, bool GoesOn = false);

/// <summary>With <see cref="BookingStands.Gone"/> the pilot is asked: "Go on without a booking" ends it.</summary>
public sealed record BookingStandingView(BookingStands At, ListsAt? Why, DateTimeOffset? ReadAt, string? From, string? To, bool OtherNumber);

/// <summary>What a look found. Whole: the list was read to its end, its airport with it. SamePilot: it names the username it named at the Dispatch.</summary>
public sealed record StandingSeen(ListsAt At, bool Whole = false, bool SamePilot = false, OpenBooking? Open = null, string? Number = null)
{
    /// <summary>A booking is open, and the site's limit had no page left for it.</summary>
    public bool NoTurn { get; init; }
}

/// <summary>Whether the flight's booking still stands as its tracker starts. Nothing is held up by it, and nothing is booked.</summary>
public sealed partial class FlightSession
{
    // In memory: a look cut short is not made again.
    private string? _standingReads;

    private bool StandingOver(StoredFlight flight) => OffBlocks(flight) || Plan?.LogTracks != false;

    /// <summary>The look at the airline that is due now; null while there is none.</summary>
    public StandingLook? StandingDue()
    {
        if (ActsHeld || _flight is not { Status: FlightStatus.Open, State: { Booking.Known: true } state } flight || StandingOver(flight)
            || _standingReads == flight.Id || state.Standing is { GoesOn: true } || Watching is not { } handling) return null;
        StandingLook? due = handling.Starts ? StandingLook.TrackerStart : handling.RefreshedEmpty ? StandingLook.TrackerEmpty : null;
        return due is { } look && state.Standing?.Made.Contains(look) != true ? look : null;
    }

    /// <summary>Saved before a page is asked for. False: it can't be saved, and nothing may be read.</summary>
    public bool StandingBegins(StandingLook look, DateTimeOffset now)
    {
        var before = _flight!.State.Standing ?? new([]);
        _standingReads = _flight.Id;
        return KeepStanding(_flight, before with { Made = [.. before.Made, look] }, now);
    }

    public void StandingRead(string flightId, StandingSeen seen, DateTimeOffset now)
    {
        if (_standingReads == flightId) _standingReads = null;
        // After the pilot's answer no look asks again.
        if (_flight is not { State.Standing: { GoesOn: false } before } flight || flight.Id != flightId) return;
        // A question that stands goes only with a look that answers it.
        var said = Judge(flight, before, seen);
        if (before.At != BookingStands.Gone || said.At != BookingStands.NotKnown) KeepStanding(flight, said with { ReadAt = now }, now);
    }

    private BookingStanding Judge(StoredFlight flight, BookingStanding before, StandingSeen seen)
    {
        BookingStanding NotKnown(ListsAt why) => new(before.Made, BookingStands.NotKnown, why);
        if (seen.At != ListsAt.Ready) return NotKnown(seen.At);
        // A page read once the tracker had the flight says nothing of this booking, and neither does another airline's list.
        if (StandingOver(flight)) return NotKnown(ListsAt.None);
        if (seen.Open is not { } open) return !seen.SamePilot ? NotKnown(ListsAt.None) : seen.Whole ? new(before.Made, BookingStands.Gone) : NotKnown(ListsAt.Unreadable);
        var number = flight.State.Booking?.Number is { } its && seen.Number is { } there ? its == there : (bool?)null;
        var (start, picked) = (flight.Start!, Plan?.Picked);
        // The pilot may fly a plan to another airport than they booked: either pair is the booking's.
        var route = open is { From: { } from, To: { } to }
            ? (from, to) == (start.From, start.To) || (from, to) == (picked?.Origin.Icao, picked?.Destination.Icao) : (bool?)null;
        // The flight's own number with its airports proves the airline too.
        if (!seen.SamePilot && !(number == true && route == true)) return NotKnown(ListsAt.None);
        if (number == false || route == false)
            return new(before.Made, BookingStands.Changed, From: route == true ? null : open.From, To: route == true ? null : open.To, OtherNumber: number == false);
        return number is null && route is null ? NotKnown(seen.NoTurn ? ListsAt.Limited : ListsAt.Unreadable) : new(before.Made, BookingStands.Stands);
    }

    private BookingStandingView? StandingNow(StoredFlight flight)
    {
        if (flight is not { Status: FlightStatus.Open, State.Standing: { GoesOn: false } said } || OffBlocks(flight)) return null;
        return _standingReads == flight.Id ? new(BookingStands.Reading, null, null, null, null, false)
            : new(said.At, said.At == BookingStands.NotKnown ? said.Why : null, said.ReadAt, said.From, said.To, said.OtherNumber);
    }

    /// <summary>"Go on without a booking": the question is answered for this flight.</summary>
    public CommandResult GoOnUnbooked(string id, DateTimeOffset now)
    {
        if (_flight is not { State.Standing: { At: BookingStands.Gone, GoesOn: false } said } flight || flight.Id != id) return CommandResult.QuestionChanged;
        return KeepStanding(flight, said with { GoesOn = true }, now) ? CommandResult.Ok : CommandResult.StoreUnavailable;
    }

    private bool KeepStanding(StoredFlight flight, BookingStanding said, DateTimeOffset now)
    {
        flight.State.Standing = said;
        _recorder.Touch();
        return _recorder.Flush(now);
    }
}
