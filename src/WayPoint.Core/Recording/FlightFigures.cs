using WayPoint.Core.Plans;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Recording;

/// <summary>
/// Figures worked out from a flight's recorded rows alone: no clock, no I/O. Rows come in seq order and each
/// stage row after the sample that noticed it. Null means it can't be told.
/// </summary>
public sealed class FlightFigures
{
    private const double GapSeconds = 10;
    private const double JumpBaseNm = 0.5;
    private const double JumpSpeedKt = 1000;
    private const double TrackSeconds = 10;
    private const double TrackMinNm = 0.1;
    internal const double TouchdownSeconds = 2;
    private const int RecentRows = 120;
    private const int MaxPoints = 240;
    private const int MaxGaps = 20;
    private const int MaxGroundChanges = 40;
    private static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(15);

    private readonly bool _readable = true;
    private readonly Queue<TrackRow> _recent = new();
    private readonly Queue<(double Lat, double Lon, DateTimeOffset At)> _path = new();
    private (double Lat, double Lon, DateTimeOffset At)? _from;
    private double? _distance;

    private double? _approachLowest;
    private bool _approaching;

    private bool? _grounded;
    /// <summary>The touchdown values held while airborne, newest last; only one of them is 2 s old or older.</summary>
    private readonly Queue<(DateTimeOffset At, TouchdownValues Values)> _air = new();
    private TouchdownValues? _firstAir;
    private TouchdownValues? _baseline;
    private TouchdownView? _candidate;
    private TouchdownView? _touchdown;

    private bool _airborneStage;
    private FlightStage? _stage;
    private SimStretch? _slew;
    private bool _slewing;
    private RateStretch? _rate;
    private bool _rated;
    private double? _fuelOffBlocks;
    private double? _fuelOnBlocks;

    private bool _began;
    /// <summary>Where the recording began. Null when it began in the air, or can't be read.</summary>
    internal (double Lat, double Lon)? BeganOnGroundAt { get; private set; }

    /// <summary>Over the ground, where the aircraft last left it. Null when that was not seen.</summary>
    internal double? TakeOffKt { get; private set; }

    private TrackRow? _last;
    private TrackRow? _lastConfirmed;

    private readonly List<ProfilePoint> _points = [];
    private readonly List<DateTimeOffset> _groundChanges = [];
    private readonly List<ProfileGap> _gaps = [];
    private ProfilePoint? _newest;
    private TimeSpan _interval = MinInterval;
    /// <summary>The time the track covers, without its gaps.</summary>
    private TimeSpan _covered;
    private double? _groundAltitude;
    private bool _leftGround;
    private bool? _profileGrounded;
    private ProfileView? _profile;

    /// <summary>A light list for the tops. They are worked out when asked for and kept.</summary>
    private readonly List<FlightTops.Row> _heights = [];
    private (DateTimeOffset? Climb, DateTimeOffset? Descent, double? FlownLevelFt)? _tops;
    private (int Count, long? Seq) _topsFor;
    private int _rowsSinceTops;
    private const int TopsAgainAfter = 60;

    public FlightFigures() { }
    private FlightFigures(bool readable) => _readable = readable;

    /// <summary>The recorded track can't be read: every figure is null.</summary>
    public static FlightFigures Unreadable { get; } = new(false);

    public static FlightFigures From(IEnumerable<TrackRow> rows, IEnumerable<StageRow> stages)
    {
        var figures = new FlightFigures();
        var waiting = new Queue<StageRow>(stages.Select(Stored).OrderBy(s => s.NoticedAt));
        foreach (var row in rows.Select(Stored))
        {
            while (waiting.TryPeek(out var stage) && stage.NoticedAt < row.At) figures.Stage(waiting.Dequeue());
            figures.Add(row);
            while (waiting.TryPeek(out var stage) && stage.NoticedAt <= row.At) figures.Stage(waiting.Dequeue());
        }
        while (waiting.TryDequeue(out var rest)) figures.Stage(rest);
        return figures;
    }

