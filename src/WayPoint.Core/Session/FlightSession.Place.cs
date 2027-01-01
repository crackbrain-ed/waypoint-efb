using WayPoint.Core.Airports;
using WayPoint.Core.Insights;
using WayPoint.Core.Places;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Session;

/// <summary>Where on an airport the aircraft is. A stand's name goes into no filing, remark, report, message or log.</summary>
public sealed partial class FlightSession
{
    /// <summary>The sim gives them again: in memory only.</summary>
    private IReadOnlyList<AirportMap> _maps = [];
    /// <summary>At the last sample; null when it was not read.</summary>
    private Place? _placeNow;
    private PlaceHold _placeHeld = PlaceHold.Empty;
    /// <summary>The runway of the take-off ahead.</summary>
    private PlaceHold _runwayAhead = PlaceHold.Empty;
    /// <summary>The take-off roll the aircraft is in: when it began and on which runway, as far as both are known.</summary>
    private (DateTimeOffset? Began, Place? Runway)? _roll;
    /// <summary>The highest since it was last read slow; null while that was not seen.</summary>
    private double? _topKt;
    /// <summary>The last reading on the ground before the take-off, and the runway it is rolling on then: the sim's, else by the app's own list.</summary>
    private (double Lat, double Lon)? _rolledFrom;
    private (string Name, string? Airport)? _rolledOn;

    /// <summary>From either end of a runway the aircraft is on, it is no farther.</summary>
    private const double NearNm = 3;
    private static readonly TimeSpan SecondRead = TimeSpan.FromSeconds(2);
    /// <summary>By then the way on the ground after a contact has told all it can.</summary>
    private static readonly TimeSpan LandingTold = TimeSpan.FromSeconds(15);

    private void ForgetPlace() => (_maps, _placeNow, _placeHeld, _runwayAhead, _roll, _topKt, _rolledFrom, _rolledOn) = ([], null, PlaceHold.Empty, PlaceHold.Empty, null, null, null, null);

    private void SeePlace(DateTimeOffset at, SimSample sample, bool usable)
    {
        // Faster than a taxi only a runway is looked for: a stand or a taxiway is then only passed.
        var looks = usable && sample.Slew != true && (sample.OnRunway == true || sample.GroundSpeedKt < _stageRules.RollOutKt);
        _placeNow = looks ? PlaceFinder.Find(_maps, sample) : null;
        _placeHeld = _placeHeld.Next(at, _placeNow, _maps, sample);
    }

    /// <summary>By the app's own list, for a take-off roll where no place is read. Null where the list has no runway near, or the heading is not read.</summary>
    private bool? AlongRunway(SimSample sample)
    {
        if (_placeNow is not null || _detector?.Stage is not (FlightStage.TaxiOut or FlightStage.TaxiIn) || !(sample.GroundSpeedKt >= _stageRules.TakeOffRollKt)
            || sample is not { OnGround: true, HeadingTrueDeg: { } heading, Latitude: { } lat, Longitude: { } lon }) return null;
        var runways = Runways.Near(lat, lon, NearNm).Select(e => e.TrueHeading).OfType<double>().ToList();
        return runways.Count == 0 ? null : runways.Any(r => Math.Abs(Geo.TurnDeg(r, heading)) <= _stageRules.LinedUpMaxDeg);
    }

    /// <summary>For the drawing and nothing else: no stage, time, ask or report reads it.</summary>
    private void FollowWay(StoredFlight flight, DateTimeOffset at, SimSample sample)
    {
        // Under an open question it stays as it was.
        if (flight.Status != FlightStatus.Open || _pause != 0) return;
        var ground = flight.State.Detector.Ground;
        var from = Plan?.Picked?.Origin.Icao ?? flight.Start?.From;
        _runwayAhead = RunwayAhead.Next(_runwayAhead, at, ground, _maps, from, _placeNow, sample);
        string? runway = null;
        double? left = null;
        if (ground is { Now.Part: GroundPart.TaxiOut, Rejected: null })
        {
            runway = RunwayOf(from is null || Network is not { } network ? [] : network.DepartureRunways(from, at), Plan?.Picked?.OriginRunway)?.Runway;
            left = TaxiWay.Left(_maps, Runways, from, runway, sample, _placeNow);
        }
        flight.State.Way = TaxiWay.Next(flight.State.Way, ground, runway, left);
    }

