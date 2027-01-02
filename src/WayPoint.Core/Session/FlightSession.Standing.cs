using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Tracking;

namespace WayPoint.Core.Session;

public enum BookingStands { Reading, Stands, Gone, Changed, NotKnown }

/// <summary>What makes wayPoint look at the booking again: each once in a flight, "Fly this booking" at each press, and Back at each return to an open booking step.</summary>
public enum StandingLook { TrackerStart, TrackerEmpty, FlyBooking, Back }

/// <summary>GoOn: "Go on without a booking", or without the tracker where the booking is another.</summary>
public enum StandingPress { BookAgain, FlyBooking, GoOn }

/// <summary>Kept with the flight: a restart looks no second time and keeps the question.</summary>
/// <param name="Why">With <see cref="BookingStands.NotKnown"/>; None: the reading can't be held against this flight. With a question: why the latest look left it, Ready where it did not.</param>
/// <param name="From">With <see cref="BookingStands.Changed"/>: the airports booked now, null where they are still the flight's or were not read.</param>
public sealed record BookingStanding(IReadOnlyList<StandingLook> Made, BookingStands At = BookingStands.NotKnown, ListsAt Why = ListsAt.NoAnswer,
    DateTimeOffset? ReadAt = null, string? From = null, string? To = null, bool OtherNumber = false, bool GoesOn = false)
{
    /// <summary>"Book again" was pressed, and no booking was seen since.</summary>
    public bool Again { get; init; }

    /// <summary>With <see cref="BookingStands.Changed"/>: its airports were read and are the flight's. False without airports: they were not read.</summary>
    public bool SameAirports { get; init; }

    /// <summary>With <see cref="BookingStands.Changed"/>: of the booking that was seen. In no view and in no log.</summary>
    public string? Number { get; init; }

    public override string ToString() => $"{At}";
}

public sealed record BookingStandingView(BookingStands At, ListsAt? Why, DateTimeOffset? ReadAt, string? From, string? To, bool OtherNumber)
{
    public bool SameAirports { get; init; }
    /// <summary>The pilot is asked, and the tracker's start waits for the answer.</summary>
    public bool Asks { get; init; }
    /// <summary>"Fly this booking" was pressed: the look before it reads.</summary>
    public bool Looks { get; init; }
    public IReadOnlyList<StandingPress> Presses { get; init; } = [];
}

/// <summary>What a look found. Whole: the list was read to its end, its airport with it. SamePilot: it names the username it named at the Dispatch.</summary>
public sealed record StandingSeen(ListsAt At, bool Whole = false, bool SamePilot = false, OpenBooking? Open = null, string? Number = null)
{
    /// <summary>A booking is open, and the site's limit had no page left for it.</summary>
    public bool NoTurn { get; init; }
    /// <summary>With <see cref="NoTurn"/>: its page has a fault.</summary>
    public bool Down { get; init; }
    /// <summary>Why the booking's airports were not read.</summary>
    public ListsAt RouteUnread => !NoTurn ? ListsAt.Unreadable : Down ? ListsAt.SiteDown : ListsAt.Limited;
    /// <summary>The list named nobody, so nobody can tell whose it is.</summary>
    public bool PilotUnread { get; init; }
    /// <summary>It was made since the flight began; null: the reading of then does not prove it.</summary>
    public bool? Made { get; init; }
}

/// <summary>What the airline showed as the flight began. In memory only.</summary>
/// <param name="Proven">The bookings were read whole: none was open, or the one with this number.</param>
public sealed record BookingsBefore(bool Proven, string? Number = null)
{
    /// <param name="old">The pilot was at the airline after that reading, or had a flight.</param>
    public static BookingsBefore Of(AirlineListsView view, BookingMark? mark, bool old) =>
        new(!old && view.At == ListsAt.Ready && (view.Open is null ? view is { Cut: false, From: not null } : mark?.Number is not null), mark?.Number);

    public bool? MadeSince(string? number) => !Proven || number is null ? null : number != Number;

    public override string ToString() => $"{Proven}";
}

/// <summary>Whether the flight's booking still stands as its tracker starts. Only the tracker waits, and only for the answer to a question.</summary>
public sealed partial class FlightSession
{
    // In memory: a look cut short is not made again.
    private string? _standingReads;
    /// <summary>"Fly this booking" waits for its look. In memory: a restart drops the press.</summary>
    private string? _fliesBooking;

    /// <summary>The booking is gone or another one, and the pilot has not answered.</summary>
    private bool StandingAsks(StoredFlight flight) => flight is { Status: FlightStatus.Open, State.Standing: { GoesOn: false, Again: false, At: BookingStands.Gone or BookingStands.Changed } }
        && !OffBlocks(flight) && _plan?.LogTracks != true;

    /// <summary>The flight is booked once more, for the plan it has.</summary>
    private bool BooksAgain(StoredFlight flight) => flight is { Status: FlightStatus.Open, State: { Standing: { Again: true, GoesOn: false }, Booking: { Known: false, PilotBooked: false } } }
        && !OffBlocks(flight);

