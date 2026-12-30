using WayPoint.Core.Insights;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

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

    /// <summary>Call before the detector or the segment is replaced.</summary>
    private static void KeepOwnLast(StoredFlight flight)
    {
        if (flight.State.Detector is { Latitude: { } lat, Longitude: { } lon, LastAt: { } at } seen && !IsElsewhere(flight, flight.State.Segment))
            flight.State.OwnLast = new(lat, lon, at, seen.Grounded);
    }

    /// <summary>
    /// What is read far from the flight goes into a segment that is not its own. The place is asked once per segment, as a load or
    /// jump begins another: a flight begun elsewhere may pass here. Only an aircraft that is waited for is looked at with each reading.
    /// </summary>
    private void JudgePlace(DateTimeOffset at, SimSample sample)
    {
        if (_flight is not { Status: FlightStatus.Interrupted } flight || _pickingUp || !_presence.IsUsable(sample)) return;
        var state = flight.State;
        var elsewhere = IsElsewhere(flight, state.Segment);
        if ((!elsewhere && state.Stopped) || (_fits is not null && !Waiting)) return;
        var fits = Fits(flight, sample, at, elsewhere);
        if (fits != _fits) _generation++;
        (_fits, _unread) = (fits, false);
        if (!fits)
        {
            state.OnlyRestartHid = false;
            if (OffBlocks(flight)) Mark(flight, m => m with { Interrupted = true });
            _recorder.Touch();
        }
        if (Waiting) return;
        if (!fits && !elsewhere)
        {
            // A detector that was at work for the flight must not go on from here.
            if (state.SegmentCause == InterruptionCause.CoreRestart
                || (state.Detector is { Latitude: { } lat, Longitude: { } lon, LastAt: { } last } && Jumped((lat, lon, last), sample.Latitude!.Value, sample.Longitude!.Value, at)))
                Replaced(InterruptionCause.FlightReplaced, at);
            state.Elsewhere = [.. state.Elsewhere ?? [], new(state.Segment, state.OwnLast?.At ?? flight.InterruptedAt ?? at, null)];
        }
        else if (fits)
        {
            if (elsewhere) Replaced(InterruptionCause.FlightReplaced, at);
            BackAtPlace(flight, at);
        }
        _fits = fits;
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
            if (state.Kept.LastOrDefault() is { ReplacedAt: null } kept && kept.Segment == state.Segment) (kept.ReplacedAt, kept.ReplacedBy) = (at, InterruptionCause.FlightReplaced);
            (state.Stopped, state.SegmentCause, state.SegmentFirstAt, state.SegmentTitle) = (false, InterruptionCause.FlightReplaced, null, null);
            state.Segment++;
        }
        BackAtPlace(flight, at);
    }

    private bool Fits(StoredFlight flight, SimSample sample, DateTimeOffset at, bool elsewhere)
    {
        var (lat, lon) = (sample.Latitude!.Value, sample.Longitude!.Value);
        var state = flight.State;
        var stage = Own(flight).Stages.LastOrDefault(s => s.Stage is not null)?.Stage;
        var flew = state.OwnLast?.Grounded is { } grounded ? !grounded : stage is FlightStage.Climb or FlightStage.Cruise or FlightStage.Descent or FlightStage.Approach;
        if (flew && FlightPresence.Grounded(sample) == true)
        {
            // On the ground where it left, the sim has most likely set it back. Only an approach that wayPoint's own restart hid can have ended there.
            if (Within(Departure(flight)) || Within(_figures?.BeganOnGroundAt))
            {
                var landed = stage == FlightStage.Approach && _unread && !elsewhere && state.SegmentCause == InterruptionCause.CoreRestart
                    && !AnotherSim(sample) && sample.FuelKg is not null && _beforeRestart.FuelKg is not null;
                if (landed) _cameBack = flight.Id;
                return landed;
            }
            if (stage == FlightStage.Approach && Within(Destination(flight))) return true;
        }
        var reach = _rules.JumpBaseNm;
        // Only while wayPoint was away can it have flown on unseen, and not in a sim that was started since.
        if (_unread && !elsewhere && state.OwnLast is { } own && (state.SegmentCause == InterruptionCause.CoreRestart || state.SegmentFirstAt is not null)
            && !(state.SimStartedAt is { } was && _simStartedAt is { } its && was != its))
            reach += _rules.JumpSpeedKt * SimRateOf(sample) * Math.Max(0, (at - own.At).TotalHours);
        (double Lat, double Lon)? shown = _figures?.LastSeen is { Latitude: { } y, Longitude: { } x } ? (y, x) : null;
        (double Lat, double Lon)? last = state.OwnLast is { } o ? (o.Lat, o.Lon) : shown;
        // The page gives the last confirmed place to be copied; the flight may have gone on from there under the question.
        return last is null || Near(last, reach) || Near(shown, _rules.JumpBaseNm);

        bool Near((double Lat, double Lon)? place, double nm) => place is { } p && Geo.DistanceNm(p.Lat, p.Lon, lat, lon) <= nm;
        bool Within((double Lat, double Lon)? airport) => Near(airport, PlanFlow.AtOriginNm);
    }

    private (double Lat, double Lon)? Departure(StoredFlight flight) => Plan?.Picked?.Origin is { Lat: { } lat, Lon: { } lon } ? (lat, lon)
        : (Plan?.Picked?.Origin.Icao ?? flight.Start?.From) is { Length: > 0 } code ? PlaceOf(code) : null;

    private (double Lat, double Lon)? Destination(StoredFlight flight) => Plan?.Picked?.Destination is { Lat: { } lat, Lon: { } lon } ? (lat, lon)
        : (Plan?.Picked?.Destination.Icao ?? flight.Start?.To) is { Length: > 0 } code ? PlaceOf(code) : null;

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