    /// <summary>Names the place at which the stage of the newest row began. A stage told before its place was read stays without.</summary>
    private void KeepPlace(StoredFlight flight, FlightStage? was, StageChange change)
    {
        var row = flight.Stages[^1];
        var stand = _detector?.Stand?.Stand;
        StagePlace? place = (was, change.Stage, change.Basis) switch
        {
            (FlightStage.Prepare, FlightStage.TaxiOut, _) or (FlightStage.TaxiOut, FlightStage.Prepare, _) or (_, FlightStage.OnStand, _) when stand?.Name is { } name => new(row.Seq, name, stand.Airport),
            (FlightStage.TaxiOut or FlightStage.TaxiIn, FlightStage.Climb, StageBasis.Observed) when _roll is { Runway.Name: { } runway } roll => new(row.Seq, runway, roll.Runway.Airport, roll.Began),
            // After a landing without a roll it was a touch-and-go.
            (FlightStage.TaxiOut or FlightStage.TaxiIn, FlightStage.Climb, StageBasis.Observed) when _rolledOn is { } runway && (was == FlightStage.TaxiOut || _roll is not null) => new(row.Seq, runway.Name, runway.Airport, _roll?.Began),
            _ => null,
        };
        if (place is not null) flight.State.Places = [.. flight.State.Places ?? [], place];
    }

    private static string Named(RunwayEnd end) => $"Runway {end.Name}";

    /// <summary>The last second of the roll counts: what no single runway fits then is not known.</summary>
    private void FollowRunway(SimSample sample)
    {
        if (_detector?.Stage is not (FlightStage.TaxiOut or FlightStage.TaxiIn) || _pause != 0 || sample is not { Slew: not true, OnGround: { } ground, Latitude: { } lat, Longitude: { } lon, GroundSpeedKt: { } speed })
        {
            (_rolledFrom, _rolledOn) = (null, null);
            return;
        }
        // In the air already with the stage not told yet, or the same reading once more.
        if (!ground || (speed >= _stageRules.TakeOffRollKt && _rolledFrom == (lat, lon))) return;
        // At this speed the place shown is a runway or nothing: a map that has the aircraft beside every runway is asked here.
        var place = speed < _stageRules.TakeOffRollKt ? null : PlaceFinder.Find(_maps, sample);
        _rolledOn = speed < _stageRules.TakeOffRollKt ? null
            : place is { Kind: PlaceKind.Runway, Name: { } name } ? (name, place.Airport)
            : place is null or { Kind: PlaceKind.Runway } && _rolledFrom is { } from && RunwayMatch.Rolling(from, (lat, lon), Runways) is { } end ? (Named(end), end.Airport)
            : null;
        _rolledFrom = (lat, lon);
    }

    /// <summary>Names the runway of a landing that was seen, by the same rule as its debrief. True when it was kept just now.</summary>
    private bool KeepLandingRunway(StoredFlight flight, DateTimeOffset at)
    {
        if (flight.Stages is not [.., { Stage: FlightStage.TaxiIn, Basis: StageBasis.Observed } row] || at - row.NoticedAt > LandingTold
            || flight.State.Places?.Any(p => p.Seq == row.Seq) == true || Runways.Count == 0 || _figures?.View(flight).Touchdown is not { } touchdown) return false;
        var rows = _figures.Recent;
        if (RunwayMatch.Of(rows, new(rows, _recorder.UnsavedEvents), touchdown, Runways).Runway is not { End: var end }) return false;
        flight.State.Places = [.. flight.State.Places ?? [], new(row.Seq, Named(end), end.Airport)];
        return true;
    }