    private bool StandingOver(StoredFlight flight) => OffBlocks(flight) || Plan?.LogTracks != false;

    /// <summary>The look at the airline that is due now; null while there is none.</summary>
    public StandingLook? StandingDue()
    {
        if (BackDue) return StandingLook.Back;
        if (ActsHeld || _flight is not { Status: FlightStatus.Open, State: { Booking.Known: true } state } flight || StandingOver(flight) || _standingReads == flight.Id) return null;
        if (_fliesBooking == flight.Id) return StandingLook.FlyBooking;
        if (StandingAsks(flight) || state.Standing is { GoesOn: true } || Watching is not { } handling) return null;
        StandingLook? due = handling.Starts ? StandingLook.TrackerStart : handling.RefreshedEmpty ? StandingLook.TrackerEmpty : null;
        return due is { } look && state.Standing?.Made.Contains(look) != true ? look : null;
    }

    /// <summary>Saved before a page is asked for. False: it can't be saved, and nothing may be read.</summary>
    public bool StandingBegins(StandingLook look, DateTimeOffset now)
    {
        if (look == StandingLook.Back)
        {
            (_back, _backReads) = (null, (_flight!.Id, now));
            return true;
        }
        var before = _flight!.State.Standing ?? new([]);
        _standingReads = _flight.Id;
        return KeepStanding(_flight, look == StandingLook.FlyBooking ? before : before with { Made = [.. before.Made, look] }, now);
    }

    /// <returns>True: "Fly this booking" was pressed, and the booking is the one that was shown.</returns>
    public bool StandingRead(string flightId, StandingSeen seen, DateTimeOffset now)
    {
        var flies = _fliesBooking == flightId;
        _fliesBooking = null;
        if (_standingReads == flightId) _standingReads = null;
        // After the pilot's answer no look asks again.
        if (_flight is not { State.Standing: { GoesOn: false } before } flight || flight.Id != flightId) return false;
        // A question that stands goes only with a look that answers it.
        var said = Judge(flight, before, seen);
        KeepStanding(flight, before.At is BookingStands.Gone or BookingStands.Changed && said.At == BookingStands.NotKnown ? before with { Why = said.Why } : said with { ReadAt = now }, now);
        return flies && StandingAsks(flight) && said.At == BookingStands.Changed && (said.Number, said.From, said.To, said.SameAirports) == (before.Number, before.From, before.To, before.SameAirports);
    }

    private BookingStanding Judge(StoredFlight flight, BookingStanding before, StandingSeen seen)
    {
        BookingStanding NotKnown(ListsAt why) => new(before.Made, BookingStands.NotKnown, why);
        if (seen.At != ListsAt.Ready) return NotKnown(seen.At);
        // A page read once the tracker had the flight says nothing of this booking, and neither does another airline's list.
        if (StandingOver(flight)) return NotKnown(ListsAt.None);
        if (seen.Open is not { } open) return !seen.SamePilot ? NotKnown(ListsAt.None) : seen.Whole ? new(before.Made, BookingStands.Gone, ListsAt.Ready) : NotKnown(ListsAt.Unreadable);
        var number = flight.State.Booking?.Number is { } its && seen.Number is { } there ? its == there : (bool?)null;
        var (start, picked) = (flight.Start!, Plan?.Picked);
        // The pilot may fly a plan to another airport than they booked: either pair is the booking's.
        var route = open is { From: { } from, To: { } to }
            ? (from, to) == (start.From, start.To) || (from, to) == (picked?.Origin.Icao, picked?.Destination.Icao) : (bool?)null;
        // The flight's own number with its airports proves the airline too, and so does the number that was shown.
        if (!seen.SamePilot && !(number == true && route == true) && !(before.Number is { } shown && shown == seen.Number)) return NotKnown(ListsAt.None);
        if (number == false || route == false)
            return new(before.Made, BookingStands.Changed, ListsAt.Ready, From: route == true ? null : open.From, To: route == true ? null : open.To, OtherNumber: number == false) { Number = seen.Number, SameAirports = route == true };
        return number is null && route is null ? NotKnown(seen.RouteUnread) : new(before.Made, BookingStands.Stands);
    }

    private BookingStandingView? StandingNow(StoredFlight flight, DateTimeOffset now)
    {
        if (flight is not { Status: FlightStatus.Open, State.Standing: { GoesOn: false } said } || OffBlocks(flight) || (said.Again && !BooksAgain(flight))) return null;
        var (asks, looks) = (StandingAsks(flight), _fliesBooking == flight.Id);
        if (_standingReads == flight.Id && !looks) return new(BookingStands.Reading, null, null, null, null, false);
        List<StandingPress> presses = [];
        if (MayBookAgain(flight)) presses.Add(StandingPress.BookAgain);
        if (!looks && MayFlyBooking(flight, now)) presses.Add(StandingPress.FlyBooking);
        if (asks || BooksAgain(flight)) presses.Add(StandingPress.GoOn);
        return new(said.At, said.Why == ListsAt.Ready || said.At == BookingStands.Stands ? null : said.Why, said.ReadAt, said.From, said.To, said.OtherNumber) { SameAirports = said.SameAirports, Asks = asks, Looks = looks, Presses = presses };
    }

