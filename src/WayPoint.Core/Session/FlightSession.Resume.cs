using WayPoint.Core.Insights;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.Tracking;

namespace WayPoint.Core.Session;

/// <summary>Whether the aircraft in the sim can be the one of the interrupted flight. By its place alone: a reload may bring another title.</summary>
public sealed partial class FlightSession
{
    /// <summary>Null until the current segment has a usable reading.</summary>
    private bool? _fits;
    /// <summary>No reading was judged since the flight was taken up from the file: it may have flown on in that time.</summary>
    private bool _unread;
    /// <summary>The flight that landed at its departure while wayPoint restarted.</summary>
    private string? _cameBack;

    private static bool IsElsewhere(StoredFlight flight, int segment) => flight.State.Elsewhere?.Any(e => e.Segment == segment) == true;

    /// <summary>The flight without what another one recorded under its question.</summary>
    private static StoredFlight Own(StoredFlight flight) => flight.State.Elsewhere is null ? flight : flight with
    {
        Stages = [.. flight.Stages.Where(s => !IsElsewhere(flight, s.Segment))],
        State = flight.State with { Flown = [.. flight.State.Flown.Where(m => !IsElsewhere(flight, m.Segment))] },
    };

    /// <summary>Call while the flight is still open: only then is all the detector read its own.</summary>
    private void KeepOwnLast(StoredFlight flight)
    {
        if (flight.State.Detector is { Latitude: { } lat, Longitude: { } lon, LastAt: { } at } seen) flight.State.OwnLast = new(lat, lon, at, seen.Grounded, _figures?.LastHeightFt);
    }

    /// <summary>The current segment holds readings of this flight. Without a last place nobody can tell: there they count as its own.</summary>
    private static bool HasOwn(SavedState state) => state.SegmentFirstAt is { } first && !(state.OwnLast?.At < first);

    private static void SetApart(StoredFlight flight, DateTimeOffset at, int? segment = null) =>
        flight.State.Elsewhere = [.. flight.State.Elsewhere ?? [], new(segment ?? flight.State.Segment, flight.State.OwnLast?.At ?? flight.InterruptedAt ?? at, null)];

    /// <summary>
    /// A version before 1.0.19 kept no last place, no mark of what MSFS cut off, and took all it read under the question for the flight's.
    /// Each segment is looked at as this version does while it reads. Nothing that is in the file is changed.
    /// </summary>
    private void JudgeOlder(StoredFlight flight)
    {
        var state = flight.State;
        static bool Sims(InterruptionCause? cause) => cause is InterruptionCause.SimClosed or InterruptionCause.FlightReplaced;
        if ((Sims(flight.InterruptionCause) || Sims(state.SegmentCause)) && flight.Stages.Any(s => s.Segment < state.Segment && s.Stage is not (null or FlightStage.Prepare)))
            Mark(flight, m => m with { Interrupted = true });
        foreach (var rows in TrackOf(flight).Where(r => r.Sample is { Latitude: not null, Longitude: not null } && !FlightPresence.AtNullIsland(r.Sample) && !FlightPresence.Loading(r.Sample)).GroupBy(r => r.Segment).OrderBy(g => g.Key))
        {
            var (first, last) = (rows.First(), rows.Last());
            if (state.OwnLast is not null && rows.Select(r => Fits(flight, r.Sample, r.At, elsewhere: false)).FirstOrDefault(fits => fits is not null) == false)
            {
                SetApart(flight, first.At, rows.Key);
                continue;
            }
            BackAtPlace(flight, first.At);
            state.OwnLast = new(last.Sample.Latitude!.Value, last.Sample.Longitude!.Value, last.At, FlightPresence.Grounded(last.Sample), last.Sample.HeightAboveGroundFt);
        }
    }

