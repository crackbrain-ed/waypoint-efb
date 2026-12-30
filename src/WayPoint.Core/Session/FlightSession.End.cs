using WayPoint.Core.Insights;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Session;

/// <summary>What the session knows of a flight's end, for <see cref="EndJudge"/> to judge.</summary>
public sealed partial class FlightSession
{
    private ((double Lat, double Lon) Of, IReadOnlyList<(string Code, double Nm)> Near)? _endScan;

    /// <param name="landedOn">See <see cref="LandedOn"/>. Read once: it comes from the whole track.</param>
    private EndFacts EndFactsOf(StoredFlight flight, PlanSummary? plan, string? landedOn)
    {
        var from = plan is null ? Typed(flight.Start?.From) : Planned(plan.Origin);
        var to = plan is null ? Typed(flight.Start?.To) : Planned(plan.Destination);
        var seen = flight.State.Detector;
        var near = seen is { Grounded: true, Latitude: { } lat, Longitude: { } lon } ? Near(lat, lon) : null;
        if (landedOn is not null && near?.Any(a => a.Code == landedOn) != true
            && !(near is not null && Runways.Ends(landedOn).Any(e => Geo.DistanceNm(seen.Latitude!.Value, seen.Longitude!.Value, e.Lat, e.Lon) <= InsightsRules.ArrivedNm)))
            landedOn = null;
        // The tracker's own guard goes by the plan's places alone.
        var unplaced = from is null || to is null || plan is not { Destination: { Lat: not null, Lon: not null } } || (from.Code != to.Code && plan.Origin is not { Lat: not null, Lon: not null });
        return new(HasFlown(flight) || seen.AirborneSeen, seen.Grounded, near, Directory is { Count: > 0 }, landedOn, from, to,
            On.Booked || On.Tracker is not null, unplaced || YoursFor(flight.State, plan) is not null,
            flight is { Start: not null, State.MovedUnseen: false } && _leftBefore != flight.Id);

        EndAirport Planned(Plugins.Contracts.PlanAirport its) => new(its.Icao, its is { Lat: { } y, Lon: { } x } ? (y, x) : PlaceOf(its.Icao));
        EndAirport? Typed(string? code) => string.IsNullOrWhiteSpace(code) ? null : new(code, PlaceOf(code));

        IReadOnlyList<(string Code, double Nm)> Near(double lat, double lon)
        {
            // Asked at every look: the file is gone through once, the plans' airports are few and may be read later.
            if (_endScan is not { } scan || scan.Of != (lat, lon))
                _endScan = scan = ((lat, lon), [.. (Directory?.Near(lat, lon, InsightsRules.ArrivedNm) ?? []).Select(code => (code, Off(PlaceOf(code))))]);
            var known = _airports.Near(lat, lon).Select(code => (Code: code, Nm: Off(_airports.PositionOf(code))));
            return [.. scan.Near.Concat(known).Where(a => a.Code != from?.Code && a.Code != to?.Code).GroupBy(a => a.Code, a => a.Nm).Select(g => (g.Key, g.Min())),
                .. new[] { from, to }.OfType<EndAirport>().DistinctBy(a => a.Code).Select(a => (a.Code, Off(a.Place))).Where(a => a.Item2 <= InsightsRules.ArrivedNm)];

            double Off((double Lat, double Lon)? at) => at is { } p ? Geo.DistanceNm(lat, lon, p.Lat, p.Lon) : double.PositiveInfinity;
        }
    }

    private (double Lat, double Lon)? PlaceOf(string code) =>
        Directory?.Find(code) is { Lat: { } lat, Lon: { } lon } ? (lat, lon) : _airports.PositionOf(code);

    /// <summary>The airport whose runway the last landing was on. Null: it can't be told.</summary>
    private string? LandedOn(StoredFlight flight)
    {
        if (_figures?.View(flight).Touchdown is not { } touchdown || Runways.Count == 0) return null;
        try
        {
            var rows = _recorder.Store.LoadTrack(flight.Id).Concat(_recorder.Unsaved)
                .Select(r => r with { At = DateTimeOffset.FromUnixTimeMilliseconds(r.At.ToUnixTimeMilliseconds()) })
                .Where(r => r.At >= touchdown.At.AddMinutes(-1)).ToList();
            if (FlewOn(rows, touchdown.At)) return null;
            return RunwayMatch.Of(rows, new(rows, [.. _recorder.Store.LoadEvents(flight.Id), .. _recorder.UnsavedEvents]), touchdown, Runways).Runway?.End.Airport;
        }
        catch (Exception e)
        {
            _log?.Invoke($"The runway landed on could not be told: {e.Message}");
            return null;
        }
    }

    /// <summary>It was in the air after this contact, or may have been where nothing was read: another landing came after it.</summary>
    private bool FlewOn(IReadOnlyList<TrackRow> rows, DateTimeOffset contact)
    {
        (double Lat, double Lon)? from = null;
        foreach (var row in rows.Where(r => r.At >= contact))
        {
            if (row.Sample.OnGround == false && (row.At - contact).TotalSeconds > FlightFigures.TouchdownSeconds) return true;
            if (row.Sample is not { Latitude: { } lat, Longitude: { } lon }) continue;
            if (from is { } last && Geo.DistanceNm(last.Lat, last.Lon, lat, lon) > HiddenTaxiNm) return true;
            from = (lat, lon);
        }
        return false;
    }

    /// <summary>Farther than an aircraft taxis while nothing is read.</summary>
    private const double HiddenTaxiNm = 2;

    private FlightEnd? ParkedEnd(StoredFlight flight, string? landedOn) => EndJudge.Parked(EndFactsOf(flight, Plan?.Picked, landedOn));

    /// <summary>A plan or a line of the tracker's log read after the end can change it; what the pilot said stays. A flight without a judged end gets none.</summary>
    private void KeepEnd()
    {
        if (_rowsUnread || Plan?.Picked is null || _flight is not { Status: FlightStatus.Completed, State.End: { KindBy: not SaidBy.Pilot, FinalBy: not SaidBy.Pilot } end } flight
            || flight.Id == _doneId || ParkedEnd(flight, end.LandedOn) is not { } now || now == end) return;
        flight.State.End = now;
        _recorder.Touch();
    }

    /// <summary>By the last place of its own recording, so that it holds after a restart and with another aircraft loaded. Null: can't be told.</summary>
    private bool? EndedAsPlanned(StoredFlight flight, PlanSummary? plan)
    {
        if (flight is not { Status: FlightStatus.Completed, State.Detector: { Grounded: true, Latitude: { } lat, Longitude: { } lon } }
            || plan is not { Destination: { Lat: { } toLat, Lon: { } toLon } }) return null;
        if (Geo.DistanceNm(lat, lon, toLat, toLon) > PlanFlow.AtOriginNm) return false;
        return EndJudge.AsPlanned(EndFactsOf(flight, plan, flight.State.End?.LandedOn)) ? true : null;
    }
}
