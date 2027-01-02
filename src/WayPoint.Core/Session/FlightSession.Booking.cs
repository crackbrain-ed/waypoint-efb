using WayPoint.Core.Booking;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Session;

/// <summary>The session's side of a booking made in wayPoint's own window, and of its one press.</summary>
public sealed partial class FlightSession
{
    /// <summary>A departure this long past ends a restored flight that never flew.</summary>
    private static readonly TimeSpan Overdue = TonightsPlan.OlderThanStart;

    /// <summary>Where the window's job stands and whose it is. In memory only.</summary>
    private (string FlightId, BookingStep Step)? _booking;
    /// <summary>The flight a restart kept because of its booking record.</summary>
    private string? _restored;
    /// <summary>The restored flight that never moved: it can still pass the limit, until it moves, ends or the pilot goes on with it.</summary>
    private string? _mayBeOverdue;
    /// <summary>A flight taken up more than 12 hours late: the pilot is asked before anything is done for it.</summary>
    private string? _longAgo;

    /// <summary>Nothing is booked, filed, connected or pressed for the flight held.</summary>
    private bool ActsHeld => EmergencyOn || (_longAgo is { } its && its == _flight?.Id);

    /// <summary>"Go on" with a flight of long ago. It is asked again after another restart.</summary>
    public CommandResult GoOnWithOld(string id)
    {
        if (_flight?.Id != id) return CommandResult.NoFlight;
        (_longAgo, _mayBeOverdue) = (null, null);
        return CommandResult.Ok;
    }

    /// <summary>
    /// The pilot had closed the ask of the restored flight: the way out that exists. Unread rows are judged when the read
    /// works, and a flight that has moved since keeps what it recorded. One whose programs were being started is kept
    /// all the same, unless another flight is under way: Cancel this flight ends it.
    /// </summary>
    private bool DropSkipped(bool heldActive = false)
    {
        if (_rowsUnread || _flight is not { Status: FlightStatus.Open, Active: false } flight || flight.Id != _restored
            || _plan is not { MakePlanSkipped: true } || (flight.State.Starts is not null && !heldActive)) return false;
        // Its press may have booked: kept while that can't be written down beside it.
        if (!KeepPress()) return false;
        var typed = heldActive ? null : TypedFor(flight);
        DropRestored();
        // What was typed for another flight since is the newer one.
        _kept ??= typed;
        return true;
    }

    /// <summary>Discards a flight that never moved, as a restart does.</summary>
    private void DropRestored()
    {
        _recorder.Discard();
        (_flight, _detector, _figures, _plan, _network, _rowsUnread) = (null, null, null, null, null, false);
        (_starting, _restored, _mayBeOverdue, _longAgo) = (null, null, null, null);
        _generation++;
    }

    private void LookAtOverdue(DateTimeOffset now, bool moves)
    {
        if (_mayBeOverdue is null) return;
        if (_flight is not { Status: FlightStatus.Open, Active: false } flight || flight.Id != _mayBeOverdue)
        {
            (_mayBeOverdue, _longAgo) = (null, null);
            return;
        }
        if (Old(flight, now) is null) return;
        _longAgo = flight.Id;
        if (!moves) return;
        KeepPress();
        Finish(flight, FlightStatus.Incomplete, now, EndJudge.Stopped(EndFactsOf(flight, Plan?.Picked, null)));
        _recorder.Touch();
        // The end stands also when the file refuses it: the recorder keeps it queued and retries, while the flight
        // now in the sim is recorded as its own. It never moved, so nothing holds that one back.
        if (_recorder.Flush(now)) _recorder.Release();
        (_flight, _detector, _figures, _plan, _network, _starting, _restored, _mayBeOverdue, _longAgo) = (null, null, null, null, null, null, null, null, null);
        LogbookChanged(flight.Id);
        _generation++;
    }