    /// <summary>
    /// What is read far from the flight goes into a segment that is not its own. The place is asked once per segment, as a load or
    /// jump begins another: a flight begun elsewhere may pass here. Only an aircraft that is waited for is looked at with each reading.
    /// </summary>
    private void JudgePlace(DateTimeOffset at, SimSample sample)
    {
        if (_flight is not { Status: FlightStatus.Interrupted } flight || !_presence.IsUsable(sample)) return;
        var state = flight.State;
        if (state.Stopped && !IsElsewhere(flight, state.Segment)) return;
        if (!_pickingUp && (_fits is null || Waiting)) Judge(flight, at, sample);
        if (_fits == true && !IsElsewhere(flight, state.Segment))
            state.OwnLast = new(sample.Latitude!.Value, sample.Longitude!.Value, at, state.Detector.Grounded ?? FlightPresence.Grounded(sample), sample.HeightAboveGroundFt);
    }

    private void Judge(StoredFlight flight, DateTimeOffset at, SimSample sample)
    {
        var state = flight.State;
        var elsewhere = IsElsewhere(flight, state.Segment);
        if (Fits(flight, sample, at, elsewhere) is not { } fits) return;
        if (fits != _fits) _generation++;
        if (!fits && !elsewhere)
        {
            // What the flight itself recorded stays its own, and a detector that was at work for it must not go on from here.
            if (state.SegmentCause == InterruptionCause.CoreRestart || HasOwn(state)) Replaced(InterruptionCause.FlightReplaced, at, apart: true);
            SetApart(flight, at);
        }
        else if (fits && !Waiting)
        {
            if (elsewhere) Replaced(InterruptionCause.FlightReplaced, at);
            BackAtPlace(flight, at);
        }
        (_fits, _unread) = (fits, false);
        _recorder.Touch();
    }

    private void BackAtPlace(StoredFlight flight, DateTimeOffset at)
    {
        if (flight.State.Elsewhere?.Any(e => e.Until is null) != true) return;
        flight.State.Elsewhere = [.. flight.State.Elsewhere.Select(e => e with { Until = e.Until ?? at })];
        _recorder.Touch();
    }

    /// <summary>A waiting Resume meets its aircraft again: what comes now is no longer the other one's.</summary>
    private void LeaveElsewhere(StoredFlight flight, DateTimeOffset at)
    {
        var state = flight.State;
        if (IsElsewhere(flight, state.Segment))
        {
            if (state.Kept.LastOrDefault() is { ReplacedAt: null } kept && kept.Segment == state.Segment) (kept.ReplacedAt, kept.ReplacedBy) = (state.Detector.LastAt ?? at, InterruptionCause.FlightReplaced);
            (state.Stopped, state.SegmentCause, state.SegmentFirstAt, state.SegmentTitle) = (false, InterruptionCause.FlightReplaced, null, null);
            state.Segment++;
        }
        BackAtPlace(flight, at);
    }

