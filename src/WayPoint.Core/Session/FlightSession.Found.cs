using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>Before a flight of an airline is started: what the pilot has already. Nothing is booked, changed or cancelled here.</summary>
public sealed partial class FlightSession
{
    public static readonly TimeSpan PlaceLimit = TimeSpan.FromSeconds(60), LookLimit = TimeSpan.FromSeconds(90);

    /// <summary>A press older than this starts nothing by itself any more, and neither does a plan read before it serve.</summary>
    private static readonly TimeSpan PressCounts = AirlineListWindow.Kept;

    private sealed class FoundLook
    {
        public DateTimeOffset Since;
        /// <summary>The press that starts something by itself once the look is over. A later look does not make it younger.</summary>
        public DateTimeOffset Pressed;
        /// <summary>The Dispatch that waits for this look.</summary>
        public StartRequest? Asked;
        /// <summary>"Fly this booking" waits for it: the way to fly, and the booking that was shown.</summary>
        public string? Flies;
        public (string? Number, string From, string To) Shown;
        /// <summary>The site's own limit kept the list from being read again.</summary>
        public DateTimeOffset? Held;
        /// <summary>The pilot asked for a look, so a plan read before it does not serve.</summary>
        public bool Anew;
        public DateTimeOffset? TrackerSince, PlanSince;
        public TrackerSeen? Tracker;

        public bool StartsByItself(DateTimeOffset now) => now - Pressed < PressCounts;
    }

    private FoundLook? _beforeStart;
    private AirlineSeen? _airlineSeen;
    /// <summary>What the planner gave in the last look the pilot pressed for, whole.</summary>
    private (PlanAnswer.Got? Got, DateTimeOffset At, bool None)? _planGot;
    /// <summary>The pilot wants another flight than the one that is booked.</summary>
    private bool _anotherFlight;
    /// <summary>The plan the pilot said is not the booking's.</summary>
    private string? _notItsPlan;
    /// <summary>What the logbook says of the open booking, until that changes.</summary>
    private (string Number, DateTimeOffset? At)? _flownBooking;
    private IReadOnlySet<string>? _flownPlans;

    private void ForgetFlown() => (_flownBooking, _flownPlans) = (null, null);

    public void AirlineSeen(AirlineSeen? seen) => _airlineSeen = seen;

    /// <summary>The planner's answer to a look, with its document.</summary>
    public void PlanAnswered(PlanAnswer? answer, DateTimeOffset now) => _planGot = (answer as PlanAnswer.Got, now, answer is PlanAnswer.NotFound);

    public void TrackerFound(TrackerSeen seen)
    {
        if (_beforeStart is { TrackerSince: not null } look) look.Tracker = seen;
    }

    /// <summary>Why a Dispatch would be refused as it is typed; null when it would not.</summary>
    public CommandResult? Refused(StartRequest request, DateTimeOffset now) => Start(request, now, null, only: true) is var said and not CommandResult.Ok ? said : null;

    /// <summary>A look stands, begun by a press.</summary>
    public bool Looks => _beforeStart is not null;

    /// <summary>The look still reads: a press meanwhile is part of it.</summary>
    public bool LookReads(DateTimeOffset now) => _beforeStart is not null && LookStands(now) is LookAt.Reading;

    /// <summary>A Dispatch that waits for the look.</summary>
    public void LookFirst(StartRequest asked, DateTimeOffset now)
    {
        ForgetFlown();
        _beforeStart = new() { Since = now, Pressed = now, Asked = asked };
    }

    /// <summary>One look more, on the pilot's press or when they come back from the airline's site.</summary>
    public void LookAgain(DateTimeOffset now)
    {
        ForgetFlown();
        _beforeStart = new() { Since = now, Pressed = _beforeStart?.Pressed ?? default, Anew = true, Asked = _anotherFlight ? null : _beforeStart?.Asked };
    }

    /// <summary>"Open bookings": what the pilot does there wayPoint can't know, so the press of before starts nothing by itself any more.</summary>
    public void BookingsOpened()
    {
        if (_beforeStart is { } look) look.Pressed = default;
    }