    private bool BookingAskOpen(string id) =>
        _flight is { Status: FlightStatus.Open } flight && flight.Id == id && _plan is { } plan && plan.FlightId == id
        && plan.StateOf(AskId.MakePlan) == "open" && On.Booked;

    /// <summary>
    /// Whether this flight still wants booking in the window, by wayPoint or by the pilot. The flight id is compared and not the generation:
    /// loading the aircraft after Start raises the generation and must not close the window.
    /// </summary>
    public bool BookingWanted(string id) =>
        BookingAskOpen(id) && !_rowsUnread && AirlineAt is not null && _flight!.State.Booking is not { Known: true } && (!KeptOut(AirlineId) || BookingSent(id));

    /// <summary>The page of the booking this flight was started with may be open for the pilot: its plan is still to come.</summary>
    public bool BookingPageWanted(string id) => OnFoundBooking && BookingAskOpen(id) && AirlineAt is not null && !KeptOut(AirlineId);

    /// <summary>
    /// The time of a press that was allowed and is neither known not made nor answered by a booking number: the booking may exist. While
    /// it stands every job only looks and nothing is pressed. No time ends it, and finding no booking does not either. It is the flight's
    /// own, or an earlier flight's at the same site.
    /// </summary>
    public DateTimeOffset? OpenPress => OwnPress ?? EarlierPress?.At;

    private DateTimeOffset? OwnPress => _flight?.State.Booking is { PressedAt: { } at, Known: false } ? at : null;

    /// <summary>A booking may be made for this flight at a page of the airline's, and none was made or pressed for it.</summary>
    private bool Unbooked => _flight is { State.Booking: null or { PressedAt: null, Known: false } } && On.Booked;

    /// <summary>What an earlier flight left at this flight's site, whichever airline it was for: wayPoint can't surely tell at which one the site is.</summary>
    private BookingPress? EarlierPress => Unbooked && AirlineAt is { } site ? _presses.Of(site.Host) : null;

    /// <summary>Why wayPoint can't tell whether an earlier flight left a press; <see cref="PressNote.Read"/> when it can, or need not.</summary>
    private PressNote PressNote => Unbooked && AirlineAt is not null && Site.Books is not null ? _presses.Note : PressNote.Read;

    /// <summary>A press may have booked, or nobody can tell whether one did: every job only looks.</summary>
    private bool OnlyLooks => OpenPress is not null || PressNote != PressNote.Read;

    /// <summary>"I've booked it" stands: until the pilot asks for wayPoint's booking after a look that found none, every job only looks.</summary>
    private bool PilotBooked => _flight?.State.Booking is { PilotBooked: true, Known: false } || BookingUnseen;

    /// <summary>The flight was started while nobody could see whether a booking is open.</summary>
    private bool StartedUnseen => _flight?.State.Booking is { Unseen: true, PilotBooked: false, Known: false };

    /// <summary>It holds wayPoint back as "I've booked it" does. Where the pilot books by hand there is nothing to hold back but the page.</summary>
    private bool BookingUnseen => StartedUnseen && BooksForMe;

    /// <summary>The flight was started with an open booking.</summary>
    private bool OnFoundBooking => _flight?.State.Booking is { Found: true };

    /// <summary>The airline's page opens by itself with the start: not for a booking that is there, and unseen only for a look.</summary>
    public bool OpensAirline => !OnFoundBooking && !(StartedUnseen && !(BooksForMe && ValuesToBook() is not null));

    /// <summary>
    /// The flight held is about to be let go, or was taken up from an earlier run. Its press is written down beside it, also one of a
    /// wayPoint that kept none, unless its own plan or number has answered it.
    /// </summary>
    /// <returns>False: it is not written, and would be forgotten with the flight.</returns>
    private bool KeepPress()
    {
        if (_flight is not { } flight || OwnPress is not { } at || PlanAnswers) return true;
        // Its site is not known now, and a press made since there is this file has its entry.
        if (AirlineAt is not { } site) return _presses.Made(at) is not null;
        return _presses.Keep(new(AirlineId ?? "", site.Host, flight.Start?.From ?? "", flight.Start?.To ?? "", at));
    }