    /// <summary>Null while it can't be told: MSFS says "not on ground" for seconds of an aircraft it puts on its stand.</summary>
    private bool? Fits(StoredFlight flight, SimSample sample, DateTimeOffset at, bool elsewhere)
    {
        var (lat, lon) = (sample.Latitude!.Value, sample.Longitude!.Value);
        var state = flight.State;
        (double Lat, double Lon)? shown = _figures?.LastSeen is { Latitude: { } y, Longitude: { } x } ? (y, x) : null;
        (double Lat, double Lon)? last = state.OwnLast is { } o ? (o.Lat, o.Lon) : shown;
        var stage = Own(flight).Stages.LastOrDefault(s => s.Stage is not null)?.Stage;
        var flew = state.OwnLast?.Grounded is { } was ? !was : stage is FlightStage.Climb or FlightStage.Cruise or FlightStage.Descent or FlightStage.Approach;
        var grounded = FlightPresence.Grounded(sample);
        var placed = grounded is null && !FlightPresence.Moves(sample);
        var rate = SimRateOf(sample);
        if (flew && (grounded == true || placed))
        {
            // On the ground where it left, the sim has most likely set it back, unless only wayPoint's own restart hid the way there.
            if (Within(Departure(flight)) || Within(_figures?.BeganOnGroundAt))
            {
                if (placed) return null;
                var landed = _unread && !elsewhere && state.SegmentCause == InterruptionCause.CoreRestart
                    && !AnotherSim(sample) && sample.FuelKg is not null && _beforeRestart.FuelKg is not null
                    && (stage == FlightStage.Approach || (state.OwnLast is { } left && at - left.At >= WayBack(Geo.DistanceNm(left.Lat, left.Lon, lat, lon) / rate)));
                if (landed) _cameBack = flight.Id;
                return landed;
            }
            if (stage == FlightStage.Approach && Within(Destination(flight))) return true;
        }
        var reach = _rules.JumpBaseNm;
        // Only while wayPoint was away can it have flown on unseen, and not in a sim that was started since.
        if (_unread && !elsewhere && state.OwnLast is { } own && (state.SegmentCause == InterruptionCause.CoreRestart || HasOwn(state))
            && !(state.SimStartedAt is { } began && _simStartedAt is { } its && began != its))
            reach += _rules.JumpSpeedKt * rate * Math.Max(0, (at - own.At).TotalHours);
        // The page gives the last confirmed place to be copied; the flight may have gone on from there under the question.
        if (last is null || Near(last, reach) || Near(shown, _rules.JumpBaseNm)) return true;
        // A place set by hand on the World Map is only roughly the last one. The load or the jump has left the report to the pilot.
        if (flew && stage != FlightStage.Approach && state.OwnLast?.HeightFt >= _stageRules.ApproachHeightFt
            && grounded == false && sample.HeightAboveGroundFt >= _stageRules.ApproachHeightFt && Near(last, _rules.LoadedByHandNm)) return true;
        return flew && placed ? null : false;

        bool Near((double Lat, double Lon)? place, double nm) => place is { } p && Geo.DistanceNm(p.Lat, p.Lon, lat, lon) <= nm;
        bool Within((double Lat, double Lon)? airport) => Near(airport, PlanFlow.AtOriginNm);
    }

    /// <summary>The least time to fly back from there, land and taxi in.</summary>
    private static TimeSpan WayBack(double nm) => TimeSpan.FromMinutes(5) + TimeSpan.FromHours(nm / 500);

    private (double Lat, double Lon)? Departure(StoredFlight flight) => Plan?.Picked?.Origin is { Lat: { } lat, Lon: { } lon } ? (lat, lon)
        : (Plan?.Picked?.Origin.Icao ?? flight.Start?.From) is { Length: > 0 } code ? PlaceOf(code) : null;

    private (double Lat, double Lon)? Destination(StoredFlight flight) => Plan?.Picked?.Destination is { Lat: { } lat, Lon: { } lon } ? (lat, lon)
        : (Plan?.Picked?.Destination.Icao ?? flight.Start?.To) is { Length: > 0 } code ? PlaceOf(code) : null;

    /// <summary>The longest the question waits for a calmer moment, counted from the interruption: a restart begins no new wait.</summary>
    public static readonly TimeSpan QuestionHeld = TimeSpan.FromMinutes(30);
    private (string Flight, DateTimeOffset? Cut, DateTimeOffset Since, bool Asked)? _question;
    /// <summary>False from a load, a jump or a close until the next reading.</summary>
    private bool _readSinceLoad = true;
    private bool _replacedInAir;

    /// <summary>Until when the question waits at the latest, while the pilot is busy; null once it is asked. Asked, it stays.</summary>
    private DateTimeOffset? HeldUntil(StoredFlight flight, DateTimeOffset now)
    {
        if (flight.ResumeRequestedAt is not null) return null;
        if (_question is not { } q || q.Flight != flight.Id || q.Cut != flight.InterruptedAt) q = (flight.Id, flight.InterruptedAt, flight.InterruptedAt is { } cut && cut < now ? cut : now, false);
        var until = q.Since + QuestionHeld;
        _question = q with { Asked = q.Asked || now >= until || !PilotBusy(flight, now) };
        return _question.Value.Asked ? null : until;
    }