    /// <summary>The pilot is at the airline's window now: the look has its time anew.</summary>
    public void LookGoesOn(DateTimeOffset now)
    {
        if (_beforeStart is { } look) look.Since = now;
    }

    /// <summary>The site's limit: what was read before stays, and says when it was.</summary>
    public void LookHeld(DateTimeOffset? until)
    {
        if (_beforeStart is { } look) look.Held = until;
    }

    public void LeaveLook() => (_beforeStart, _anotherFlight, _notItsPlan, _itsPlan) = (null, false, null, null);

    /// <summary>The Dispatch that "Go on" starts though nobody could see whether a booking is open; null when none waits.</summary>
    public StartRequest? GoesOn(DateTimeOffset now) => _beforeStart is { Asked: { } asked } && OpenReport() is null
        && (LookStands(now) is LookAt.Reading or LookAt.SignedOut or LookAt.ChooseAirline or LookAt.RobotCheck or LookAt.Limited or LookAt.Unread
            || Rows(now)!.Any(r => r.Main == FoundPress.GoOn || r.Links.Contains(FoundPress.GoOn))) ? asked : null;

    /// <summary>"Another flight": the booking stays, and nothing is started beside it.</summary>
    public CommandResult AnotherFlight(DateTimeOffset now)
    {
        if (!CanStart) return CommandResult.FlightOpen;
        if (_beforeStart is null && Open is null) return CommandResult.QuestionChanged;
        _anotherFlight = true;
        _beforeStart ??= new() { Since = now, Tracker = TrackerSeen.Nothing(now) };
        (_beforeStart.Asked, _beforeStart.Flies) = (null, null);
        return CommandResult.Ok;
    }

    /// <param name="plan">The plan the pilot was shown.</param>
    public CommandResult NotItsPlan(string plan)
    {
        if (!CanStart) return CommandResult.FlightOpen;
        if (_planGot?.Got?.Plan.RequestId != plan) return CommandResult.QuestionChanged;
        _notItsPlan = plan;
        return CommandResult.Ok;
    }

    /// <summary>
    /// "Fly this booking": the look goes on with it, and the flight starts once the booking was seen to be the same. It counts only for a
    /// booking that is offered.
    /// </summary>
    /// <param name="its">With "Yes, fly it": the plan the pilot was shown.</param>
    /// <param name="shown">The booking the pilot was shown.</param>
    public CommandResult FlyBooking(string? scenario, string? its, (string? From, string? To) shown, DateTimeOffset now)
    {
        if (scenario is null || !Scenarios.Has(scenario) || !Scenarios.Of(scenario).Booked) return CommandResult.UnknownScenario;
        if (!CanStart) return CommandResult.FlightOpen;
        if (Rows(now) is not { } rows || Open is not { From: { } from, To: { } to } || (from, to) != shown || FlownBooking() is not null
            || rows.Any(r => r.Case is FoundCase.EndNotOver or FoundCase.EndInTracker || (r.Case == FoundCase.Tracked && r.Main is not (FoundPress.FlyBooking or FoundPress.ItsPlan)))) return CommandResult.QuestionChanged;
        if (its is not null)
        {
            if (_planGot?.Got?.Plan is not { } plan || plan.RequestId != its || Proof(plan) != PlanOfBooking.NotProven) return CommandResult.QuestionChanged;
            _itsPlan = its;
        }
        _anotherFlight = false;
        _beforeStart = new() { Since = now, Pressed = now, Flies = scenario, Shown = (_airlineSeen?.Mark?.Number, from, to), Tracker = _beforeStart?.Tracker };
        return CommandResult.Ok;
    }

    /// <summary>The plan the pilot said yes to.</summary>
    private string? _itsPlan;

    private OpenBooking? Open => _airlineSeen?.Open;

    private bool AirlineReads(DateTimeOffset now) => _airlineSeen is { Busy: true } seen
        && (seen is { Shown: true, At: ListsAt.SignedOut or ListsAt.ChooseAirline or ListsAt.RobotCheck }
            || (seen.At == ListsAt.Reading && (_beforeStart is not { } look || now - look.Since < PlaceLimit)));

