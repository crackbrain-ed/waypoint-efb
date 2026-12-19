using WayPoint.Core.Insights;
using WayPoint.Core.Pegasus;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Session;

/// <summary>The airline flights: where the pilot was last seen, and the Pegasus log.</summary>
public sealed partial class FlightSession
{
    /// <summary>"Within this distance of the plan's destination" counts as having arrived there.</summary>
    private const double ArrivedNm = InsightsRules.ArrivedNm;

    /// <summary>
    /// Where the newest flight in the logbook ended, if that is known: the flight is completed, has a plan and this source,
    /// and the aircraft was last seen near the plan's destination. Anything else is "not known": an older flight is never used.
    /// </summary>
    private string? LastArrival()
    {
        try
        {
            StoredFlight? flight = null;
            RecentFlight? newest = null;
            foreach (var recent in _recorder.Store.LoadRecent(10))
            {
                (newest, flight) = (recent, _recorder.Store.Load(recent.Id));
                // A booked flight that was never flown ends as incomplete: it says nothing of where the pilot is.
                if (flight is not { Status: FlightStatus.Incomplete, Active: false }
                    || (flight.State.Booking is null && flight.State.Filing?.PressedAt is null && flight.State.VPilot is null)) break;
            }
            if (newest is not { Status: FlightStatus.Completed } || flight is null || flight.Source != _source) return null;
            if (_recorder.Store.LoadPlan(newest.Id) is not { } record || PlanDocument.Parse(record.RawJson) is not PlanParse.Ok { Plan: var plan }) return null;
            if (flight.State.Detector is not { Latitude: { } lat, Longitude: { } lon }
                || plan.Destination is not { Lat: { } dLat, Lon: { } dLon }) return null;
            return Geo.DistanceNm(lat, lon, dLat, dLon) <= ArrivedNm ? plan.Destination.Icao : null;
        }
        catch (StoreException)
        {
            return null;
        }
    }

    /// <summary>The plans completed flights were made on: one of them is not tonight's.</summary>
    private IReadOnlySet<string> FlownPlans()
    {
        var used = new HashSet<string>();
        try
        {
            foreach (var recent in _recorder.Store.LoadRecent(10).Where(f => f.Status == FlightStatus.Completed))
                if (_recorder.Store.LoadPlan(recent.Id) is { } record) used.Add(record.RequestId);
        }
        catch (StoreException) { }
        return used;
    }

    /// <summary>The flight to follow in Pegasus's log, or null while there is nothing to look for.</summary>
    public string? PegasusWatch() =>
        !_rowsUnread && _flight is { Start: { } start } flight && Tools.Airline(start.Scenario) && Plan is not null
        && Flow(start.Scenario).Contains(ToolId.Pegasus)
        && (flight.Status == FlightStatus.Open || (flight.Status == FlightStatus.Completed && flight.Id != _doneId))
            ? flight.Id : null;

    /// <summary>
    /// A read of the log. It is matched on the flight, not the generation: loading the aircraft raises the generation, and a
    /// sign is read only once.
    /// </summary>
    public void PegasusArrived(string flightId, PegasusRead read, DateTimeOffset now)
    {
        // A flight just completed (a Resume) may not have been judged yet: a tracking line of the next one must not clear
        // the report first.
        JudgeOnStand(now);
        if (PegasusWatch() != flightId || Plan is not { } plan || _flight is not { } flight) return;
        Apply(plan.Pegasus(read, Moved(flight), now), now);
    }

    /// <summary>A completed flight not yet Done: the asks of the stand are judged.</summary>
    private void JudgeOnStand(DateTimeOffset now)
    {
        if (_rowsUnread || _flight is not { Status: FlightStatus.Completed } flight || flight.Id == _doneId || Plan is not { } plan) return;
        Apply(plan.OnStand(now), now);
    }
}