    /// <summary>The flight's own plan came, or the pilot said that it is booked where no plan is read. It answers this flight's press and no other, and never that of "Book again": the plan is older.</summary>
    private bool PlanAnswers => _flight?.State is not { Standing.Again: true, Booking.Known: false } && _plan is { } plan && plan.FlightId == _flight?.Id && plan.StateOf(AskId.MakePlan) is "seen" or "done";

    /// <summary>
    /// The flight may go though its press can't be written down: nothing can be pressed for it, or its booking ask was skipped, where the
    /// pilot has no word to say any more. A press of this wayPoint is in the note since before its click.
    /// </summary>
    private bool GoesWithPress => AirlineAt is null || _plan is { MakePlanSkipped: true };

    private void EndAnsweredPress()
    {
        if (OwnPress is { } at && PlanAnswers) _presses.End(at);
    }

    /// <summary>The one press was made, and whether it booked is not known yet: that is still read once the airline is switched off.</summary>
    public bool BookingSent(string id) => _flight?.Id == id && OnlyLooks;

    /// <summary>The airline of the flight held, else the pilot's, by what its plugin declared.</summary>
    public FlightAirline Site => FlightAirline.Of(_plugins, AirlineId);

    /// <summary>wayPoint books at the flight's airline.</summary>
    private bool BooksForMe => Does(On.Airline, Plugins.Contracts.SettingUse.Book) && !PlannerOut;

    /// <summary>The flight's planner is switched off, or was in this flight, and that takes the booking from wayPoint too.</summary>
    private bool PlannerOut => !_programs.Rules.BooksWithoutPlanner && On.Planner is { } planner && (KeptOut(planner) || TakenOff(planner));

    /// <summary>A switch took this flight's booking from wayPoint.</summary>
    public bool BookingOut(string id) => _flight is { } flight && flight.Id == id && (KeptOut(On.Airline) || PlannerOut);

    /// <summary>The job for the window; null when none is wanted or the flight has no pick.</summary>
    public BookingJob? BookingJobFor(string id, IBookingJobTold told)
    {
        if (KeptOut(AirlineId) || AirlineAt is not { } site) return null;
        // The pilot makes the plan there. Nothing is looked for or pressed on it.
        if (BookingPageWanted(id)) return new(id, BookingSite.For(site, AirlineId), BookingValues.None, false, told) { ByHand = true, OnBooking = true };
        if (!BookingWanted(id)) return null;
        // The pilot books, so this is no way to a press: the note of earlier ones is read again here too.
        if (!BooksForMe) _presses.Again();
        // The booking may be there already: whatever the switches say, the job only looks for it.
        if (OnlyLooks) return new(id, BookingSite.For(site, AirlineId), ValuesToLookFor(), true, told);
        // So it may once the pilot said that it is booked. With the switch off the job never presses anyway, and sees the pilot's own booking.
        if (PilotBooked && BooksForMe && ValuesToBook() is { } said) return new(id, BookingSite.For(site, AirlineId), said, true, told);
        // Without a flight picked on Fly there is nothing to fill in: the pilot picks it on the airline's page.
        if (!BooksForMe || ValuesToBook() is not { } values)
            return new(id, BookingSite.For(site, AirlineId), BookingValues.None, false, told) { ByHand = true };
        // A record without an open press is of a press that was not made: a look comes before the next one, also after a restart, and
        // for a flight whose record a backup may have lost.
        return new(id, BookingSite.For(site, AirlineId), values, false, told, CheckFirst: _flight!.State.Booking is not null || BeforeBackup(_flight.Start!.At) is not false);
    }