    /// <summary>The list was read for this look, or not long before it.</summary>
    private bool AirlineRead => _airlineSeen is { At: ListsAt.Ready } && _beforeStart?.Held is null;

    /// <summary>With a last reading that the limit keeps from being renewed the booking of then still counts.</summary>
    private bool BookingCounts => Open is not null && _airlineSeen is { At: ListsAt.Ready };

    private bool TrackerReads(DateTimeOffset now) => _beforeStart is { TrackerSince: { } since, Tracker: null } && now - since < PlaceLimit;

    private bool PlanReads(DateTimeOffset now) => _beforeStart is { PlanSince: { } since } && _planLook is { State: "checking" } && now - since < PlaceLimit;

    private bool PlanServes(FoundLook look) => _planGot is { } held && (look.Anew ? held.At >= look.Since : look.Since - held.At < PressCounts);

    private bool Late(FoundLook look, DateTimeOffset now) => now - look.Since >= LookLimit;

    /// <summary>What the look needs next; null while something is read, or a question stands.</summary>
    public LookNext? NextOfLook(DateTimeOffset now)
    {
        if (_beforeStart is not { } look) return null;
        if (!CanStart)
        {
            LeaveLook();
            return null;
        }
        if (AirlineReads(now))
        {
            // The pilot signs in or answers there: the look has its time after that.
            if (_airlineSeen is { Shown: true, At: not ListsAt.Reading }) look.Since = now;
            return null;
        }
        var booked = BookingCounts;
        if (!Late(look, now))
        {
            if (look is { TrackerSince: null, Tracker: null })
            {
                look.TrackerSince = now;
                return new LookNext.ReadTracker(booked && Open is { From: { } from, To: { } to } ? new(null, from, to) : null);
            }
            if (booked && !_anotherFlight && Open!.From is not null && look.PlanSince is null && !PlanServes(look) && FlownBooking() is null)
            {
                look.PlanSince = now;
                return new LookNext.ReadPlan();
            }
            if (TrackerReads(now) || PlanReads(now)) return null;
        }
        if (look.Flies is { } scenario)
        {
            if (look.StartsByItself(now) && MayFly(look)) return new LookNext.Fly(scenario);
            // Another booking, none, or one that can't be seen: the question stands again.
            look.Flies = null;
            return null;
        }
        var asked = look.StartsByItself(now) ? look.Asked : null;
        if (Rows(now) is { Count: > 0 })
        {
            if (asked is not { Asks: false }) return null;
            return AirlineRead && !BookingCounts ? new LookNext.Start(asked) : new LookNext.StartUnseen(asked);
        }
        // Nothing is in the way of the form.
        LeaveLook();
        return asked is null ? null : new LookNext.Start(asked);
    }

    /// <summary>The booking is the one that was shown, and its plan is known, said, or not there.</summary>
    private bool MayFly(FoundLook look) => OpenReport() is null && BookingCounts && Open is { From: { } from, To: { } to } && (from, to) == (look.Shown.From, look.Shown.To)
        && _airlineSeen?.Mark?.Number == look.Shown.Number && FlownBooking() is null && look.Tracker is not { Tracks: true, Match: not FlightMatch.Same }
        && !(PlanServes(look) && _planGot?.Got?.Plan is { } plan && Proof(plan) == PlanOfBooking.NotProven && plan.RequestId != _itsPlan && plan.RequestId != _notItsPlan);

    private PlanOfBooking Proof(PlanSummary plan) => Open is { From: { } from, To: { } to }
        ? BookingProof.Of(plan, new(from, to, _airlineSeen?.Mark?.Number, _airlineSeen?.Mark?.PlanId), Site.PlanTag, _flownPlans ??= FlownPlans()) : PlanOfBooking.Other;

