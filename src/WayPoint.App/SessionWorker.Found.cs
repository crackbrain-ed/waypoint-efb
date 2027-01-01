using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Outside;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>The look before a flight of the airline: the readings it needs, and the start that follows it.</summary>
public sealed partial class SessionWorker
{
    /// <summary>The list held is from before a flight or the pilot's own visit to the airline, so it can't say that no booking is open.</summary>
    private DateTimeOffset? _listBefore;
    /// <summary>"Open bookings" was pressed, and the look for when the pilot comes back is still to come.</summary>
    private bool _bookingsOpen;

    /// <summary>The airline shows a booking on a page wayPoint can open. One that is asked by calls, or a pilot without wayPoint's windows, has no look.</summary>
    private bool LooksFirst(string? scenario) => _plans is { Lists: not null } plans && scenario is not null && !Jumpseating
        && plans.Setup.Programs.Scenarios.Of(scenario) is { Booked: true, Airline: { } airline } && airline == PilotsAirline && !KeptOut(airline)
        && AirlineToRead() is { } site && plans.Lists.ShowsBookings(site);

    /// <returns>True: the flight waits for the look, or for the pilot.</returns>
    private bool LookBeforeStart(FlightSession s, StartRequest request, DateTimeOffset now, out CommandResult started)
    {
        started = CommandResult.Ok;
        if (!LooksFirst(request.Scenario) || !s.CanStart) return false;
        // Nothing of a request that is refused is worth a look.
        if (s.Refused(request, now) is { } refused)
        {
            started = refused;
            return true;
        }
        SeeAirline(s);
        // A second press while it looks is the same press.
        if (s.LookReads(now)) return true;
        s.LookFirst(request, now);
        ReadForLook(s, again: false);
        started = LookJobs(now);
        return true;
    }

    private bool _lookTakenUp;

    /// <summary>A Dispatch whose look a restart cut short looks again, once, by the time it was pressed. What it finds is asked as ever.</summary>
    private void TakeUpLook(FlightSession s, DateTimeOffset now)
    {
        if (_lookTakenUp || !_hasHand || _plans is not { Setup.Loaded: true }) return;
        _lookTakenUp = true;
        if (s.Looks) return;
        if (s.CutShort(now) is not { } press || !s.CanStart || Jumpseating || !LooksFirst(press.Asked.Scenario) || s.Refused(press.Asked, now) is not null)
        {
            s.LeaveLook();
            return;
        }
        s.LookFirst(press.Asked with { ProfileName = ProfileName(s, press.Asked.Airframe) }, now, press.At);
        ReadForLook(s, again: false);
    }

    private void ReadForLook(FlightSession s, bool again)
    {
        // The pilot's window at the airline has its one place: it goes, as a Dispatch always took it.
        if (_bookingJob is { FlightId: "" })
        {
            EndBookingJob();
            // What the pilot did there wayPoint can't know.
            _listBefore = _plans?.Lists?.ReadAt;
        }
        _bookingsOpen = false;
        // The pilot's press on Dispatch is enough for this one reading, also without their switch for the airline.
        if (MayRead(s, out var site, forLook: true) == ListsResult.Ok && _plans!.Lists is { } lists)
        {
            var old = lists.View.At != ListsAt.Ready || lists.ReadAt == _listBefore;
            s.LookHeld(lists.Read(site, again || old, TakeAirlineWindow)?.At);
        }
        SeeAirline(s);
    }

    /// <summary>What the list says now, for the look and for Fly.</summary>
    private void SeeAirline(FlightSession s)
    {
        if (_plans is not { Lists: { } lists } || PilotsAirline is null || AirlineToRead() is not { } site || !lists.ShowsBookings(site))
        {
            s.AirlineSeen(null);
            return;
        }
        var view = lists.View;
        s.AirlineSeen(!(ReadsAirline || s.Looks) || AirlineOff is not null ? new(ListsAt.NotInUse, false, false, null, null, null) : new(view.At, lists.Busy, lists.Shown, view.ReadAt, view.Open, lists.Mark, lists.Held?.At)
            { Old = _bookingJob is { FlightId: "" } || view.ReadAt == _listBefore, Whole = view is { Cut: false, From: not null } });
    }

    /// <summary>After each work item: the look goes one step on.</summary>
    /// <returns>What came of a start it made; Ok while there is none.</returns>
    private CommandResult LookJobs(DateTimeOffset now)
    {
        var s = _session;
        SeeAirline(s);
        while (s.NextOfLook(now) is { } next)
        {
            switch (next)
            {
                case LookNext.ReadTracker read:
                    LookAtTracker(s, read.Booking, now);
                    break;
                case LookNext.ReadPlan:
                    // Held back or switched off: the place says so, and nothing waits for it.
                    CheckPlan(s, out _);
                    break;
                case LookNext.Fly fly:
                    return Begin(s, fly.Scenario, now, () => s.StartFound(fly.Scenario, now));
                case LookNext.Start start:
                    return Begin(s, start.Asked.Scenario!, now, () => s.Start(start.Asked, now));
                case LookNext.StartUnseen start:
                    return Begin(s, start.Asked.Scenario!, now, () => s.StartUnseen(start.Asked, now));
            }
        }
        return CommandResult.Ok;
    }