    /// <summary>What a look compares: the airports alone decide, so a flight without its pick is still looked for.</summary>
    private BookingValues ValuesToLookFor() =>
        // Of an earlier flight's press: its own airports. Without them no page of the airline can be that booking's.
        EarlierPress is { } earlier ? earlier.RouteKnown ? BookingValues.None with { From = earlier.From, To = earlier.To } : BookingValues.None
        : ValuesToBook() ?? BookingValues.None with { From = _flight?.Start?.From ?? "", To = _flight?.Start?.To ?? "" };

    /// <summary>From the Start and the pick alone: nothing read from the sim or a plan is booked.</summary>
    private BookingValues? ValuesToBook() =>
        _flight is { Start: { To: { } to } start, State.Pick: { } pick }
            ? new(start.From, to, pick.Registration, pick.Callsign, pick.Soon ? default : pick.DepartureTime,
                Site.NetworkWord(On.Network is { } network ? NetworkClient.FlightNetwork.Flown(_plugins, network).Name : null), pick.Row) { Soon = pick.Soon }
            : null;

    /// <summary>
    /// The one press of a flight: true only once it is in both files, first in the one that outlives the flight. A save that fails puts back what was there: no click follows. If the
    /// file has the press after all, a restart shows an open press, which is wrong towards not pressing.
    /// </summary>
    /// <param name="site">Where the window that asks is: the press is for the airline saved now, or for none.</param>
    public bool MayBook(string id, BookingSite site, BookingValues read, DateTimeOffset now)
    {
        if (ActsHeld || !BookingWanted(id) || _flight is not { } flight) return false;
        if (OnlyLooks || PilotBooked) return Held(BookingAt.CantTell);
        // Switched off since the window opened: the press is the pilot's.
        if (!BooksForMe) return Held(BookingAt.Yours);
        if (!string.Equals(AirlineAt!.Host, site.Start.Host, StringComparison.OrdinalIgnoreCase) || site.Airline is { } other && other != AirlineId) return Held(BookingAt.NotPressed);
        if (flight.Active) return Held(BookingAt.Moved);
        if (_recorder.Store is ReopeningStore { IsOpen: false } || (_recorder.Failed && !_recorder.Flush(now))) return Held(BookingAt.NotRecorded);
        if (read.Asked != ValuesToBook() || read.Departure == default) return Held(BookingAt.NotPressed);
        if (!_presses.Add(new(AirlineId ?? "", AirlineAt.Host, read.From, read.To, now))) return Held(BookingAt.NotRecorded);
        var (before, pick) = (flight.State.Booking, flight.State.Pick!);
        // The time the form has is the flight's from here on, in the same save as the press.
        Departs(new(now, null, null), read.Soon ? pick with { DepartureTime = read.Departure } : pick);
        _recorder.Touch();
        if (_recorder.Flush(now)) return true;
        Departs(before, pick);
        _presses.End(now);
        return Held(BookingAt.NotRecorded);

        void Departs(BookingRecord? press, Aircraft.FlightPick its)
        {
            (flight.State.Booking, flight.State.Pick) = (press, its);
            _plan?.PickIs(its);
            SyncValues();
        }

        bool Held(BookingAt why)
        {
            Booking(id, new(why), now);
            return false;
        }
    }

    /// <summary>
    /// After <see cref="MayBook"/> said yes: why the press is not to be made any more, while the flight still wants its booking. Null: it stands.
    /// The values are the Start's and the pick's, so nothing that is read later appears in them or goes missing.
    /// </summary>
    public BookingAt? BookingOff(string id, BookingValues read) => !BookingWanted(id) ? null
        : _flight!.Active ? BookingAt.Moved : PilotBooked ? BookingAt.CantTell : read.Asked != ValuesToBook() ? BookingAt.NotPressed : null;

    /// <summary>
    /// The press allowed just before was taken back in time, so it was never made: the flight has it again, after a look for a
    /// booking.
    /// </summary>
    public void BookingTakenBack(string id, DateTimeOffset recorded, BookingAt why, DateTimeOffset now)
    {
        BookingNotMade(id, recorded, now);
        Booking(id, new(why), now);
    }