    public void Add(TrackRow row)
    {
        if (!_readable) return;
        row = Stored(row);
        _heights.Add(FlightTops.Of(row));
        if (!_began && row.Sample is { Latitude: { } lat, Longitude: { } lon } && FlightPresence.Grounded(row.Sample) is { } ground)
            (_began, BeganOnGroundAt) = (true, ground ? (lat, lon) : null);
        _rowsSinceTops++;
        _recent.Enqueue(row);
        while (_recent.Count > RecentRows) _recent.Dequeue();
        AddToProfile(row);
        if (_last is { Sample.OnGround: true } before && row.Sample is { OnGround: false, Slew: not true, GroundSpeedKt: >= PlanRoute.SlowKt and var speed }
            && (row.At - before.At).TotalSeconds <= GapSeconds) TakeOffKt = speed;
        _last = row;
        LastFuelKg = row.Sample.FuelKg ?? LastFuelKg;
        if (row.Segment == 0) _lastConfirmed = row;

        if (row.Paused)
        {
            _from = null;
            _path.Clear();
            return;
        }
        Measure(row);
        Land(row);
        var slews = row.Sample.Slew == true && _stage is FlightStage.Climb or FlightStage.Cruise or FlightStage.Descent or FlightStage.Approach;
        if (slews) _slew = _slew is null ? new(row.At, row.At) : _slew with { To = row.At, Broken = _slew.Broken || !_slewing };
        _slewing = slews;
        double? rate = row.Sample.SimRate is > 0 and not 1 and var x && _stage is not (null or FlightStage.Prepare or FlightStage.OnStand) ? x : null;
        if (rate is { } now)
            _rate = _rate is not { } was ? new(row.At, row.At, false, now, false)
                : was with { To = row.At, Broken = was.Broken || !_rated, Rate = Math.Max(was.Rate, now), Varied = was.Varied || was.Rate != now };
        _rated = rate is not null;
        if (_approaching) Lowest(row.Sample.HeightAboveGroundFt);
    }

    public void Stage(StageRow row)
    {
        if (!_readable || row.Stage is not { } stage) return;
        row = Stored(row);
        _tops = null;
        _stage = stage;
        _approaching = stage == FlightStage.Approach;
        if (_approaching)
        {
            // The approach began a while before it was noticed.
            _approachLowest = null;
            foreach (var r in _recent.Where(r => !r.Paused && r.At >= (row.At ?? row.NoticedAt))) Lowest(r.Sample.HeightAboveGroundFt);
        }
        if (stage is FlightStage.Climb or FlightStage.Cruise or FlightStage.Descent or FlightStage.Approach) _airborneStage = true;
        if (stage == FlightStage.TaxiOut && !_airborneStage) _fuelOffBlocks = FuelAt(row.At);
        if (stage == FlightStage.OnStand) _fuelOnBlocks = FuelAt(row.At);
        // A landing whose contact wasn't seen has no touchdown: an earlier one is not its own.
        if (stage == FlightStage.TaxiIn)
            _touchdown = row.At is { } landed && _candidate is { } c
                && c.At >= landed && c.At - landed <= TimeSpan.FromSeconds(TouchdownSeconds) ? c : null;
    }

    /// <summary>
    /// Times are taken as the file keeps them, to the millisecond: figures worked out live and from the file are
    /// then the same.
    /// </summary>
    private static DateTimeOffset Stored(DateTimeOffset at) => DateTimeOffset.FromUnixTimeMilliseconds(at.ToUnixTimeMilliseconds());
    private static TrackRow Stored(TrackRow row) => row with { At = Stored(row.At) };
    private static StageRow Stored(StageRow row) =>
        row with { At = row.At is { } at ? Stored(at) : null, NoticedAt = Stored(row.NoticedAt) };

    /// <summary>Resume confirmed every segment: rows seen so far count as segment 0.</summary>
    public void Confirmed()
    {
        if (_readable) _lastConfirmed = _last;
    }

    /// <summary>The times a flight's stage rows give; null means can't tell. They don't need the track.</summary>
    public static (DateTimeOffset? OffBlocks, DateTimeOffset? TakeOff, DateTimeOffset? Landed, DateTimeOffset? OnBlocks) Times(
        IEnumerable<StageRow> stages)
    {
        DateTimeOffset? offBlocks = null, takeOff = null, landed = null, onBlocks = null;
        bool airborne = false, landing = false;
        foreach (var row in stages)
        {
            switch (row.Stage)
            {
                case FlightStage.TaxiOut when !airborne:
                    offBlocks = row.At;
                    break;
                case FlightStage.Climb or FlightStage.Cruise or FlightStage.Descent or FlightStage.Approach when !airborne:
                    airborne = true;
                    if (row is { Stage: FlightStage.Climb, Basis: StageBasis.Observed } && !landing) takeOff = row.At;
                    break;
                case FlightStage.TaxiIn:
                    landing = true;
                    landed = row.At;
                    break;
                case FlightStage.OnStand:
                    onBlocks = row.At;
                    break;
            }
        }
        return (offBlocks, takeOff, landed, onBlocks);
    }

