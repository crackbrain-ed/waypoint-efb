using WayPoint.Core.Sim;

namespace WayPoint.Core.Stages;

/// <summary>A running confirmation: how long a condition has held, and when it began.</summary>
public sealed record Confirmation(double Held, DateTimeOffset? Since);

/// <param name="Seen">False for the first point after a gap: the level part may have begun earlier.</param>
public sealed record AltitudePoint(double Time, double Feet, DateTimeOffset At, bool Seen);

/// <summary>Everything the detector remembers, as plain data.</summary>
public sealed record DetectorState
{
    public FlightStage? Stage { get; set; }
    public DateTimeOffset? LastAt { get; set; }
    public DateTimeOffset? GapFrom { get; set; }
    public bool Restarted { get; set; }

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
    public double? LevelAltitude { get; set; }
    public double? Highest { get; set; }
    public double? Lowest { get; set; }
    public Dictionary<string, Confirmation> Confirmations { get; set; } = [];
    public List<AltitudePoint> Trend { get; set; } = [];
    public List<AltitudePoint> Level { get; set; } = [];
    public GroundState? Ground { get; set; }

    /// <summary>Sets the stage without reporting a change; running confirmations start over.</summary>
    public void Correct(FlightStage? stage)
    {
        Stage = stage;
        Confirmations.Clear();
    }

    public DetectorState Copy() => this with
    {
        Confirmations = new(Confirmations), Trend = [.. Trend], Level = [.. Level],
    };
}

