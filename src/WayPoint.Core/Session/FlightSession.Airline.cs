using WayPoint.Core.Insights;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Tracking;

namespace WayPoint.Core.Session;

/// <summary>The airline flights: where the pilot was last seen, and the tracker's log.</summary>
public sealed partial class FlightSession
{
    /// <summary>"Within this distance of the plan's destination" counts as having arrived there.</summary>
    private const double ArrivedNm = InsightsRules.ArrivedNm;

    /// <summary>
    /// Where the newest flight in the logbook ended, if that is known: the flight ended as planned, has a plan and this source,
    /// and the aircraft was last seen near the plan's destination. Anything else, also a flight that was judged to end elsewhere, is "not known": an older flight is never used.
    /// </summary>
    /// <param name="unread">That flight's plan can't be read now, so where it ended may still be told.</param>
    private string? LastArrival(out bool unread)
    {
        unread = false;
        try
        {
            StoredFlight? flight = null;
            RecentFlight? newest = null;
            foreach (var recent in _recorder.Store.LoadRecent(10))
            {
                (newest, flight) = (recent, _recorder.Store.Load(recent.Id));
                // A booked flight that was never flown ends as incomplete: it says nothing of where the pilot is.
                if (flight is not { Status: FlightStatus.Incomplete, Active: false }
                    || (flight.State.Booking is null && flight.State.Filing?.PressedAt is null && flight.State.Client is null)) break;
            }
            if (newest is null || flight is null || flight.Source != _source || !EndJudge.InLogbook(flight) || EndJudge.NotAsPlanned(EndJudge.Told(flight)) is not null) return null;
            var held = PlanOf(flight, _recorder.Store.LoadPlan(newest.Id));
            unread = held.Unread;
            _arrivalReader = ReaderOf(Scenarios.Of(flight.Start));
            if (held.Plan is not { } plan) return null;
            if (flight.State.Detector is not { Latitude: { } lat, Longitude: { } lon }
                || plan.Destination is not { Lat: { } dLat, Lon: { } dLon }) return null;
            return Geo.DistanceNm(lat, lon, dLat, dLon) <= ArrivedNm ? plan.Destination.Icao : null;
        }
        catch (StoreException)
        {
            return null;
        }
    }

    /// <summary>The flight whose Start could not tell where the last one ended, as its plan was not read.</summary>
    private string? _arrivalLateFor;

    /// <summary>Tells the flight that waits in Prepare where the last one ended, once that flight's plan is read.</summary>
    private void LateArrival(DateTimeOffset now)
    {
        if (_arrivalLateFor is not { } id || _keptPlans.RestingFor(_arrivalReader)) return;
        if (_flight is not { Status: FlightStatus.Open, Active: false, Start: { } start } flight || flight.Id != id || flight.State.Booking is not null)
        {
            _arrivalLateFor = null;
            return;
        }
        if (_rowsUnread || Plan is not { } plan) return;
        var arrived = LastArrival(out var unread);
        if (unread) return;
        _arrivalLateFor = null;
        if (arrived is null || arrived == start.From) return;
        flight.State.LastArrival = arrived;
        plan.ArrivedAt(arrived);
        _recorder.Touch();
        Apply(PlanEffects.None, now);
        _recorder.Flush(now);
    }

    /// <summary>The plans completed flights were made on: one of them is not tonight's.</summary>
    /// <param name="booking">The number of the open booking to be flown: the plan of its own flight that ended with no report is left out.</param>
    private IReadOnlySet<string> FlownPlans(string? booking)
    {
        var used = new HashSet<string>();
        try
        {
            foreach (var recent in _recorder.Store.LoadRecent(10).Where(f => f.Status == FlightStatus.Completed))
                if (_recorder.Store.LoadPlan(recent.Id) is { } record && !EndedWithoutReport(recent.Id, record, booking)) used.Add(record.RequestId);
        }
        catch (StoreException) { }
        return used;
    }

    /// <summary>That flight was the booking's, and no report of it can be out. Where its own number is not known, the plan's tag has to name the booking.</summary>
    private bool EndedWithoutReport(string id, PlanRecord record, string? booking)
    {
        if (booking is null) return false;
        try
        {
            // The flight on screen may know more than its file.
            return (_flight?.Id == id ? _flight : _recorder.Store.Load(id)) is { State.Report: { Is: ReportIs.None, MayBeOut: false } } its
                && (its.State.Booking?.Number is { } number ? number == booking : Site.PlanTag is { } tag && PlanOf(its, record).Plan?.StaticId == tag + booking);
        }
        catch (StoreException) { return false; }
    }

    /// <summary>The flight to follow in the tracker's log, or null while there is nothing to look for.</summary>
    public string? TrackerWatch() =>
        !_rowsUnread && _flight is { Start: not null } flight && Plan is not null && Tracker is not null
        && (flight.Status == FlightStatus.Open || (flight.Status == FlightStatus.Completed && flight.Id != _doneId))
            ? flight.Id : null;

    public bool AsksHeld => TrackerWatch() is not null && Plan is { AsksHeld: true };

    /// <summary>
    /// A read of the log. It is matched on the flight, not the generation: loading the aircraft raises the generation, and a
    /// sign is read only once.
    /// </summary>
    public void TrackerArrived(string flightId, TrackerRead read, DateTimeOffset now)
    {
        // A flight just completed (a Resume) may not have been judged yet: a tracking line of the next one must not clear
        // the report first.
        JudgeOnStand(now);
        if (OvertakenBy(flightId) is { } old && TrackerWatch() is null) OvertakenArrived(old, read, now);
        if (TrackerWatch() != flightId || Plan is not { } plan || _flight is not { } flight) return;
        if (flight.State.TrackedBefore && !Moved(flight) && read.Signs.Contains(Plugins.Contracts.TrackerSign.TrackingStarted))
        {
            flight.State.TrackedBefore = false;
            _recorder.Touch();
        }
        MarkTracked(flight, plan, read, now);
        Apply(plan.Tracker(read, Moved(flight), now), now);
        if (flight is not { Status: FlightStatus.Open, Active: false } || !HandlesTracker || !plan.PressesLost(now)) return;
        Apply(plan.PrepareAnew(now), now);
        if (_handling?.FlightId == flightId) _handling.PrepareAnew();
    }

    /// <summary>A completed flight not yet Done: the asks of the stand are judged.</summary>
    private void JudgeOnStand(DateTimeOffset now)
    {
        KeepOnStand();
        if (_rowsUnread || _flight is not { } flight || !OnStand(flight) || Plan is not { } plan) return;
        Apply(plan.OnStand(now), now);
    }
}