    public FiguresView View(StoredFlight flight)
    {
        if (!_readable) return new(false, null, null, null, null, null, null, null, null, null);
        var (offBlocks, takeOff, landed, onBlocks) = Times(flight.Stages);
        var used = _fuelOffBlocks - _fuelOnBlocks;
        return new(true, offBlocks, takeOff, landed, onBlocks, _distance, Track(), _approachLowest, _touchdown,
            used >= 0 ? used : null) { Slew = _slew, SimRate = _rate };
    }

    /// <param name="stages">The flight's stage rows as they stand.</param>
    public DateTimeOffset? TopOfClimbAt(IReadOnlyList<StageRow> stages) => Tops(stages).Climb;
    public DateTimeOffset? TopOfDescentAt(IReadOnlyList<StageRow> stages) => Tops(stages).Descent;
    public double? FlownLevelFt(IReadOnlyList<StageRow> stages) => Tops(stages).FlownLevelFt;

    private (DateTimeOffset? Climb, DateTimeOffset? Descent, double? FlownLevelFt) Tops(IReadOnlyList<StageRow> stages)
    {
        if (!_readable) return default;
        var key = (stages.Count, stages.Count == 0 ? (long?)null : stages[^1].Seq);
        // A top whose stage was reached may only be told once more has been flown.
        if (_tops is { } held && key == _topsFor
            && !(_rowsSinceTops >= TopsAgainAfter && (held.Climb is null && Reached(FlightStage.Cruise)
                || held.Descent is null && Reached(FlightStage.Descent)))) return held;
        var stored = stages.Select(Stored).ToList();
        var (_, takeOff, landed, _) = Times(stored);
        var tops = FlightTops.Work(_heights, stored, takeOff, landed);
        (_tops, _topsFor, _rowsSinceTops) = (tops, key, 0);
        return tops;

        bool Reached(FlightStage stage) => stages.Any(s => s.Stage == stage);
    }

    public ProfileView Profile() => _profile ??= new(
        _newest is null || (_points.Count > 0 && _points[^1] == _newest) ? _points.ToArray() : [.. _points, _newest],
        _gaps.ToArray());

    /// <summary>The last two minutes of the track.</summary>
    internal IReadOnlyList<TrackRow> Recent => [.. _recent];
    /// <summary>Over the ground, from true north; null while it hardly moves.</summary>
    internal double? TrackDeg => Track();
    public double? LastFuelKg { get; private set; }
    internal double? LastHeightFt => _last?.Sample.HeightAboveGroundFt;

    public LastSeenView? LastSeen => _lastConfirmed is not { } row ? null : new(
        row.At, row.Sample.Latitude, row.Sample.Longitude, row.Sample.AltitudeFt, row.Sample.PressureAltitudeFt,
        row.Sample.HeadingMagneticDeg, row.Sample.GroundSpeedKt);

    /// <summary>A step that is too long in time, or too far for its time, is a gap or a jump and adds no distance.</summary>
    public static bool IsBreak(double seconds, double legNm) => seconds > GapSeconds || legNm > JumpBaseNm + JumpSpeedKt * Math.Max(0, seconds) / 3600;

    private void Measure(TrackRow row)
    {
        if (row.Sample is not { Latitude: { } lat, Longitude: { } lon }) return;
        if (_from is { } from)
        {
            var seconds = (row.At - from.At).TotalSeconds;
            var leg = Geo.DistanceNm(from.Lat, from.Lon, lat, lon);
            if (IsBreak(seconds, leg)) _path.Clear();
            else _distance = (_distance ?? 0) + leg;
        }
        _from = (lat, lon, row.At);
        _path.Enqueue((lat, lon, row.At));
        // Keeps the newest position that is old enough, and everything after it.
        while (_path.Count > 1 && (row.At - _path.ElementAt(1).At).TotalSeconds >= TrackSeconds) _path.Dequeue();
    }

    private double? Track()
    {
        if (_from is not { } to || !_path.TryPeek(out var from) || (to.At - from.At).TotalSeconds < TrackSeconds) return null;
        if (Geo.DistanceNm(from.Lat, from.Lon, to.Lat, to.Lon) < TrackMinNm) return null;
        const double rad = Math.PI / 180;
        var dLon = (to.Lon - from.Lon) * rad;
        var y = Math.Sin(dLon) * Math.Cos(to.Lat * rad);
        var x = Math.Cos(from.Lat * rad) * Math.Sin(to.Lat * rad) - Math.Sin(from.Lat * rad) * Math.Cos(to.Lat * rad) * Math.Cos(dLon);
        return (Math.Atan2(y, x) / rad + 360) % 360;
    }

    private sealed record TouchdownValues(double Fps, double Pitch, double Bank);