    /// <summary>
    /// The press was not made, and that is certain: the record goes back at once, also for a flight that no longer wants its booking in the
    /// window, and what is kept beyond the flight goes also when the flight is gone. A record of an older run that holds two presses keeps them: nobody can tell what became of the first.
    /// </summary>
    /// <param name="recorded">The press's own time, as it was written down: word of an earlier press says nothing of a newer one.</param>
    public void BookingNotMade(string id, DateTimeOffset recorded, DateTimeOffset now)
    {
        var open = OpenPress is { } stands && stands.EqualsExact(recorded);
        if (_flight is { } flight && flight.Id == id && OwnPress is not null && open)
        {
            if (flight.State.Booking is not { Again: false } record) return;
            flight.State.Booking = record with { PressedAt = null, RetryAt = now };
            SyncValues();
            _recorder.Touch();
            _recorder.Flush(now);
        }
        _presses.End(recorded);
        // "Can't tell" was said of that press, and is not true any more. What a running job shows stays.
        if (open && _booking is { Step.At: BookingAt.CantTell }) DropBooking();
    }

    /// <summary>
    /// The pilot's "Try again": allowed while the booking ask is open, no booking number is known and wayPoint is not at
    /// it. With an open press nothing is written and the new job only looks. A press known not to be made may be made after a look.
    /// </summary>
    public CommandResult RetryBooking(string id, DateTimeOffset now)
    {
        if (!BookingWanted(id) || !BooksForMe || _flight is not { } flight) return CommandResult.NoAsk;
        if (_booking is { } held && held.FlightId == id && (held.Step.Works || held.Step.Waits)) return CommandResult.BookingBusy;
        _presses.Again();
        // It came as far as asking for the press, so the next job looks before it books.
        if (OnlyLooks || flight.State.Booking is not null || _booking is not { Step.At: BookingAt.NotRecorded or BookingAt.NotPressed or BookingAt.OtherAirline } stop
            || stop.FlightId != id) return CommandResult.Ok;
        flight.State.Booking = new(null, null, null, RetryAt: now);
        _recorder.Touch();
        if (_recorder.Flush(now)) return CommandResult.Ok;
        flight.State.Booking = null;
        return CommandResult.StoreUnavailable;
    }

    /// <summary>
    /// "I've booked it" was pressed. Kept with the flight, also over a restart, so that no other press than "Book it for me" makes wayPoint
    /// book. What an earlier look found is as old as that press, and a job that would book goes.
    /// </summary>
    /// <param name="stop">Ends the window's job, unless the pilot books in it: it says and does nothing after it.</param>
    public void SaidBooked(string id, Action stop, DateTimeOffset now)
    {
        if (_flight is not { Status: FlightStatus.Open } flight || flight.Id != id || !On.Booked || flight.State.Booking is { Known: true }
            || (!_rowsUnread && !BookingAskOpen(id))) return;
        // With an open press the job looks for that one, or is still reading what became of it.
        if (!OnlyLooks && _booking is not { Step.At: BookingAt.AlreadyBooked or BookingAt.Booked or BookingAt.NoPlanYet })
        {
            stop();
            // Where the pilot books, or no window is open, the step stays: nothing of it is a job's.
            if (_booking is not { Step.At: BookingAt.Yours or BookingAt.Closed or BookingAt.NoRuntime or BookingAt.Limited }) DropBooking();
        }
        if (flight.State.Booking is { PilotBooked: true }) return;
        flight.State.Booking = (flight.State.Booking ?? new(null, null, null)) with { PilotBooked = true };
        _recorder.Touch();
        // It stands also when the file refuses it: the recorder tries again.
        _recorder.Flush(now);
    }