/// <summary>Works out the flight stage from the sim alone.</summary>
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

    public DetectorState Save() => _s.Copy();

    /// <summary>A restored detector treats the time until its next sample as a gap.</summary>
    public static StageDetector Restore(DetectorState state, StageRules rules, IReadOnlyList<IStageHintSource>? hints = null)
    {
        var copy = state.Copy();
        copy.Restarted = true;
        return new(rules, copy, hints);
    }

    /// <summary>The flight is known to have flown, so Prepare is never inferred for it.</summary>
    public void MarkAirborne() => _s.AirborneSeen = true;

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
    public IReadOnlyList<StageChange> Process(DateTimeOffset at, SimSample sample, bool paused, bool flewHere = false, bool? pushing = null)
    {
        var changes = new List<StageChange>();
        var gapStarted = _s.LastAt is { } last && ((at - last).TotalSeconds > _rules.GapSeconds || _s.Restarted);
        if (gapStarted && _s.GapFrom is null)
            (_s.GapFrom, _s.GapLatitude, _s.GapLongitude) = (_s.LastAt, _s.Latitude, _s.Longitude);
        var dt = _s.LastAt is { } before && !gapStarted ? Math.Max(0, (at - before).TotalSeconds) : 0;
        _s.LastAt = at;
        _s.Restarted = false;

        var ground = Session.FlightPresence.Grounded(sample);
        var frozen = ground == false && sample.Latitude is not null && sample.AltitudeFt is not null
            && sample.Latitude == _s.Latitude && sample.Longitude == _s.Longitude && sample.AltitudeFt == _s.FrozenAltitude;
        if (paused || (frozen && _s.GapFrom is null)) return changes;

        var gap = _s.GapFrom is { } from;
        if (gap) AcrossGap(at, sample, ground, changes);
        var first = gap || !_s.Continuous;
        _s.Time += dt;

        for (var i = 0; i < sample.EnginesRunning.Length; i++)
            if (sample.EnginesRunning[i] is not null) _s.EnginesRead |= 1 << i;
        var engines = EnginesRunning(sample);
        if (engines == true) (_s.EnginesWereOn, _s.EnginesOffSince) = (true, null);
        else if (engines == false && _s.EnginesWereOn) (_s.EnginesWereOn, _s.EnginesOffSince) = (false, first ? null : at);

        TrackGround(at, ground, dt, first, changes);
        var altitude = TrackAltitude(at, sample, first);

        if (ground == true && _s.Grounded == true) GroundRules(at, sample, engines, flewHere, dt, first, changes);
        else if (ground == false && _s.Grounded == false) AirRules(at, sample, altitude, dt, first, changes);

        if (_s.Stage is null) UseHint(ground, changes);
        _s.Ground = GroundState.Next(_s.Ground, _s.Stage, changes.LastOrDefault(c => c.Stage == _s.Stage)?.At, at, sample, engines, pushing, dt, first, _rules);

        _s.Continuous = true;
        (_s.Latitude, _s.Longitude, _s.FrozenAltitude) = (sample.Latitude ?? _s.Latitude, sample.Longitude ?? _s.Longitude, sample.AltitudeFt);
        return changes;
    }

    private void Enter(FlightStage? stage, DateTimeOffset? at, StageBasis basis, List<StageChange> changes)
    {
        if (_s.Stage == stage) return;
        _s.Stage = stage;
        _s.Confirmations.Clear();
        if (stage is FlightStage.Climb) _s.Highest = null;
        if (stage is FlightStage.Descent or FlightStage.Approach) _s.Lowest = null;
        if (stage is FlightStage.TaxiOut) _s.RanInTaxiOut = false;
        changes.Add(new(stage, at, basis));
    }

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
        (_s.GapFrom, _s.GapLatitude, _s.GapLongitude) = (null, null, null);

        if (length > _rules.LongGapSeconds)
        {
            _s.Grounded = null;
            (_s.LevelAltitude, _s.Highest, _s.Lowest) = (null, null, null);
            Enter(null, null, StageBasis.Inferred, changes);
            return;
        }
        if (grounded is not { } ground || _s.Grounded is not { } was) return;

        if (!was && ground) Enter(FlightStage.TaxiIn, null, StageBasis.Inferred, changes);
        else if (was && !ground) { _s.AirborneSeen = true; Enter(FlightStage.Climb, null, StageBasis.Inferred, changes); }
        else if (was && ground && sample.Latitude is { } lat && sample.Longitude is { } lon && fromLat is { } lat0
                 && fromLon is { } lon0 && Geo.DistanceNm(lat0, lon0, lat, lon) > _rules.FlewIfMovedNm)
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
        var pressure = sample.PressureAltitudeFt is not null;
        if ((sample.PressureAltitudeFt ?? sample.AltitudeFt) is not { } feet) return null;
        if (_s.PressureSource is { } source && source != pressure)
        {
            _s.Trend.Clear();
            _s.Level.Clear();
            (_s.LevelAltitude, _s.Highest, _s.Lowest) = (null, null, null);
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

    private void GroundRules(DateTimeOffset at, SimSample sample, bool? engines, bool flewHere, double dt, bool first, List<StageChange> changes)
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
                    break;
                }
                var stands = Confirmed("stand", flewHere ? parked : false, _rules.OnStandConfirm, at, dt, first, out _);
                var taxis = Confirmed("taxi", !flewHere ? false : speed is { } moving ? moving >= _rules.TaxiMinKt : null, _rules.TaxiOutConfirm, at, dt, first, out _);
                if (stands || taxis) Enter(FlightStage.TaxiIn, null, StageBasis.Inferred, changes);
                // Since when it has stood is known only where the engines were seen going off.
                if (stands) Enter(FlightStage.OnStand, _s.EnginesOffSince, StageBasis.Inferred, changes);
                break;
            case FlightStage.Prepare:
                if (Confirmed("taxi", speed is { } s ? s >= _rules.TaxiMinKt : null, _rules.TaxiOutConfirm, at, dt, first, out var moved))
                {
                    Enter(FlightStage.TaxiOut, moved, StageBasis.Observed, changes);
                    _s.RanInTaxiOut = engines == true;
                }
                break;
            case FlightStage.TaxiOut:
                _s.RanInTaxiOut |= engines == true;
                if (Confirmed("returned", _s.RanInTaxiOut ? parked : false, _rules.ReturnedConfirm, at, dt, first, out var back))
                    Enter(FlightStage.Prepare, back, StageBasis.Observed, changes);
                break;
            case FlightStage.TaxiIn:
                if (Confirmed("stand", parked, _rules.OnStandConfirm, at, dt, first, out var parkedSince))
                    Enter(FlightStage.OnStand, _s.EnginesOffSince ?? parkedSince, StageBasis.Observed, changes);
                break;
        }
    }

    private void AirRules(DateTimeOffset at, SimSample sample, double? altitude, double dt, bool first, List<StageChange> changes)
    {
        if (altitude is not { } feet) return;
        var trend = Trend();
        var climbing = trend > _rules.StillTrendFpm;
        var descending = trend < -_rules.StillTrendFpm;
        var level = _s.Level[^1].Time - _s.Level[0].Time >= _rules.LevelSeconds;
        var levelSince = _s.Level[0].Seen ? _s.Level[0].At : (DateTimeOffset?)null;

        _s.Highest = Math.Max(_s.Highest ?? feet, feet);
        _s.Lowest = Math.Min(_s.Lowest ?? feet, feet);

        switch (_s.Stage)
        {
            case null:
                if (trend >= _rules.InferTrendFpm) Enter(FlightStage.Climb, null, StageBasis.Inferred, changes);
                else if (trend <= -_rules.InferTrendFpm) Enter(FlightStage.Descent, null, StageBasis.Inferred, changes);
                else if (level && sample.HeightAboveGroundFt >= _rules.InferCruiseHeightFt)
                {
                    _s.LevelAltitude = feet;
                    Enter(FlightStage.Cruise, null, StageBasis.Inferred, changes);
                }
                break;
            case FlightStage.Climb:
                if (_s.Highest - feet >= _rules.DescentDropFt && descending)
                    Enter(FlightStage.Descent, at, StageBasis.Observed, changes);
                else if (level)
                {
                    _s.LevelAltitude = feet;
                    Enter(FlightStage.Cruise, levelSince, StageBasis.Observed, changes);
                }
                break;
            case FlightStage.Cruise:
                if (level) _s.LevelAltitude = feet;
                _s.LevelAltitude ??= feet;
                if (feet - _s.LevelAltitude > _rules.CruiseToClimbFt && climbing)
                    Enter(FlightStage.Climb, at, StageBasis.Observed, changes);
                else if (_s.LevelAltitude - feet >= _rules.DescentDropFt && descending)
                    Enter(FlightStage.Descent, at, StageBasis.Observed, changes);
                break;
            case FlightStage.Descent:
            case FlightStage.Approach:
                if (feet - _s.Lowest >= _rules.GoAroundGainFt && climbing)
                    Enter(FlightStage.Climb, at, StageBasis.Observed, changes);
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