    /// <summary>In a critical phase, below 10,000 ft other than level, or not known yet as the next reading is on its way. A sim that stays silent holds nothing back.</summary>
    private bool PilotBusy(StoredFlight flight, DateTimeOffset now)
    {
        if (now - (_lastSampleAt ?? _since) >= TrackerRules.FreezeLimit) return false;
        if (!_connected) return flight.InterruptionCause == InterruptionCause.CoreRestart && _unread && !_simLeft && Known(ProgramList.Sim) != false;
        if (_sample is not { } sample || !_readSinceLoad) return true;
        if (!_presence.IsUsable(sample) || (sample is { OnGround: true, GroundSpeedKt: < 1 } && !FlightPresence.EngineRuns(sample))) return false;
        // Put on the ground at its destination, it is taxiing in.
        if (sample.OnGround == true && _fits == true && _replacedInAir) return true;
        return CriticalPhase.Holds(_detector?.Stage, sample, _departureAltitudeFt, _stageRules)
            || (FlightPresence.InAir(sample) && _detector is not ({ Stage: FlightStage.Cruise } or { LevelsOff: true }) && sample.HeightAboveGroundFt < _stageRules.InferCruiseHeightFt);
    }

    private ElsewhereView? ElsewhereNow(StoredFlight flight)
    {
        if (_fits != false || NoSimFlight || _sample is not { Latitude: { } lat, Longitude: { } lon } sample) return null;
        (double Lat, double Lon)? last = flight.State.OwnLast is { } own ? (own.Lat, own.Lon) : _figures?.LastSeen is { Latitude: { } y, Longitude: { } x } ? (y, x) : null;
        if (last is not { } from) return null;
        string? airport = null;
        if (FlightPresence.Grounded(sample) == true)
        {
            var plan = Plan?.Picked;
            airport = new[] { (Code: plan?.Origin.Icao ?? flight.Start?.From, At: Departure(flight)), (Code: plan?.Destination.Icao ?? flight.Start?.To, At: Destination(flight)) }
                .Concat((Directory?.Near(lat, lon, PlanFlow.AtOriginNm) ?? []).Select(code => (Code: (string?)code, At: PlaceOf(code))))
                .Where(a => a.Code is not null && a.At is not null).Select(a => (a.Code, Nm: Geo.DistanceNm(lat, lon, a.At!.Value.Lat, a.At.Value.Lon)))
                .Where(a => a.Nm <= PlanFlow.AtOriginNm).OrderBy(a => a.Nm).FirstOrDefault().Code;
        }
        return new(airport, (int)Math.Round(Geo.DistanceNm(from.Lat, from.Lon, lat, lon)), flight.State.OwnLast?.Grounded == false);
    }

    /// <summary>The flight's own stretches without contact. The time the aircraft was elsewhere is one of them, from its last own reading on.</summary>
    private static List<GapRow> OwnGaps(StoredFlight flight, int? landed)
    {
        var away = (flight.State.Elsewhere ?? []).Where(e => e.Until is not null && !(e.Segment > landed)).GroupBy(e => e.Since)
            .Select(g => (From: g.Key, To: g.Max(e => e.Until!.Value))).ToList();
        var stages = Own(flight).Stages;
        return
        [
            .. flight.Gaps.Where(g => !(g.Segment > landed) && !IsElsewhere(flight, g.Segment) && !(g.Kind == GapKind.NoContact && away.Any(a => g.From >= a.From && g.From <= a.To)))
                .Select(g => g with { Segment = 0 }),
            .. away.Select(a => new GapRow(GapKind.NoContact, a.From, a.To, Gaps.StageAt(stages, a.From), 0)),
        ];
    }
}