    private static TouchdownValues? Read(SimSample s) =>
        s is { TouchdownVelocityFps: { } fps, TouchdownPitchDeg: { } pitch, TouchdownBankDeg: { } bank } ? new(fps, pitch, bank) : null;

    /// <summary>
    /// The sim holds the last landing's values until the next one, so a set is this contact's only if it differs
    /// from the one held in the air before it. Each contact starts again: the last one wins.
    /// </summary>
    private void Land(TrackRow row)
    {
        var window = TimeSpan.FromSeconds(TouchdownSeconds);
        var s = row.Sample;
        var values = Read(s);
        if (s.OnGround is { } ground)
        {
            if (ground && _grounded == false)
            {
                _baseline = _air.Where(a => row.At - a.At >= window).Select(a => a.Values).LastOrDefault() ?? _firstAir;
                _candidate = new(row.At, null, null, null, s.FuelKg, s.WindFromDeg, s.WindSpeedKt);
            }
            _grounded = ground;
            if (!ground && values is not null)
            {
                _firstAir ??= values;
                _air.Enqueue((row.At, values));
                while (_air.Count > 1 && row.At - _air.ElementAt(1).At >= window) _air.Dequeue();
            }
        }
        if (_candidate is { } c && _baseline is not null && values is not null && values != _baseline && row.At - c.At <= window)
            _candidate = c with { RateFpm = Math.Abs(values.Fps) * 60, PitchDeg = values.Pitch, BankDeg = values.Bank };
        if (_candidate is { } held && s.PeakG is { } g && row.At - held.At <= window)
            _candidate = held with { PeakG = Math.Max(held.PeakG ?? g, g) };
    }

    private void Lowest(double? height)
    {
        if (height is { } h) _approachLowest = Math.Min(_approachLowest ?? h, h);
    }

    private double? FuelAt(DateTimeOffset? at)
    {
        if (at is not { } time) return null;
        var row = _recent.LastOrDefault(r => r.At <= time);
        return row is not null && time - row.At <= TimeSpan.FromSeconds(TouchdownSeconds) ? row.Sample.FuelKg : null;
    }

    private void AddToProfile(TrackRow row)
    {
        var s = row.Sample;
        if (s.OnGround == true && !_leftGround) _groundAltitude = s.AltitudeFt ?? _groundAltitude;
        if (s.OnGround == false) _leftGround = true;
        double? height = s.OnGround == true ? 0 : s.AltitudeFt is { } a ? Math.Max(0, a - (_groundAltitude ?? 0)) : null;
        var point = new ProfilePoint(row.At, height, s.AltitudeFt, s.PressureAltitudeFt, s.OnGround);
        var changed = s.OnGround is { } ground && _profileGrounded is { } was && ground != was;
        _profileGrounded = s.OnGround ?? _profileGrounded;
        _profile = null;

        var step = _newest is null ? TimeSpan.Zero : row.At - _newest.At;
        if (step > TimeSpan.Zero && step.TotalSeconds <= GapSeconds) _covered += step;
        if (_newest is { } previous && step.TotalSeconds > GapSeconds)
        {
            Commit(previous);
            Commit(point);
            _gaps.Add(new(previous.At, row.At));
            if (_gaps.Count > MaxGaps) _gaps.Remove(_gaps.MinBy(g => g.To - g.From)!);
        }
        else if (changed || _points.Count == 0 || row.At - _points[^1].At >= _interval) Commit(point);
        if (changed)
        {
            _groundChanges.Add(row.At);
            if (_groundChanges.Count > MaxGroundChanges) _groundChanges.RemoveAt(0);
        }
        _newest = point;
        // One place is left for the newest sample.
        while (_points.Count > MaxPoints - 1) Thin();
    }

    private void Commit(ProfilePoint point)
    {
        if (_points.Count == 0 || _points[^1] != point) _points.Add(point);
    }

    /// <summary>
    /// Drops every second ordinary point and sets the interval from the time covered. Gaps and ground changes force
    /// points of their own, so how often this runs says nothing about how long the flight is.
    /// </summary>
    private void Thin()
    {
        var fixedAt = _groundChanges.ToHashSet();
        foreach (var gap in _gaps) { fixedAt.Add(gap.From); fixedAt.Add(gap.To); }
        var ordinary = 0;
        var first = _points[0];
        _points.RemoveAll(p => p != first && !fixedAt.Contains(p.At) && ordinary++ % 2 == 0);
        var spread = _covered / (MaxPoints * 2 / 3);
        _interval = spread > MinInterval ? spread : MinInterval;
    }
}