    private bool MayBookAgain(StoredFlight flight) => StandingAsks(flight) && flight is { Active: false, State.Standing.At: BookingStands.Gone } && !ActsHeld && !_rowsUnread
        && BooksForMe && Site.Books is not null && AirlineAt is not null && !KeptOut(AirlineId) && ValuesToBook() is not null;

    /// <summary>
    /// "Book again": the flight stands as one whose press was not made, so the built job looks first and books only when it finds no booking.
    /// Plan and filing stay: nothing is filed again.
    /// </summary>
    public CommandResult BookAgain(string id, DateTimeOffset now)
    {
        if (_flight is not { } flight || flight.Id != id) return CommandResult.NoFlight;
        if (BooksAgain(flight)) return CommandResult.BookingBusy;
        if (!MayBookAgain(flight)) return CommandResult.QuestionChanged;
        var (booking, said) = (flight.State.Booking, flight.State.Standing!);
        flight.State.Booking = new(null, null, null, RetryAt: now);
        if (!KeepStanding(flight, said with { Again = true }, now))
        {
            (flight.State.Booking, flight.State.Standing) = (booking, said);
            return CommandResult.StoreUnavailable;
        }
        DropBooking();
        _presses.Again();
        Apply(PlanEffects.None, now);
        return CommandResult.Ok;
    }

    private bool MayFlyBooking(StoredFlight flight, DateTimeOffset now) => StandingAsks(flight)
        && flight.State.Standing is { At: BookingStands.Changed } and ({ SameAirports: true } or { From: not null, To: not null }) && !ActsHeld && !_rowsUnread && CanCancel(StateAt(now));

    /// <summary>"Fly this booking": one look more, and only the booking that was shown is flown.</summary>
    public CommandResult FlyChanged(string id, (string? From, string? To) shown, DateTimeOffset now)
    {
        if (_flight is not { } flight || flight.Id != id || !MayFlyBooking(flight, now) || (flight.State.Standing!.From, flight.State.Standing.To) != shown) return CommandResult.QuestionChanged;
        _fliesBooking = id;
        return CommandResult.Ok;
    }

    /// <summary>The look of that press can't be made now.</summary>
    public void LeaveChanged() => _fliesBooking = null;

    /// <summary>The flight is let go for the booking <see cref="StartFound"/> starts from, and only when that would start.</summary>
    /// <returns>The way to fly; null: nothing was let go.</returns>
    public string? LetGoForBooking(string id, DateTimeOffset now)
    {
        if (_flight is not { Start: { } start } || _flight.Id != id || Open is not { From: { } from, To: { } to } || FlownBooking() is not null
            || Start(new(start.Scenario, from, to), now, new BookingRecord(null, null, null) { Found = true }, only: true) != CommandResult.FlightOpen) return null;
        return Cancel(id, now) == CommandResult.Ok ? start.Scenario : null;
    }

    /// <summary>"Go on without a booking", or without the tracker where it would follow another flight: the question is answered for this flight.</summary>
    public CommandResult GoOnUnbooked(string id, DateTimeOffset now)
    {
        if (_flight is not { State.Standing: { At: BookingStands.Gone or BookingStands.Changed, GoesOn: false } said } flight || flight.Id != id) return CommandResult.QuestionChanged;
        // First the tracker is left out: answered without that, it would be started for the other flight.
        if (said.At == BookingStands.Changed && WithoutTracker(id, Plan?.StateOf(AskId.TrackerRefresh) == "open" ? AskId.TrackerRefresh : AskId.TrackerStart, now) == CommandResult.StoreUnavailable
            || !KeepStanding(flight, said with { GoesOn = true }, now)) return CommandResult.StoreUnavailable;
        if (said.Again && Plan is { } plan) Apply(plan.BookedAgain(now), now);
        return CommandResult.Ok;
    }

    /// <summary>A way past an ask that is the answer to the question: the booking's while it is booked again, the tracker's where the booking is another.</summary>
    private bool AnswersStanding(string id, AskId ask) => _flight is { } flight && flight.Id == id
        && (ask == AskId.MakePlan ? BooksAgain(flight) : ask is AskId.TrackerRefresh or AskId.TrackerStart && StandingAsks(flight) && flight.State.Standing!.At == BookingStands.Changed);

    /// <summary>A restart before the press: the question stands again, and nothing books by itself.</summary>
    private static void AskStandingAgain(StoredFlight flight)
    {
        if (flight.State is { Standing: { Again: true } said, Booking: { PressedAt: null, Known: false, PilotBooked: false } }) flight.State.Standing = said with { Again = false };
    }

    private bool KeepStanding(StoredFlight flight, BookingStanding said, DateTimeOffset now)
    {
        flight.State.Standing = said;
        _recorder.Touch();
        return _recorder.Flush(now);
    }
}
