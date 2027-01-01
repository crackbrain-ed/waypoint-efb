using System.Text.Json.Serialization;
using WayPoint.Core.Places;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Stages;

/// <summary>A running confirmation: how long a condition has held, and when it began.</summary>
public sealed record Confirmation(double Held, DateTimeOffset? Since);

/// <param name="Seen">False for the first point after a gap: the level part may have begun earlier.</param>
public sealed record AltitudePoint(double Time, double Feet, DateTimeOffset At, bool Seen);

/// <summary>What the plan's route says about the place of the aircraft.</summary>
/// <param name="TopOfDescentNm">Along the route to the plan's top of descent, 0 or less once it is behind; null when the plan has none.</param>
public sealed record RouteAhead(double ToGoNm, bool TopOfDescentAhead, bool TopOfClimbBehind, double? TopOfDescentNm);

/// <summary>Everything the detector remembers, as plain data.</summary>
public sealed record DetectorState
{
    public FlightStage? Stage { get; set; }
    public DateTimeOffset? LastAt { get; set; }
    public DateTimeOffset? GapFrom { get; set; }
    public bool Restarted { get; set; }
    /// <summary>Slew was on in the last reading that was taken in.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Slewed { get; set; }

    /// <summary>Slew lifted it off the ground and was let go there. Until it rests on the ground, or moves off in the air, it falls.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool LetGo { get; set; }

    /// <summary>The first reading after the open gap had slew on, and was where only a flight in the gap can have brought it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool FlewInGap { get; set; }

    /// <summary>At the gate by its place alone, with its engines not yet read off: it may have come in from a flight nobody saw.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool JoinedRunning { get; set; }