    /// <summary>When the open booking was flown: a completed flight has its number, and its report was sent or said to be. Null otherwise.</summary>
    private DateTimeOffset? FlownBooking()
    {
        if (_airlineSeen?.Mark?.Number is not { } number) return null;
        // The flight on screen: its report may have gone out a moment ago.
        if (_flight is { Status: FlightStatus.Completed } ended && ended.State.Booking?.Number == number && !_rowsUnread && Plan?.StateOf(AskId.TrackerComplete) is "seen" or "done")
            return ended.EndedAt ?? ended.StartedAt;
        if (_flownBooking is { } held && held.Number == number) return held.At;
        DateTimeOffset? at = null;
        try
        {
            foreach (var flight in _recorder.Store.LoadNewest(_source, 20, completedOnly: true).Where(f => f.State.Booking?.Number == number))
                if (flight.State.Booking!.ReportSaid || _recorder.Store.LoadNetwork(flight.Id).Asks.Any(a => a.Id == AskIds.Shown(AskId.TrackerComplete) && a.ClosedHow is "seen" or "done"))
                    at = flight.EndedAt ?? flight.StartedAt;
        }
        catch (StoreException) { return null; }
        _flownBooking = (number, at);
        return at;
    }

    /// <summary>"It's sent" of a flight that is put away: kept with it, so that its booking is not offered again.</summary>
    /// <returns>False when it could not be saved: it is still to be said.</returns>
    private bool KeepSaidSent(string id)
    {
        ForgetFlown();
        try
        {
            // The flight just finished is still held, and saved from here: what is written beside it would be lost.
            var held = _flight?.Id == id ? _flight : null;
            if ((held ?? _recorder.Store.Load(id)) is not { State.Booking: { Number: not null } booking } flight) return true;
            flight.State.Booking = booking with { ReportSaid = true };
            if (held is null) _recorder.Store.Save(new(flight, [], [], []));
            else
            {
                _recorder.Touch();
                if (!_recorder.Flush(_clockNow, stamp: false)) return false;
            }
            return true;
        }
        catch (StoreException) { return false; }
    }

