using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Outside;
using WayPoint.Core.Session;

namespace WayPoint.App;

// The tracker's start never waits for a look, only for the answer to what it found.
public sealed partial class SessionWorker
{
    /// <summary>A look that takes longer is given up: what it says then comes too late for the start.</summary>
    public static readonly TimeSpan StandingLimit = TimeSpan.FromSeconds(60);

    private (string Flight, DateTimeOffset Since)? _standing;
    /// <summary>The username the airline's list named as the flight began, and the bookings. In memory only: after a restart nothing proves that it is the same.</summary>
    private (string Flight, string? Pilot, BookingsBefore Bookings)? _standingPilot;
    /// <summary>The flight began on a list from before the pilot's own visit to the airline, or before another flight.</summary>
    private bool _startedOnOld;

    /// <summary>After each work item: begins a look that is due, and takes up what it said.</summary>
    private void StandingJobs(FlightSession s, DateTimeOffset now)
    {
        if (_plans is not { Lists: { } lists }) return;
        // From the Dispatch on: the aircraft in the sim may have had its flight before it.
        var flight = s.OfAirline ? s.FlightId : null;
        if (flight != _standingPilot?.Flight) _standingPilot = flight is null ? null : (flight, lists.Pilot, BookingsBefore.Of(lists.View, lists.Mark, _startedOnOld));
        s.BackCounts = _standingPilot?.Pilot is not null && ReadsAirline && AirlineOff is null && AirlineToRead() is { } site && lists.ShowsBookings(site);
        if (_standing is null) BeginStanding(s, lists, now);
        // A return waits only for the pilot to close the airline's window.
        if (_standing is null && !(s.StandingDue() == StandingLook.Back && _plans.Booking?.Busy == true)) s.LeaveBack();
        if (_standing is not { } look) return;
        var (busy, told) = lists.Stands;
        if (s.FlightId == look.Flight && !s.BackOver && busy && told == ListsAt.Reading)
        {
            if (now - look.Since < StandingLimit) return;
            told = ListsAt.NoAnswer;
        }
        if (told == ListsAt.Limited && lists.Held is { Why: OutsideWhy.Down }) told = ListsAt.SiteDown;
        // Nobody is asked to sign in, to choose or to read in the middle of a start.
        if (busy) lists.Stop();
        EndStanding(s, lists, told != ListsAt.Ready || lists.View is not { } view ? new(told) : new(told, view is { Cut: false, From: not null },
            lists.Pilot is { } pilot && string.Equals(pilot, _standingPilot?.Pilot, StringComparison.OrdinalIgnoreCase), view.Open, lists.Mark?.Number)
            { NoTurn = lists.NoTurn, Down = lists.BookingDown, PilotUnread = lists.Pilot is null, Made = _standingPilot?.Bookings.MadeSince(lists.Mark?.Number) }, now);
    }

    private void BeginStanding(FlightSession s, AirlineListWindow lists, DateTimeOffset now)
    {
        if (!Acts || s.StandingDue() is not { } due || s.FlightId is not { } id || s.AirlineId != PilotsAirline || lists.Busy || SignInOpen
            || MayRead(s, out var site, standing: true) != ListsResult.Ok || !lists.ShowsBookings(site)) return;
        _standing = (id, now);
        if (!s.StandingBegins(due, now)) EndStanding(s, lists, new(ListsAt.None), now);
        // The turns kept for a booking stay the booking's.
        else if (lists.Read(site, again: true, TakeAirlineWindow, quiet: true) is { } held)
            EndStanding(s, lists, new(held.Why == OutsideWhy.Down ? ListsAt.SiteDown : due == StandingLook.Back ? ListsAt.None : ListsAt.Limited), now);
    }

    private void EndStanding(FlightSession s, AirlineListWindow lists, StandingSeen seen, DateTimeOffset now)
    {
        var id = _standing!.Value.Flight;
        var (back, flies) = (s.BackReads(id), false);
        if (!back) flies = s.StandingRead(id, seen, now);
        else if (s.BackRead(id, seen, now)) ReadAfterBooking(id);
        _standing = null;
        // It was not read to pick a flight: no events follow it, and the next Dispatch reads for itself.
        (_flightsRead, _listBefore) = (lists.Began, lists.ReadAt);
        if (!flies || !Acts) return;
        SeeAirline(s);
        if (s.LetGoForBooking(id, now) is { } scenario) Begin(s, scenario, now, () => s.StartFound(scenario, now));
    }

    /// <summary>wayPoint's page is in front again. Whether anything is looked at is decided here, and a return that looks at nothing says nothing.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> CameBackAsync(string id) => Command((s, now) =>
    {
        if (_standing is null && Acts && s.CameBack(id)) StandingJobs(s, now);
        return CommandResult.Ok;
    });

    /// <summary>"Book again": the built job, which looks before its one press.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> BookAgainAsync(string id) => HandCommand((s, now) =>
    {
        if (Jumpseating) return CommandResult.Jumpseating;
        if (_plans is not { Booking: { } window }) return CommandResult.QuestionChanged;
        var result = s.BookAgain(id, now);
        if (result == CommandResult.Ok) BookAnew(s, window, id, now);
        return result;
    });

    /// <summary>"Fly this booking" at a booking that is another one now.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> FlyChangedAsync(string id, string? from, string? to) => HandCommand((s, now) =>
    {
        // A second press while it looks is the same press.
        if (_standing?.Flight == id) return CommandResult.Ok;
        if (Jumpseating) return CommandResult.Jumpseating;
        var result = s.FlyChanged(id, (from, to), now);
        if (result != CommandResult.Ok || _plans is not { Lists: { } lists }) return result;
        BeginStanding(s, lists, now);
        if (_standing is not null || s.StandingDue() is null) return result;
        s.LeaveChanged();
        return CommandResult.ReadRefused;
    });

    public Task<(CommandResult Result, Snapshot Snapshot)> GoOnUnbookedAsync(string id) => Command((s, now) => s.GoOnUnbooked(id, now));
}