    /// <summary>
    /// "Book it for me". After "I've booked it" it counts only once a look has ended and shows no booking: then the flight may be booked,
    /// after one more look. Before that the job only looks, and without that word it is as before.
    /// </summary>
    /// <param name="stop">Ends the look, whose window never books.</param>
    public CommandResult BookForMe(string id, Action stop, DateTimeOffset now)
    {
        if (!PilotBooked || OnlyLooks || !BooksForMe || !BookingWanted(id) || _booking is not { Step: { At: BookingAt.CantTell, Looked: true } } looked
            || looked.FlightId != id) return CommandResult.Ok;
        _presses.Again();
        if (OnlyLooks) return CommandResult.Ok;
        var before = _flight!.State.Booking;
        _flight.State.Booking = new(null, null, null, RetryAt: now);
        _recorder.Touch();
        if (!_recorder.Flush(now))
        {
            _flight.State.Booking = before;
            return CommandResult.StoreUnavailable;
        }
        stop();
        DropBooking();
        return CommandResult.Ok;
    }

    /// <summary>The job in the window only looks. Until that is told, a step that waits may be of the job that pressed.</summary>
    public bool BookingLooks { get; set; }
    public DateTimeOffset? DispatchedAt => _flight?.Start?.At;

    /// <summary>
    /// The pilot looked and says "No booking there": the open press ends, and the flight may be booked again after a look. The way out
    /// where wayPoint never finds an answer, so no switch refuses it. It is about the press that was shown and about no other.
    /// </summary>
    /// <param name="press">The time of the open press as the ask had it; null where wayPoint can't read whether there is one.</param>
    /// <param name="stop">Ends the window's job, before anything is written: it says and does nothing after it.</param>
    public CommandResult NoBookingThere(string id, DateTimeOffset? press, Action stop, DateTimeOffset now)
    {
        if (!BookingAskOpen(id) || _flight is not { } flight) return CommandResult.NoAsk;
        if (_rowsUnread) return CommandResult.StoreUnavailable;
        if (_booking is { } held && held.FlightId == id && (held.Step.Works || (held.Step.Waits && !BookingLooks))) return CommandResult.BookingBusy;
        // It may open or be written by now.
        _presses.Again();
        if (Plan is not { MayEndPress: true } || !(OpenPress is { } open ? press is { } shown && shown.EqualsExact(open) : press is null)) return CommandResult.QuestionChanged;
        stop();
        var own = OwnPress is not null;
        var before = flight.State.Booking;
        // First the flight, which looks before it books from now on, then the note: whatever stops in between leaves a press that holds it back.
        // "I've booked it" is about this flight's booking and stays: "Book it for me" is there again after a look that finds none.
        if (!Recorded(new(null, null, null, RetryAt: now, PilotBooked: before is { PilotBooked: true }) { Unseen = before is { Unseen: true } }))
        {
            flight.State.Booking = before;
            return CommandResult.StoreUnavailable;
        }
        // The flight's own press ends in its record at least, so that Cancel and End are open. A note that keeps it holds the site back as before.
        if (!(press is { } at ? _presses.Forget(at) : _presses.SetAside()) && !own)
        {
            if (!Recorded(before)) flight.State.Booking = before;
            return CommandResult.StoreUnavailable;
        }
        DropBooking();
        _log?.Invoke("The pilot looked and found no booking of the press before.");
        return CommandResult.Ok;

        bool Recorded(BookingRecord? record)
        {
            flight.State.Booking = record;
            SyncValues();
            _recorder.Touch();
            return _recorder.Flush(now);
        }
    }

