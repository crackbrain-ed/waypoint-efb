using WayPoint.Core.Insights;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Network;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Session;

/// <summary>What the session knows of a flight's end, for <see cref="EndJudge"/> to judge.</summary>
public sealed partial class FlightSession
{
    private ((double Lat, double Lon) Of, IReadOnlyList<(string Code, double Nm)> Near)? _endScan;

    /// <param name="landedOn">See <see cref="LandedOn"/>. Read once: it comes from the whole track.</param>
    private EndFacts EndFactsOf(StoredFlight flight, PlanSummary? plan, string? landedOn)
    {
        var on = Scenarios.Of(flight.Start);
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
            HasReport(on), unplaced || YoursFor(flight.State, plan) is not null,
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

    private static bool HasReport(FlightPlugins on) => on.Booked || on.Tracker is not null;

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
    private void KeepEnd(DateTimeOffset at)
    {
        if (_rowsUnread || Plan?.Picked is null || _flight is not { Status: FlightStatus.Completed or FlightStatus.Open, State.End: { KindBy: not SaidBy.Pilot, FinalBy: not SaidBy.Pilot } end } flight
            || flight.Id == _doneId || ParkedEnd(flight, end.LandedOn) is not { } now || now == end) return;
        if (flight.Status == FlightStatus.Open) Park(flight, now, at);
        else flight.State.End = now;
        _recorder.Touch();
        // What a finished flight is measured by is in the file.
        if (flight.Status == FlightStatus.Completed && end.Kind != now.Kind && _recorder.Flush(at)) Measure(flight, at);
    }

    /// <summary>Parked and judged, and not finished: it is not where it was planned to end.</summary>
    private static bool StaysOpen(StoredFlight flight) => flight.Status == FlightStatus.Open && EndJudge.StaysOpen(flight.State.End);

    /// <summary>The one place that gives a flight a finished status.</summary>
    private static void Finish(StoredFlight flight, FlightStatus status, DateTimeOffset? at, FlightEnd? end)
    {
        (flight.Status, flight.EndedAt, flight.State.End) = (status, at, end);
        // What the pilot is offered on the debrief works again with it.
        CloseEmergency(flight, at ?? flight.State.Detector.LastAt ?? default);
    }

    private void Park(StoredFlight flight, FlightEnd? end, DateTimeOffset at, DateTimeOffset? since = null)
    {
        _recorder.Touch();
        if (EndJudge.StaysOpen(end))
        {
            if (flight.State.End is null) _log?.Invoke("The flight stays open: the flight did not end at its planned airport.");
            StopStarts(at);
            flight.State.End = end;
            return;
        }
        Finish(flight, FlightStatus.Completed, since ?? ParkedAt(flight) ?? at, end);
        SetAtc(flight, AtcAlong.End(flight.Atc, flight.EndedAt!.Value, AtcKeptAt(flight)));
        StopStarts(at);
        LogbookChanged(flight.Id);
        FlightCompleted(flight);
        _loadedSinceEnd = false;
        Network?.Parked(true, at);
        JudgeOnStand(at);
    }

    /// <summary>MSFS closes after the landing, and the aircraft may never be read parked: the flight is judged where it was last seen.</summary>
    private void EndAtClose(DateTimeOffset at)
    {
        if (_flight is not { Status: FlightStatus.Open, State: { End: null, Detector.Grounded: true } } flight || _detector is not { Stage: FlightStage.TaxiIn } detector
            || ParkedEnd(flight, LandedOn(flight)) is not { } end) return;
        var lost = LostSince(at);
        if (_seenParked)
        {
            var parked = new StageChange(FlightStage.OnStand, flight.State.Detector.EnginesOffSince, StageBasis.Observed);
            AddStage(parked, at, flight.State.Segment);
            KeepPlace(flight, FlightStage.TaxiIn, parked);
            detector.Correct(FlightStage.OnStand);
            flight.State.Detector = detector.Save();
        }
        // Whoever was still rolling has a report to look at first.
        else Mark(flight, m => m with { Interrupted = true });
        Park(flight, _seenParked ? end : ParkedEnd(flight, end.LandedOn), at, _seenParked ? null : lost);
        if (_recorder.Flush(at) && flight.Status == FlightStatus.Completed) Measure(flight, at);
    }

    /// <summary>The sim, its flight or wayPoint went while the flight stays open. Until the aircraft is seen on that stand again, what is read is another flight's.</summary>
    private bool _elsewhereNow;
    private const double SameStandNm = 0.1;

    private void LeaveParked(StoredFlight flight, DateTimeOffset since)
    {
        _elsewhereNow = true;
        // A new one: a stand is no gap that somebody may have flown over.
        _detector = new StageDetector(_stageRules, ConfirmedStage(flight));
        _detector.MarkAirborne();
        SetAtc(flight, AtcAlong.End(flight.Atc, since, AtcKeptAt(flight)));
        ContactLost(flight, since);
        _generation++;
        _recorder.Touch();
        _recorder.Flush(since, stamp: false);
    }

    /// <summary>The first readings after that. Another flight begins as after a finished one, and this one goes to the logbook as it was judged.</summary>
    private void ReadAnew(DateTimeOffset at, SimSample sample, bool wasParked)
    {
        var (was, now) = (_flight!.AircraftTitle, sample.AircraftTitle);
        var moves = FlightPresence.EngineRuns(sample) || FlightPresence.Moves(sample);
        // Its name may come after the first readings.
        if (was is not null && now is null && !moves) return;
        if ((was is null || now is null || was == now) && _flight.State.Detector is { Latitude: { } lat, Longitude: { } lon } && Geo.DistanceNm(lat, lon, sample.Latitude!.Value, sample.Longitude!.Value) <= SameStandNm)
            _elsewhereNow = false;
        else if (moves)
        {
            PutAway(at);
            Begin(at, sample, wasParked && sample.OnGround == true ? FlightStage.Prepare : null);
        }
    }

    /// <summary>Kept also when the file refuses it: the recorder holds it and tries again.</summary>
    private void PutAway(DateTimeOffset now)
    {
        var flight = _flight!;
        if (Plan is { } plan) SeeReport(flight, plan, now);
        Finish(flight, FlightStatus.Completed, ParkedAt(flight) ?? now, flight.State.End);
        _recorder.Touch();
        LogbookChanged(flight.Id);
        FlightCompleted(flight);
        if (_recorder.Flush(now))
        {
            Measure(flight, now);
            _recorder.Release();
        }
        LeaveHeldReport(flight);
        LetGo();
        _generation++;
    }

    private static DateTimeOffset? ParkedAt(StoredFlight flight) =>
        flight.Stages.LastOrDefault(s => s.Stage == FlightStage.OnStand) is { } row ? row.At ?? row.NoticedAt : flight.State.Detector.LastAt;

    /// <summary>It moves again: no end holds any more, and where it landed first is kept.</summary>
    private void GoesOn(StoredFlight flight)
    {
        _stoodBefore = null;
        if (_handling?.FlightId == flight.Id) _handling.GoesOn();
        var landing = flight.Stages.FirstOrDefault(s => s.Stage == FlightStage.TaxiIn);
        flight.State.FirstLanding ??= new(flight.State.End?.Airport, landing?.At ?? landing?.NoticedAt);
        (flight.State.End, flight.State.EndAnswer, _endLater) = (null, null, null);
        ReportToCome(flight);
    }

    /// <summary>What the page says of it, in one line. Null: it is not so.</summary>
    private string? StaysOpenLine(StoredFlight flight)
    {
        if (!StaysOpen(flight) || flight.State.End is not { } end) return null;
        var to = Plan?.Picked?.Destination.Icao ?? flight.Start?.To;
        var where = end.Airport is { } at ? $"Parked at {at}, not {to}." : "Parked away from any airport.";
        return $"{where} The flight stays open until you press End this flight under More. wayPoint {(HasReport(On) ? "sends, disconnects" : "disconnects")} and closes nothing.";
    }

    /// <summary>A flight that others were recorded after, or that was never resumed: its last place is in its own rows.</summary>
    private FlightEnd? EndByRows(StoredFlight flight, FlightStatus status, IEnumerable<TrackRow> rows)
    {
        var last = rows.LastOrDefault(r => r.Sample is { Latitude: not null, Longitude: not null });
        var flown = HasFlown(flight) || rows.Any(r => FlightPresence.Grounded(r.Sample) == false);
        var seen = new DetectorState { AirborneSeen = flown, Grounded = last is null ? null : FlightPresence.Grounded(last.Sample), Latitude = last?.Sample.Latitude, Longitude = last?.Sample.Longitude };
        var facts = EndFactsOf(flight with { State = flight.State with { Detector = seen } }, flight.Id == _flight?.Id ? Plan?.Picked : null, null);
        return status == FlightStatus.Completed ? EndJudge.Parked(facts) : EndJudge.Stopped(facts);
    }

    /// <summary>By the last place of its own recording, so that it holds after a restart and with another aircraft loaded. Null: can't be told.</summary>
    private bool? EndedAsPlanned(StoredFlight flight, PlanSummary? plan)
    {
        if (flight is not { Status: FlightStatus.Completed, State.Detector: { Grounded: true, Latitude: { } lat, Longitude: { } lon } }
            || plan is not { Destination: { Lat: { } toLat, Lon: { } toLon } }) return null;
        if (Geo.DistanceNm(lat, lon, toLat, toLon) > PlanFlow.AtOriginNm) return false;
        // After "Send it" the report is the pilot's to send: wayPoint presses only where this is true.
        return flight.State.EndAnswer is null && EndJudge.AsPlanned(EndFactsOf(flight, plan, flight.State.End?.LandedOn)) ? true : null;
    }
}