    /// <summary>What was found, the question first; null while there is nothing to say.</summary>
    private IReadOnlyList<FoundRow>? Rows(DateTimeOffset now)
    {
        if (!CanStart) return null;
        List<FoundRow> rows = [];
        var look = _beforeStart;
        if (look is not null && OpenReport() is { } open)
            rows.Add(new(FoundCase.EndNotOver, FoundPress.AnswerEnd, [FoundPress.EndAsItIs]) { Flight = open.FlightId, From = _flight?.Start?.From, To = _flight?.Start?.To });
        var (from, to) = (Open?.From, Open?.To);
        var readAt = _airlineSeen?.ReadAt;
        var second = rows.Count;
        // A Dispatch that waits is never held by a booking: what it starts books nothing.
        FoundPress[] goesOn = look?.Asked is null || OpenReport() is not null ? [] : [FoundPress.GoOn];
        FoundRow? its = null;
        if (Open is not null && (look is null || BookingCounts))
        {
            var flown = FlownBooking();
            var plan = look is null || PlanServes(look) ? _planGot?.Got?.Plan : null;
            var proof = plan is null ? (PlanOfBooking?)null : Proof(plan);
            var shown = plan is null ? null : new FoundPlan(plan.RequestId, plan.Origin.Icao, plan.Destination.Icao, plan.MadeAt);
            FoundRow row = from is null
                    ? new(FoundCase.RouteUnread, FoundPress.OpenBookings, _anotherFlight ? [FoundPress.LookAgain, .. goesOn] : [FoundPress.LookAgain, FoundPress.AnotherFlight, .. goesOn])
                : flown is not null ? new(FoundCase.Flown, FoundPress.OpenBookings, _anotherFlight ? [FoundPress.LookAgain, .. goesOn] : [FoundPress.AnotherFlight, .. goesOn])
                : _anotherFlight ? new(FoundCase.StaysBooked, FoundPress.OpenBookings, [FoundPress.FlyBooking, FoundPress.LookAgain, .. goesOn])
                : proof is PlanOfBooking.Linked or PlanOfBooking.Numbered ? new(FoundCase.PlanProven, FoundPress.FlyBooking, [FoundPress.AnotherFlight]) { Plan = shown }
                : proof is PlanOfBooking.NotProven && plan!.RequestId != _notItsPlan
                    ? new(FoundCase.PlanAsked, FoundPress.ItsPlan, [FoundPress.NotItsPlan, FoundPress.AnotherFlight]) { Plan = shown }
                // A plan that was flown is not named either.
                : proof is not null || _planGot is { None: true } ? new(FoundCase.PlanMissing, FoundPress.FlyBooking, [FoundPress.AnotherFlight]) { Plan = proof == PlanOfBooking.Flown ? null : shown }
                : new(FoundCase.PlanUnread, FoundPress.FlyBooking, [FoundPress.AnotherFlight]);
            rows.Add(its = row with { From = from, To = to, FlownAt = flown, ReadAt = readAt, Again = look?.Held });
        }
        else if (look is not null && !AirlineReads(now) && !AirlineRead)
        {
            // Without a Dispatch that waits there is nothing to go on with: the form is there.
            var signedOut = _airlineSeen?.At == ListsAt.SignedOut;
            // The airline's plugin is not in use: another look would find no more.
            rows.Add(_airlineSeen?.At == ListsAt.NotInUse ? new(FoundCase.Unread, goesOn is [var press] ? press : null, [FoundPress.OpenBookings])
                : signedOut ? new(FoundCase.SignedOut, FoundPress.SignIn, [FoundPress.WithoutAirline, FoundPress.LookAgain]) { ReadAt = readAt }
                : new(FoundCase.Unread, FoundPress.LookAgain, [.. _airlineSeen?.At is ListsAt.ChooseAirline or ListsAt.RobotCheck ? new[] { FoundPress.SignIn } : [], .. goesOn]) { ReadAt = readAt, Again = look.Held ?? _airlineSeen?.Again });
        }
        // What the tracker follows is asked before the booking. Is it that booking, its presses and its plan are the booking's own.
        if (look?.Tracker is { Tracks: true } tracker)
        {
            var same = tracker.Match == FlightMatch.Same && from is not null ? its : null;
            var flies = same?.Main is FoundPress.FlyBooking or FoundPress.ItsPlan;
            rows.Insert(second, _anotherFlight ? new(FoundCase.EndInTracker, FoundPress.LookAgain, []) { ReadAt = tracker.At }
                : new(FoundCase.Tracked, flies ? same!.Main : FoundPress.LookAgain, flies ? same!.Links : [FoundPress.AnotherFlight])
                    { From = same?.From, To = same?.To, Plan = same?.Main == FoundPress.ItsPlan ? same.Plan : null, ReadAt = tracker.At });
        }
        return rows;
    }

    private LookAt LookStands(DateTimeOffset now)
    {
        var at = _airlineSeen?.At;
        if (AirlineReads(now)) return at switch { ListsAt.SignedOut => LookAt.SignedOut, ListsAt.ChooseAirline => LookAt.ChooseAirline, ListsAt.RobotCheck => LookAt.RobotCheck, _ => LookAt.Reading };
        if (_beforeStart is { } look && !Late(look, now) && (look is { TrackerSince: null, Tracker: null } || TrackerReads(now) || PlanReads(now))) return LookAt.Reading;
        if (AirlineRead || BookingCounts) return LookAt.Asks;
        return at switch
        {
            ListsAt.SignedOut => LookAt.SignedOut, ListsAt.ChooseAirline => LookAt.ChooseAirline, ListsAt.RobotCheck => LookAt.RobotCheck,
            _ => _beforeStart?.Held is not null || at == ListsAt.Limited ? LookAt.Limited : LookAt.Unread,
        };
    }

    private FoundView? FoundNow(DateTimeOffset now)
    {
        if (!CanStart || (_beforeStart is null && _airlineSeen is null)) return null;
        var stands = LookStands(now);
        var reading = _beforeStart is not null && (stands == LookAt.Reading || AirlineReads(now));
        var rows = reading ? [] : Rows(now) ?? [];
        var none = _airlineSeen is { At: ListsAt.Ready, Open: null } && _beforeStart?.Held is null ? _airlineSeen.ReadAt : null;
        if (_beforeStart is not { } look) return rows.Count == 0 && none is null ? null : new([], rows) { NoBooking = none };
        return new(PlacesOf(look, now), rows)
        {
            Since = reading ? look.Since : null, Until = reading && stands == LookAt.Reading ? look.Since + LookLimit : null, Starts = look.StartsByItself(now) && (look.Asked is not null || look.Flies is not null), NoBooking = none,
            Scenario = look.Asked?.Scenario ?? look.Flies, GoesOn = GoesOn(now) is not null,
        };
    }