    /// <summary>Where the aircraft was when the gap began.</summary>
    public double? GapLatitude { get; set; }
    public double? GapLongitude { get; set; }
    public double Time { get; set; }
    public bool Continuous { get; set; }
    public bool? Grounded { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public double? FrozenAltitude { get; set; }
    public bool AirborneSeen { get; set; }
    public int EnginesRead { get; set; }
    public bool RanInTaxiOut { get; set; }
    public DateTimeOffset? EnginesOffSince { get; set; }
    public bool EnginesWereOn { get; set; }
    public bool? PressureSource { get; set; }
    /// <summary>Pressure altitude less altitude, when both were last read.</summary>
    public double? PressureOffsetFt { get; set; }
    public double? LevelAltitude { get; set; }
    /// <summary>Since the climb began, in cruise since the last level held.</summary>
    public double? Highest { get; set; }
    /// <summary>The last reading on the ground; null when none was seen.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public AltitudePoint? Field { get; set; }
    public double? Lowest { get; set; }

    /// <summary>The middle of the last level held in cruise; <see cref="LevelAltitude"/> follows the aircraft some feet out of it.</summary>
    public double? Held { get; set; }
    /// <summary>The highest level held in cruise, and the one the step climb to it began at.</summary>
    public double? Top { get; set; }
    public double? Below { get; set; }
    /// <summary>Since when it goes down from its level without a word yet whether that is the descent.</summary>
    public DateTimeOffset? Leaving { get; set; }
    public Dictionary<string, Confirmation> Confirmations { get; set; } = [];
    public List<AltitudePoint> Trend { get; set; } = [];
    public List<AltitudePoint> Level { get; set; } = [];
    public GroundState? Ground { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public StandHold? Stand { get; set; }
    /// <summary>When the last take-off was rejected; kept through the stages after it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? RejectedAt { get; set; }

    /// <summary>Sets the stage without reporting a change; running confirmations start over.</summary>
    public void Correct(FlightStage? stage)
    {
        Stage = stage;
        Leaving = null;
        Confirmations.Clear();
    }

    public DetectorState Copy() => this with
    {
        Confirmations = new(Confirmations), Trend = [.. Trend], Level = [.. Level],
    };
}

/// <summary>Works out the flight stage from the sim; the plan's route only helps to tell a level change from the descent.</summary>
public sealed class StageDetector
{
    private readonly StageRules _rules;
    private readonly IReadOnlyList<IStageHintSource> _hints;
    private readonly DetectorState _s;

    public StageDetector(StageRules rules, FlightStage? start = null, IReadOnlyList<IStageHintSource>? hints = null)
        : this(rules, new DetectorState { Stage = start }, hints) { }

    private StageDetector(StageRules rules, DetectorState state, IReadOnlyList<IStageHintSource>? hints) =>
        (_rules, _s, _hints) = (rules, state, hints ?? []);

    public FlightStage? Stage => _s.Stage;
    /// <summary>On its way down from the level it held; far out that may still be a change of level, so the stage stays.</summary>
    public bool Leaving => _s.Leaving is not null;

    /// <summary>Slew is on: the pilot moves the aircraft by hand, and nothing is judged until a reading without it.</summary>
    public bool Held => _s.Slewed;

    /// <summary>The stand it came to rest on, held long enough; null when none was read.</summary>
    public StandHold? Stand => _s.Stand?.For.Held >= _rules.OnStandConfirm ? _s.Stand : null;

    public DetectorState Save() => _s.Copy();

    /// <summary>A restored detector treats the time until its next sample as a gap.</summary>
    public static StageDetector Restore(DetectorState state, StageRules rules, IReadOnlyList<IStageHintSource>? hints = null)
    {
        var copy = state.Copy();
        copy.Restarted = true;
        // Saved by a version that kept only the last cruise level.
        copy.Top ??= copy.LevelAltitude;
        copy.Held ??= copy.LevelAltitude;
        return new(rules, copy, hints);
    }

    /// <summary>The flight is known to have flown, so Prepare is never inferred for it.</summary>
    public void MarkAirborne() => _s.AirborneSeen = true;

    /// <summary>For a new one: where the aircraft was last read, and whether slew was on there.</summary>
    public void LastRead(DetectorState last) => (_s.Latitude, _s.Longitude, _s.Slewed) = (last.Latitude, last.Longitude, last.Slewed);

    /// <inheritdoc cref="DetectorState.Correct"/>
    public void Correct(FlightStage? stage) => _s.Correct(stage);

    /// <summary>True, false, or null when it can't be told. An engine that turns unreadable is never "off".</summary>
    public bool? EnginesRunning(SimSample sample) => EnginesRunning(sample, _s.EnginesRead);

    public static bool? EnginesRunning(SimSample sample, int readBefore)
    {
        var engines = sample.EnginesRunning;
        if (engines.Any(e => e == true)) return true;
        if (engines[0] is null) return null;
        for (var i = 0; i < engines.Length; i++)
            if (engines[i] is null && (readBefore & (1 << i)) != 0) return null;
        return false;
    }

    /// <param name="flewHere">The aircraft is where only a flight can have brought it, so a landing nobody saw may be concluded.</param>
    /// <param name="pushing">Whether the ground handling says that it pushes; null without an answer. It tells no stage.</param>
    /// <param name="ahead">Null when the aircraft can't be placed on a plan's route.</param>
    /// <param name="plannedFt">The first cruise level of the plan; null without one.</param>
    /// <param name="place">Where on the airport it is; null when that was not read. It ends no stage but the one before off blocks.</param>
    /// <param name="along">Whether it heads along a runway of its airport; null where none is known.</param>
    /// <param name="flown">The flight has flown already: no place says that it is before its take-off.</param>
    /// <param name="taxiedOut">The flight was last in its taxi out: with its engines running a stand does not take it back to the gate.</param>
    public IReadOnlyList<StageChange> Process(DateTimeOffset at, SimSample sample, bool paused, bool flewHere = false, bool? pushing = null, RouteAhead? ahead = null, double? plannedFt = null,
        Place? place = null, bool? along = null, bool flown = false, bool taxiedOut = false)
    {
        var changes = new List<StageChange>();
        var gapStarted = _s.LastAt is { } last && ((at - last).TotalSeconds > _rules.GapSeconds || _s.Restarted);
        if (gapStarted && _s.GapFrom is null)
            (_s.GapFrom, _s.GapLatitude, _s.GapLongitude) = (_s.LastAt, _s.Latitude, _s.Longitude);
        var dt = _s.LastAt is { } before && !gapStarted ? Math.Max(0, (at - before).TotalSeconds) : 0;
        _s.LastAt = at;
        _s.Restarted = false;
        if (sample.Slew == true)
        {
            // Only the first reading tells what the gap hid: from there on it is moved by hand. Slewing before the gap, it may have been so all through it.
            if (_s.GapFrom is not null && !_s.Slewed) _s.FlewInGap = MovedFar(_s.GapLatitude ?? _s.Latitude, _s.GapLongitude ?? _s.Longitude, sample);
            Hold(sample);
            return changes;
        }

        var ground = Session.FlightPresence.Grounded(sample);
        var frozen = ground == false && sample.Latitude is not null && sample.AltitudeFt is not null
            && sample.Latitude == _s.Latitude && sample.Longitude == _s.Longitude && sample.AltitudeFt == _s.FrozenAltitude;
        if (paused || (frozen && _s.GapFrom is null)) return changes;

        var gap = _s.GapFrom is { } from;
        if (gap) AcrossGap(at, sample, ground, changes);
        _s.LetGo = !gap && (_s.LetGo || (_s.Slewed && _s.Grounded == true)) && (ground == true || sample.GroundSpeedKt < _rules.TaxiMinKt);
        _s.Slewed = false;
        var first = gap || !_s.Continuous;
        _s.Time += dt;
        if (_s.LetGo)
        {
            // Falling is no take-off, and nor is a bounce.
            if (ground == false) ground = null;
            if (Confirmed("rest", ground == true, _rules.GroundFlipConfirm, at, dt, first, out _)) _s.LetGo = false;
        }

        for (var i = 0; i < sample.EnginesRunning.Length; i++)
            if (sample.EnginesRunning[i] is not null) _s.EnginesRead |= 1 << i;
        var engines = EnginesRunning(sample);
        if (engines == true) (_s.EnginesWereOn, _s.EnginesOffSince) = (true, null);
        else if (engines == false && _s.EnginesWereOn) (_s.EnginesWereOn, _s.EnginesOffSince) = (false, first ? null : at);

        // A stand or a taxiway counts only at the speed of a taxi.
        if (ground != true || (place is { Kind: PlaceKind.Stand or PlaceKind.Taxiway } && !(sample.GroundSpeedKt < _rules.RollOutKt))) place = null;
        _s.Stand = StandHold.Next(_s.Stand, _s.Stage, at, place, sample.GroundSpeedKt, dt, first, _rules);

        TrackGround(at, ground, dt, first, changes);
        var altitude = TrackAltitude(at, sample, first);
        if (ground == true && altitude is { } field) _s.Field = new(_s.Time, field, at, true);

        if (ground == true && _s.Grounded == true) GroundRules(at, sample, engines, flewHere, place, flown, taxiedOut, dt, first, changes);
        else if (ground == false && _s.Grounded == false) AirRules(at, sample, altitude, ahead, plannedFt, dt, first, changes);
        if (_s.Grounded == true) ForgetLevels();

        if (_s.Stage is null) UseHint(ground, changes);
        _s.Ground = GroundState.Next(_s.Ground, _s.Stage, changes.LastOrDefault(c => c.Stage == _s.Stage)?.At, at, sample, engines, pushing, dt, first, _rules, place, along);
        _s.RejectedAt = _s.Ground?.Rejected?.Ended ?? _s.RejectedAt;

        _s.Continuous = true;
        (_s.Latitude, _s.Longitude, _s.FrozenAltitude) = (sample.Latitude ?? _s.Latitude, sample.Longitude ?? _s.Longitude, sample.AltitudeFt);
        return changes;
    }

    /// <summary>Only where it is goes on: what was read before says nothing about the place it is moved to, and what comes next has no known beginning.</summary>
    private void Hold(SimSample sample)
    {
        (_s.Slewed, _s.Continuous) = (true, false);
        // A contact or a lift-off read before slew came on was flown, and keeps its time.
        foreach (var name in _s.Confirmations.Keys.Where(k => k != "flip").ToList()) _s.Confirmations.Remove(name);
        _s.Trend.Clear();
        _s.Level.Clear();
        (_s.LevelAltitude, _s.Highest, _s.Lowest, _s.Leaving) = (null, null, null, null);
        (_s.Latitude, _s.Longitude, _s.FrozenAltitude) = (sample.Latitude ?? _s.Latitude, sample.Longitude ?? _s.Longitude, sample.AltitudeFt);
    }

    private void Enter(FlightStage? stage, DateTimeOffset? at, StageBasis basis, List<StageChange> changes)
    {
        if (_s.Stage == stage) return;
        _s.Stage = stage;
        _s.Leaving = null;
        _s.JoinedRunning = false;
        _s.Confirmations.Clear();
        if (stage is FlightStage.Climb) _s.Highest = null;
        if (stage is FlightStage.Descent or FlightStage.Approach) _s.Lowest = null;
        if (stage is FlightStage.TaxiOut) _s.RanInTaxiOut = false;
        changes.Add(new(stage, at, basis));
    }

    private void ForgetLevels() => (_s.LevelAltitude, _s.Held, _s.Top, _s.Below, _s.Leaving) = (null, null, null, null, null);

    private bool MovedFar(double? fromLat, double? fromLon, SimSample sample) =>
        sample.Latitude is { } lat && sample.Longitude is { } lon && fromLat is { } lat0 && fromLon is { } lon0 && Geo.DistanceNm(lat0, lon0, lat, lon) > _rules.FlewIfMovedNm;

    private void AcrossGap(DateTimeOffset at, SimSample sample, bool? grounded, List<StageChange> changes)
    {
        var length = (at - _s.GapFrom!.Value).TotalSeconds;
        _s.Confirmations.Clear();
        _s.Trend.Clear();
        _s.Level.Clear();
        _s.EnginesOffSince = null;

        // Until the sim says whether it is on the ground there is nothing to compare: the gap stays open.
        if (length <= _rules.LongGapSeconds && grounded is null && _s.Grounded is not null) return;

        var (fromLat, fromLon) = (_s.GapLatitude ?? _s.Latitude, _s.GapLongitude ?? _s.Longitude);
        var flew = _s.FlewInGap || (!_s.Slewed && MovedFar(fromLat, fromLon, sample));
        (_s.GapFrom, _s.GapLatitude, _s.GapLongitude, _s.FlewInGap) = (null, null, null, false);

        if (length > _rules.LongGapSeconds)
        {
            _s.Grounded = null;
            (_s.LevelAltitude, _s.Highest, _s.Lowest, _s.PressureOffsetFt) = (null, null, null, null);
            ForgetLevels();
            Enter(null, null, StageBasis.Inferred, changes);
            return;
        }
        if (grounded is not { } ground || _s.Grounded is not { } was) return;

        if (!was && ground) Enter(FlightStage.TaxiIn, null, StageBasis.Inferred, changes);
        else if (was && !ground) { _s.AirborneSeen = true; Enter(FlightStage.Climb, null, StageBasis.Inferred, changes); }
        else if (was && ground && flew)
        {
            _s.AirborneSeen = true;
            Enter(FlightStage.TaxiIn, null, StageBasis.Inferred, changes);
        }
        _s.Grounded = ground;
    }

    /// <summary>Holds while true, resets when false, waits when unknown.</summary>
    private bool Confirmed(string name, bool? condition, double seconds, DateTimeOffset at, double dt, bool first, out DateTimeOffset? since)
    {
        since = null;
        if (condition is null) return false;
        if (condition == false) { _s.Confirmations.Remove(name); return false; }
        var c = _s.Confirmations.TryGetValue(name, out var held)
            ? held with { Held = held.Held + dt }
            : new Confirmation(0, first ? null : at);
        _s.Confirmations[name] = c;
        since = c.Since;
        return c.Held >= seconds;
    }

    private void TrackGround(DateTimeOffset at, bool? grounded, double dt, bool first, List<StageChange> changes)
    {
        if (grounded is not { } ground) return;
        if (!ground) _s.AirborneSeen |= _s.Grounded == false;
        if (_s.Grounded is null)
        {
            _s.Grounded = ground;
            _s.AirborneSeen |= !ground;
            return;
        }
        if (!Confirmed("flip", ground != _s.Grounded, _rules.GroundFlipConfirm, at, dt, first, out var since)) return;

        _s.Grounded = ground;
        _s.Confirmations.Remove("flip");
        _s.Level.Clear();
        var airStage = _s.Stage is FlightStage.Climb or FlightStage.Cruise or FlightStage.Descent or FlightStage.Approach;
        if (!ground)
        {
            _s.AirborneSeen = true;
            if (!airStage) Enter(FlightStage.Climb, since, StageBasis.Observed, changes);
        }
        else if (airStage || _s.Stage is null)
        {
            Enter(FlightStage.TaxiIn, since, StageBasis.Observed, changes);
        }
    }

    private double? TrackAltitude(DateTimeOffset at, SimSample sample, bool first)
    {
        if (sample.PressureAltitudeFt - sample.AltitudeFt is { } offset) _s.PressureOffsetFt = offset;
        // Without its pressure altitude the aircraft is followed by the other one, however long: the two drift apart by far less than a descent.
        var read = sample.PressureAltitudeFt ?? sample.AltitudeFt + _s.PressureOffsetFt;
        var pressure = read is not null;
        if ((read ?? sample.AltitudeFt) is not { } feet) return null;
        if (_s.PressureSource is { } source && source != pressure)
        {
            _s.Trend.Clear();
            _s.Level.Clear();
            (_s.LevelAltitude, _s.Highest, _s.Lowest) = (null, null, null);
            (_s.Held, _s.Top, _s.Below) = (null, null, null);
        }
        _s.PressureSource = pressure;

        var point = new AltitudePoint(_s.Time, feet, at, !first);
        _s.Trend.Add(point);
        while (_s.Trend.Count > 1 && _s.Time - _s.Trend[1].Time >= _rules.TrendSeconds) _s.Trend.RemoveAt(0);

        _s.Level.Add(point);
        while (_s.Level.Max(p => p.Feet) - _s.Level.Min(p => p.Feet) > _rules.LevelRangeFt) _s.Level.RemoveAt(0);
        // One point beyond the confirmation time is kept, so the start of a long level part is not moved up.
        while (_s.Level.Count > 2 && _s.Time - _s.Level[2].Time >= _rules.LevelSeconds) _s.Level.RemoveAt(1);
        return feet;
    }

    /// <summary>Feet per minute over the trend window, or null until the window is full.</summary>
    private double? Trend()
    {
        if (_s.Trend.Count < 2) return null;
        var span = _s.Trend[^1].Time - _s.Trend[0].Time;
        return span < _rules.TrendSeconds ? null : (_s.Trend[^1].Feet - _s.Trend[0].Feet) / span * 60;
    }

    private void GroundRules(DateTimeOffset at, SimSample sample, bool? engines, bool flewHere, Place? place, bool flown, bool taxiedOut, double dt, bool first, List<StageChange> changes)
    {
        var speed = sample.GroundSpeedKt;
        bool? still = speed is { } v ? v < _rules.ParkedMaxKt : null;
        bool? parked = And(engines is { } e ? !e : null, still);

        switch (_s.Stage)
        {
            case null:
                if (!_s.AirborneSeen)
                {
                    if (Confirmed("prepare", parked, _rules.PrepareConfirm, at, dt, first, out _)) Enter(FlightStage.Prepare, null, StageBasis.Inferred, changes);
                    else if (!flown) JoinAtPlace(at, engines, speed, still, place, taxiedOut, dt, first, changes);
                    break;
                }
                var stands = Confirmed("stand", flewHere ? parked : false, _rules.OnStandConfirm, at, dt, first, out _);
                var taxis = Confirmed("taxi", !flewHere ? false : speed is { } moving ? moving >= _rules.TaxiMinKt : null, _rules.TaxiOutConfirm, at, dt, first, out _);
                // With its engines running, or not read, it may stand there for long.
                var down = Confirmed("down", flewHere, _rules.OnStandConfirm, at, dt, first, out _) && !_s.Confirmations.ContainsKey("stand");
                if (stands || taxis || down) Enter(FlightStage.TaxiIn, null, StageBasis.Inferred, changes);
                // Since when it has stood is known only where the engines were seen going off.
                if (stands) Enter(FlightStage.OnStand, _s.EnginesOffSince, StageBasis.Inferred, changes);
                break;
            case FlightStage.Prepare:
                if (engines == false) _s.JoinedRunning = false;
                // A slow push is seen by its tug, or once it is off the stand it stood on. Overlapping stands are one here.
                bool? away = place is null ? null : sample.PushbackAttached == true || (Stand is not null && place.Kind != PlaceKind.Stand);
                var pushed = Confirmed("away", And(away, !still), _rules.TaxiOutConfirm, at, dt, first, out var pushedSince);
                var rolled = Confirmed("taxi", speed is { } s ? s >= _rules.TaxiMinKt : null, _rules.TaxiOutConfirm, at, dt, first, out var moved);
                if (rolled || pushed)
                {
                    Enter(FlightStage.TaxiOut, !rolled || (pushed && pushedSince < moved) ? pushedSince : moved, StageBasis.Observed, changes);
                    _s.RanInTaxiOut = engines == true;
                }
                break;
            case FlightStage.TaxiOut:
                _s.RanInTaxiOut |= engines == true;
                if (_s.AirborneSeen)
                {
                    // It had landed before, and moved to another stand.
                    if (Confirmed("stand", parked, _rules.OnStandConfirm, at, dt, first, out var again)) Enter(FlightStage.OnStand, _s.EnginesOffSince ?? again, StageBasis.Observed, changes);
                    break;
                }
                if (Confirmed("returned", _s.RanInTaxiOut ? parked : false, _rules.ReturnedConfirm, at, dt, first, out var back))
                    Enter(FlightStage.Prepare, back, StageBasis.Observed, changes);
                break;
            case FlightStage.TaxiIn:
                if (Confirmed("stand", parked, _rules.OnStandConfirm, at, dt, first, out var parkedSince))
                    Enter(FlightStage.OnStand, _s.EnginesOffSince ?? parkedSince, StageBasis.Observed, changes);
                break;
            // Only a flight that stays open is still followed here. A tow with the engines off is no departure.
            case FlightStage.OnStand:
                if (Confirmed("taxi", And(engines, speed is { } rolls ? rolls >= _rules.TaxiMinKt : null), _rules.TaxiOutConfirm, at, dt, first, out var left))
                    Enter(FlightStage.TaxiOut, left, StageBasis.Observed, changes);
                break;
        }
    }

    /// <summary>First seen with its engines running, or not read. Nothing tells a taxi in from a taxi out, and only a taxi in can end a flight: it is a taxi out.</summary>
    private void JoinAtPlace(DateTimeOffset at, bool? engines, double? speed, bool? still, Place? place, bool taxiedOut, double dt, bool first, List<StageChange> changes)
    {
        // Between two places the count waits. Over a stand at the speed of a taxi it taxis.
        bool? onTheWay = place?.Kind switch
        {
            null or PlaceKind.None => null,
            PlaceKind.Taxiway => true,
            PlaceKind.Stand => speed is { } kt ? kt >= _rules.PlaceTaxiMinKt : null,
            _ => false,
        };
        var stands = Confirmed("joinedOnStand", taxiedOut ? false : And(place is null ? null : place.Kind == PlaceKind.Stand, still), _rules.OnStandConfirm, at, dt, first, out _);
        var taxis = Confirmed("joinedInTaxi", And(engines != false, onTheWay), _rules.TaxiOutConfirm, at, dt, first, out _);
        if (stands)
        {
            Enter(FlightStage.Prepare, null, StageBasis.Inferred, changes);
            _s.JoinedRunning = true;
        }
        else if (taxis) Enter(FlightStage.TaxiOut, null, StageBasis.Inferred, changes);
    }

    /// <summary>From this altitude up a level counts as cruise.</summary>
    /// <param name="plannedFt">Null without a plan, or when the aircraft can't be placed on its route.</param>
    private double CruiseFrom(double? plannedFt)
    {
        var highest = _s.Highest!.Value;
        // A climb may pass its planned level and come back to it. Far above that level the plan says nothing about this flight.
        if (_s is { Stage: FlightStage.Climb, Top: null } && plannedFt is { } planned && planned < highest && highest - planned <= _rules.StepClimbFt)
            highest = Math.Max(planned, highest - _rules.CruiseBandFt - _rules.DescentDropFt);
        // A climb far above the last level held says that this level was not the cruise.
        if (_s.Top is not { } top || highest - top > _rules.StepClimbFt) return highest - _rules.CruiseBandFt;
        return Math.Max(Math.Min(_s.Below ?? top, top - _rules.CruiseBandFt), highest - _rules.StepClimbFt);
    }

    /// <summary>Level on the way up, before any cruise: a calm stretch, whether or not it becomes one.</summary>
    public bool LevelsOff => _s is { Stage: FlightStage.Climb, Top: null, Level.Count: > 0 } && _s.Level[^1].Time - _s.Level[0].Time >= _rules.LevelSeconds;

    /// <summary>Whether the first level after the take-off is the cruise, and no level-off on the way up.</summary>
    /// <param name="aboveGroundFt">Null when it is not read: how low the level is, is then not known.</param>
    private bool FirstCruise(double held, double? plannedFt, double? aboveGroundFt)
    {
        if (_s.Field is { } from && held - from.Feet <= _rules.LowLevelFt && aboveGroundFt <= _rules.LowLevelFt) return false;
        if (_s.Level[^1].Time - _s.Level[0].Time >= _rules.LongLevelSeconds) return true;
        if (plannedFt is { } planned) return Math.Abs(held - planned) <= _rules.PlannedLevelFt;
        return _s.Field is { } field && _s.Time - field.Time >= _rules.UnplannedCruiseSeconds && held - field.Feet >= _rules.UnplannedCruiseFt;
    }

    private void Hold(double feet, double held)
    {
        if (_s.Top is { } top && held - top > _rules.LevelRangeFt)
            _s.Below = held - _s.Held <= _rules.StepClimbFt ? _s.Held : null;
        _s.Top = Math.Max(_s.Top ?? held, held);
        (_s.Held, _s.LevelAltitude, _s.Highest, _s.Leaving) = (held, feet, feet, null);
    }

    private void AirRules(DateTimeOffset at, SimSample sample, double? altitude, RouteAhead? ahead, double? plannedFt, double dt, bool first, List<StageChange> changes)
    {
        if (altitude is not { } feet) return;
        var trend = Trend();
        var climbing = trend > _rules.StillTrendFpm;
        var descending = trend < -_rules.StillTrendFpm;
        var level = _s.Level[^1].Time - _s.Level[0].Time >= _rules.LevelSeconds;
        var steady = trend is not null && !climbing && !descending && _s.Trend.TrueForAll(p => Math.Abs(p.Feet - plannedFt ?? double.MaxValue) <= _rules.SteadyLevelFt);
        var levelSince = _s.Level[0].Seen ? _s.Level[0].At : (DateTimeOffset?)null;

        // With another source of the altitude, and no word on how the two differ, the level it left is gone, and nothing tells the way down from the descent.
        var lost = _s.Leaving is not null && _s.Highest is null;
        _s.Highest = Math.Max(_s.Highest ?? feet, feet);
        _s.Lowest = Math.Min(_s.Lowest ?? feet, feet);

        var held = _s.Level.Average(p => p.Feet);
        var cruiseFrom = CruiseFrom(ahead is null ? null : plannedFt);
        // One level is held some feet higher or lower the next time.
        var inBand = held >= cruiseFrom - _rules.LevelRangeFt / 2;
        var far = ahead is null || (ahead.TopOfDescentAhead && ahead.ToGoNm > _rules.FarNmPer1000Ft * feet / 1000);
        // Low, near, past the plan's top of descent or with a height that can't be read, every way down is the descent.
        var mayChangeLevel = far && sample.HeightAboveGroundFt >= _rules.InferCruiseHeightFt;

        bool Descends(double from, double drop)
        {
            if (lost) return true;
            if (from - feet < drop) _s.Leaving = null;
            else if (descending) _s.Leaving ??= at;
            if (_s.Leaving is null) return false;
            if (level) return !(mayChangeLevel && inBand);
            return trend <= _rules.StillTrendFpm && (!mayChangeLevel || feet <= cruiseFrom - drop);
        }

        switch (_s.Stage)
        {
            case null:
                if (trend >= _rules.InferTrendFpm) Enter(FlightStage.Climb, null, StageBasis.Inferred, changes);
                else if (trend <= -_rules.InferTrendFpm) Enter(FlightStage.Descent, null, StageBasis.Inferred, changes);
                else if (level && sample.HeightAboveGroundFt >= _rules.InferCruiseHeightFt)
                {
                    Hold(feet, held);
                    Enter(FlightStage.Cruise, null, StageBasis.Inferred, changes);
                }
                break;
            case FlightStage.Climb:
                if (Descends(_s.Highest.Value, _rules.DescentDropFt))
                    Enter(FlightStage.Descent, _s.Leaving, StageBasis.Observed, changes);
                // Under the band it is a circuit, or a level on the way back up.
                else if ((level || steady) && (_s.Top is null ? FirstCruise(held, plannedFt, sample.HeightAboveGroundFt) : inBand))
                {
                    Hold(feet, held);
                    Enter(FlightStage.Cruise, levelSince, StageBasis.Observed, changes);
                }
                break;
            case FlightStage.Cruise:
                if (level && (_s.Leaving is null || inBand)) Hold(feet, held);
                _s.LevelAltitude ??= feet;
                // The short drop counts from the lower edge of the level, or a dip right after an early cruise would be the descent.
                var underLevel = Math.Min(_s.LevelAltitude.Value, _s.Held - _rules.LevelRangeFt ?? double.MaxValue);
                if (feet - _s.LevelAltitude > _rules.CruiseToClimbFt && climbing && ahead is not { TopOfClimbBehind: true })
                    Enter(FlightStage.Climb, at, StageBasis.Observed, changes);
                // After a large climb that held no level, down is counted from its highest point.
                else if (_s.Highest - _s.LevelAltitude > _rules.CruiseToClimbFt ? Descends(_s.Highest.Value, _rules.DescentDropFt)
                    : ahead?.TopOfDescentNm <= _rules.NearDescentNm ? Descends(underLevel, _rules.NearDescentDropFt)
                    : Descends(_s.LevelAltitude.Value, _rules.DescentDropFt))
                    Enter(FlightStage.Descent, _s.Leaving, StageBasis.Observed, changes);
                break;
            case FlightStage.Descent:
            case FlightStage.Approach:
                if (feet - _s.Lowest >= _rules.GoAroundGainFt && climbing)
                    Enter(FlightStage.Climb, at, StageBasis.Observed, changes);
                else if (_s.Stage == FlightStage.Descent && level && _s.Top is not null && inBand && mayChangeLevel)
                {
                    Hold(feet, held);
                    Enter(FlightStage.Cruise, levelSince, StageBasis.Observed, changes);
                }
                else if (_s.Stage == FlightStage.Descent)
                {
                    bool? low = sample.HeightAboveGroundFt is { } h ? h < _rules.ApproachHeightFt && descending : null;
                    if (Confirmed("approach", low, _rules.ApproachConfirm, at, dt, first, out var since))
                        Enter(FlightStage.Approach, since, StageBasis.Observed, changes);
                }
                break;
        }
    }

    private void UseHint(bool? grounded, List<StageChange> changes)
    {
        foreach (var source in _hints)
        {
            if (source.Current is not { } hint) continue;
            var onGround = hint.Stage is FlightStage.Prepare or FlightStage.TaxiOut or FlightStage.TaxiIn or FlightStage.OnStand;
            if (grounded is { } sim && sim != onGround) continue;
            Enter(hint.Stage, hint.At, StageBasis.Hint, changes);
            return;
        }
    }

    private static bool? And(bool? a, bool? b) => a == false || b == false ? false : a == true && b == true ? true : null;
}