    /// <summary>A start the look made: all that follows a Dispatch follows it too.</summary>
    private CommandResult Begin(FlightSession s, string scenario, DateTimeOffset now, Func<CommandResult> start)
    {
        var result = StartNow(s, start, now, plan: false, out var remembered);
        if (result == CommandResult.Ok) _reads.Add(Task.Run(() => RememberStartAsync(scenario, remembered)));
        else s.LeaveLook();
        return result;
    }

    /// <summary>Only a tracker that runs: its log back to its last sign and, when that says it follows a flight, its window. Nothing is pressed.</summary>
    private void LookAtTracker(FlightSession s, TrackedFlight? booking, DateTimeOffset now)
    {
        if (_plans is not { Handling: { } parts } plans || s.TrackerBefore is not var (id, called, roles) || plans.Tracking.FirstOrDefault(t => t.Program == id) is not { } tracking)
        {
            s.TrackerFound(TrackerSeen.Nothing(now));
            return;
        }
        _reads.Add(Task.Run(async () =>
        {
            TrackerSeen seen;
            try
            {
                if ((await Task.Run(() => plans.Watch.Running([id]), _stop.Token)).GetValueOrDefault(id) != true) seen = TrackerSeen.Nothing(now);
                else if (await tracking.FollowsAsync(_stop.Token) is not { } follows) seen = new(false, FlightMatch.Unknown, false, now);
                else if (!follows) seen = TrackerSeen.Nothing(now);
                else
                {
                    var look = await Look(parts, called, roles, booking);
                    var known = look.Reach == WindowReach.Open;
                    // The log alone may be of a flight that was cancelled: what the window shows decides.
                    seen = !known ? new(false, FlightMatch.Unknown, false, now)
                        : new(look is { NoFlight: false, NoneListed: false, SignedOut: false, Page: TrackerPage.Other or TrackerPage.None }, booking is null ? FlightMatch.Unknown : look.Line, true, now);
                }
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e)
            {
                _log?.Invoke($"The look at {called} failed: {e.GetType().Name}");
                seen = new(false, FlightMatch.Unknown, false, now);
            }
            _work.Writer.TryWrite((session, _) => session.TrackerFound(seen));
        }));
    }

    /// <summary>"Look again", also the look when the pilot comes back from the airline's site.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> LookAgainAsync(bool back = false) => Command((s, now) => !back ? LookOnceMore(s, now) : _bookingsOpen ? LookBack(s, now) : CommandResult.Ok);

    /// <summary>The look that comes by itself is only with the pilot's switch for the airline. Without it the form stands free, and the next Dispatch looks.</summary>
    private CommandResult LookBack(FlightSession s, DateTimeOffset now)
    {
        if (ReadsAirline) return LookOnceMore(s, now);
        _bookingsOpen = false;
        s.LeaveLook();
        return CommandResult.Ok;
    }

    private CommandResult LookOnceMore(FlightSession s, DateTimeOffset now)
    {
        if (!s.CanStart) return CommandResult.FlightOpen;
        if (Jumpseating) return CommandResult.Jumpseating;
        SeeAirline(s);
        if (s.LookReads(now)) return CommandResult.Ok;
        s.LookAgain(now);
        ReadForLook(s, again: true);
        return CommandResult.Ok;
    }

    /// <summary>"Fly this booking", and "Use this plan" with the plan that was shown. The list is read again first when it is old.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> FlyBookingAsync(string? scenario, string? plan, string? from, string? to) => HandCommand((s, now) =>
    {
        if (Jumpseating) return CommandResult.Jumpseating;
        if (!LooksFirst(scenario)) return CommandResult.QuestionChanged;
        SeeAirline(s);
        var result = s.FlyBooking(scenario, plan, (from, to), now);
        if (result != CommandResult.Ok) return result;
        ReadForLook(s, again: false);
        return LookJobs(now);
    });

    public Task<(CommandResult Result, Snapshot Snapshot)> NotItsPlanAsync(string plan) => Command((s, _) => s.NotItsPlan(plan));

    public Task<(CommandResult Result, Snapshot Snapshot)> AnotherFlightAsync() => Command((s, now) => s.AnotherFlight(now));

    /// <summary>"Go on" though nobody could see whether a booking is open: nothing is booked until a look showed none.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> GoOnAsync() => HandCommand((s, now) =>
        s.GoesOn(now) is { } asked ? Begin(s, asked.Scenario!, now, () => s.StartUnseen(asked, now)) : CommandResult.QuestionChanged);

    /// <summary>"Fly without the airline": the look and the Dispatch that waited for it go. The form is there for another way to fly.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> LeaveLookAsync() => Command((s, _) =>
    {
        s.LeaveLook();
        return CommandResult.Ok;
    });

    /// <summary>"Sign in": the window of the reading that stands there comes before the pilot, and the look goes on by itself after it.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> SignInForLookAsync() => Command((s, now) =>
    {
        if (_plans?.Lists?.Show() != true) return LookOnceMore(s, now);
        s.LookGoesOn(now);
        return CommandResult.Ok;
    });

    /// <summary>The airline's window without a flight was closed.</summary>
    private void BackFromBookings(FlightSession s, DateTimeOffset now)
    {
        // What the pilot did there wayPoint can't know.
        _listBefore = _plans?.Lists?.ReadAt;
        if (_bookingsOpen && s.CanStart) LookBack(s, now);
    }
}