    /// <summary>True when a take-off was rejected at this sample.</summary>
    private bool FollowRoll(StoredFlight flight, GroundState? before, DateTimeOffset at, SimSample sample)
    {
        FollowRunway(sample);
        var ground = flight.State.Detector.Ground;
        if (_pause == 0 && sample is { Slew: not true, OnGround: true, GroundSpeedKt: { } speed })
            _topKt = _roll is not null || speed >= _stageRules.TakeOffRollKt ? _topKt is { } top ? Math.Max(top, speed) : null : 0;
        var rejected = ground?.Rejected is { } now && now != before?.Rejected ? now : null;
        if (rejected is not null)
        {
            _rejections = null;
            _recorder.AddEvent(rejected.Ended ?? at, EventKind.TakeOffRejected, flight.State.Segment,
                new RejectedRoll(rejected.Began, _topKt is { } kt ? Math.Round(kt, 1) : null, _roll?.Runway?.Name, _roll?.Runway?.Airport).ToDetail());
        }
        _roll = ground?.Now is { Part: GroundPart.TakeOffRoll } roll ? _roll ?? (roll.Since, _placeNow is { Kind: PlaceKind.Runway } ? _placeNow : null) : null;
        return rejected is not null;
    }

    /// <summary>Facts for the debrief and nothing else: no score, note or goal reads them. What was read under an open question may be another flight's.</summary>
    private static IReadOnlyList<RejectedView>? RejectedOf(IReadOnlyList<EventRow> events, IReadOnlyList<TrackRow> rows) =>
        events.Where(e => e is { Kind: EventKind.TakeOffRejected, Segment: 0 }).Select(e => RejectedRoll.Of(e) is { } roll
            ? new RejectedView(e.At, ReadWhole(roll.Began, e.At, rows) ? roll.TopKt : null, roll.Runway) : new(e.At, null, null)).ToList() is { Count: > 0 } all ? all : null;

    private ((string Flight, int Stages, int Segment) Of, IReadOnlyList<DateTimeOffset>? At)? _rejections;

    /// <summary>From the kept events, as the debrief has them. Read again only with a new stage, an answered question or another rejection.</summary>
    private IReadOnlyList<DateTimeOffset>? RejectionsOf(StoredFlight flight)
    {
        var of = (flight.Id, flight.Stages.Count(s => s.Segment == 0), flight.State.Segment);
        if (_rejections is { } held && held.Of == of) return held.At;
        try
        {
            IReadOnlyList<EventRow> events = [.. _recorder.Store.LoadEvents(flight.Id), .. flight.Id == _flight?.Id ? _recorder.UnsavedEvents : []];
            var at = events.Where(e => e is { Kind: EventKind.TakeOffRejected, Segment: 0 }).Select(e => e.At).Distinct().Order().ToList();
            _rejections = (of, at.Count > 0 ? at : null);
        }
        catch (StoreException)
        {
            return null;
        }
        return _rejections?.At;
    }

    /// <summary>The highest speed is known only of a roll that was read second by second from its beginning.</summary>
    private static bool ReadWhole(DateTimeOffset? began, DateTimeOffset ended, IReadOnlyList<TrackRow> rows)
    {
        var last = began;
        foreach (var row in rows.Where(r => r.At >= began && r.At <= ended))
        {
            if (row.Sample.GroundSpeedKt is null || row.At - last > SecondRead) return false;
            last = row.At;
        }
        return ended - last <= SecondRead;
    }

    /// <summary>Only those of these rows; null when there is none.</summary>
    private static IReadOnlyList<StagePlace>? PlacesOf(StoredFlight flight, IReadOnlyList<StageRow> rows) =>
        flight.State.Places?.Where(p => rows.Any(r => r.Seq == p.Seq)).ToList() is { Count: > 0 } places ? places : null;

    private AirportPlaceView? PlaceView(StoredFlight flight, DateTimeOffset now) =>
        flight.Status == FlightStatus.Open && !_elsewhereNow && StateAt(now) is SimState.Running or SimState.Paused && _placeHeld.Shown is { } place
            ? new(place.Kind, place.Name, place.Airport) : null;

    /// <summary>What was read under an open question may be another flight's.</summary>
    private static IReadOnlyList<KeptPlaceView>? KeptPlaces(StoredFlight flight) =>
        flight.PlacesKept().Where(p => p.Row.Segment == 0).Select(p => new KeptPlaceView(p.Row.Stage!.Value, p.Row.At, p.Place.Name, p.Place.Airport, p.Place.RollBegan)).ToList() is { Count: > 0 } kept ? kept : null;
}