    private IReadOnlyList<FoundPlaceView> PlacesOf(FoundLook look, DateTimeOffset now)
    {
        var at = _airlineSeen?.At ?? ListsAt.None;
        var busy = AirlineReads(now);
        List<FoundPlaceView> places =
        [
            new(FoundPlace.Airline, busy ? FoundPlaceAt.Reading : AirlineRead ? FoundPlaceAt.Read : FoundPlaceAt.NotRead)
            {
                Why = busy ? at == ListsAt.Reading ? null : at : AirlineRead ? null : look.Held is null ? at : ListsAt.Limited, ReadAt = _airlineSeen?.ReadAt, Again = look.Held ?? _airlineSeen?.Again,
            },
        ];
        if (TrackerBefore is not null)
            places.Add(new(FoundPlace.Tracker, look.Tracker is { Read: true } ? FoundPlaceAt.Read : look.Tracker is not null ? FoundPlaceAt.NotRead
                : look.TrackerSince is null ? FoundPlaceAt.Waiting : TrackerReads(now) ? FoundPlaceAt.Reading : FoundPlaceAt.NotRead) { ReadAt = look.Tracker is { Read: true } its ? its.At : null });
        if (BookingCounts && !_anotherFlight)
            places.Add(new(FoundPlace.Planner, PlanReads(now) ? FoundPlaceAt.Reading : PlanServes(look) && _planGot?.Got is not null ? FoundPlaceAt.Read : look.PlanSince is null ? FoundPlaceAt.Waiting : FoundPlaceAt.NotRead)
                { ReadAt = PlanServes(look) && _planGot is { Got: not null, At: var read } ? read : null });
        return places;
    }

    /// <summary>
    /// Starts the flight with the booking that was found: done by hand, seen when it was read. No booking job follows and no page opens.
    /// The airports are the booking's, and all else is its plan's.
    /// </summary>
    public CommandResult StartFound(string scenario, DateTimeOffset now)
    {
        if (Open is not { From: { } from, To: { } to } || _airlineSeen is not { Mark: var mark } seen) return CommandResult.QuestionChanged;
        var (got, yes) = (_beforeStart is { } look && PlanServes(look) ? _planGot?.Got : null, _itsPlan);
        var taken = got is null ? PlanOfBooking.Other : Proof(got.Plan);
        var result = Start(new(scenario, from, to), now, new BookingRecord(null, mark?.Number, seen.ReadAt ?? now) { Found = true, PlanId = mark?.PlanId });
        if (result != CommandResult.Ok) return result;
        // A press left by an earlier flight on this route is answered by it.
        if (AirlineAt is { } site && _presses.Of(site.Host) is { } left && (left.From, left.To) == (from, to)) _presses.End(left.At);
        if (got is not null && Plan is { } plan && (taken is PlanOfBooking.Linked or PlanOfBooking.Numbered || got.Plan.RequestId == yes))
            // A proven plan is the booking's own; one the pilot said yes to is taken by hand, and what rests on proof is not done with it.
            Apply(plan.Read(got, now, chosen: taken is PlanOfBooking.NotProven), now);
        // The planner was not read in the look: once, as the flight begins.
        if (got is null) _wanted = ReadReason.Start;
        return result;
    }

    /// <summary>Starts the flight that was asked for though nobody could see whether a booking is open: nothing books until a look showed none.</summary>
    public CommandResult StartUnseen(StartRequest asked, DateTimeOffset now)
    {
        var result = Start(asked, now, new BookingRecord(null, null, null) { Unseen = true });
        // The page waits for the pilot's press, and the ask says so.
        if (result == CommandResult.Ok && !OpensAirline && _flight is { Id: var id }) Booking(id, new(BookingAt.Yours), now);
        return result;
    }
}