    /// <summary>A step of the window's job. Each change is kept as an event: its name and time only.</summary>
    public void Booking(string id, BookingStep step, DateTimeOffset now)
    {
        // By what the job says of its press, never by the step alone: a look can stop at the same step, and that proves nothing.
        if (step.NotMade is { } recorded) BookingNotMade(id, recorded, now);
        // What the page of a booking that is there does is no step of booking it.
        if (OnFoundBooking || !BookingAskOpen(id) || (!BookingWanted(id) && _flight!.State.Booking is not { Known: true })) return;
        if (OnlyLooks)
        {
            // The booking may exist: nothing may invite a second one, and nothing says that it is there before its number was seen.
            if (step.At == BookingAt.NoPlanYet) return;
            // The earlier flight's own booking: what it means for this one follows with its number.
            if (step.At == BookingAt.Booked && EarlierPress is { } earlier && !IsRouteOf(earlier)) return;
            // The pilot looked at the page and closed it: what the look found stays said, and can still be answered.
            if (step.At == BookingAt.Closed && _booking is { } ended && ended.FlightId == id && PlanFlow.EndsLook(ended.Step)) return;
            if (step.At is BookingAt.Closed or BookingAt.NoRuntime or BookingAt.Limited)
                step = new(BookingAt.CantTell) { InBrowser = step.At == BookingAt.NoRuntime };
        }
        else if (PilotBooked)
        {
            // As above: the pilot closed the page of a look that found no booking.
            if (step.At == BookingAt.Closed && _booking is { Step.Looked: true } ended && ended.FlightId == id) return;
        }
        else if (step.Looked)
        {
            // A look for a press that turned out not to be made: there is nothing to look for any more, and the flight may be booked.
            DropBooking();
            return;
        }
        var changed = _booking is not { } held || held.FlightId != id || held.Step.At != step.At;
        _booking = (id, step);
        if (changed && !_rowsUnread && Plan is { } plan) Apply(plan.BookingSaid(step.At, now), now);
    }

    /// <summary>The booking page with its number was seen.</summary>
    /// <param name="press">The press it answers, by its own time; null when there was none, or the job did not know of one.</param>
    public bool Booked(string id, string number, DateTimeOffset now, DateTimeOffset? press = null)
    {
        var earlier = EarlierPress is { } left && press is { } answered && left.At.EqualsExact(answered) ? left : null;
        if (press is { } at) _presses.End(at);
        // A number for this flight answers its own press, whatever the job knew.
        if (OwnPress is { } own && BookingWanted(id)) _presses.End(own);
        if (!BookingWanted(id) || _flight is not { } flight) return false;
        // It is the booking of the earlier flight, on another route: this one is not booked, and that one is in its way.
        if (earlier is not null && !IsRouteOf(earlier))
        {
            Booking(id, new(BookingAt.BookingOpen), now);
            return false;
        }
        flight.State.Booking = new(flight.State.Booking?.PressedAt, number, now);
        var again = flight.State.Standing is { Again: true };
        if (again) flight.State.Standing = new(flight.State.Standing!.Made, BookingStands.Stands, ReadAt: now);
        _recorder.Touch();
        if (_booking is not { Step.At: BookingAt.Booked } said || said.FlightId != id) Booking(id, new(BookingAt.Booked), now);
        if (Plan is { } plan) Apply(again ? plan.BookedAgain(now) : plan.BookedAtAirline(now), now);
        if (again && Handled()?.RefreshAgain() == true && Plan is { } its) Apply(its.RefreshAgain(now), now);
        _recorder.Flush(now);
        return true;
    }

    private bool IsRouteOf(BookingPress press) => _flight?.Start is { } start && press.From == start.From && press.To == start.To;

    /// <summary>What the booking ask shows. It needs only the open ask: a finished job's words stay.</summary>
    public BookingStep? BookingStepOf(string id)
    {
        if (!BookingAskOpen(id)) return null;
        if (_booking is { } b && b.FlightId == id) return b.Step;
        if (_flight!.State.Booking is { Known: true }) return new(BookingAt.NoPlanYet);
        return OnlyLooks ? new(BookingAt.CantTell) : null;
    }

    /// <summary>Nothing is said of a job that is over.</summary>
    public void DropBooking() => _booking = null;
}
