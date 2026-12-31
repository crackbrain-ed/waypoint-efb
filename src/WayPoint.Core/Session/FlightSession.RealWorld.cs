using WayPoint.Core.Insights;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>The session's side of the real-world twin: when to ask, what was answered, and what the views say of it.</summary>
public sealed partial class FlightSession
{
    private sealed record TwinKept(string FlightId, TwinRecord Record, DateTimeOffset? OffAt, string? Attribution);

    private static readonly TimeSpan TwinRetryAfter = TimeSpan.FromMinutes(10);

    private TwinKept? _twin;
    /// <summary>The flight whose twin was read from the store, so a snapshot never reads it again.</summary>
    private string? _twinLoadedFor;
    private (string FlightId, string Route, DateOnly Day)? _twinAsking;
    /// <summary>A lookup that failed for a reason that may pass is asked again once this time has come.</summary>
    private DateTimeOffset? _twinRetryAt;
    /// <summary>The source's plugin was not in use: not asked again before this. It is not saved, so the next start asks at once.</summary>
    private DateTimeOffset? _twinNotBefore;
    private string? _fullNudged;

    private static bool Passes(string? why) => why is "rateLimited" or "unreachable" or "settingsUnread" or "storeUnavailable";

    /// <summary>What the store holds of the flight's twin, read once; a closed store is tried again next time.</summary>
    private void EnsureTwin(string id)
    {
        if (_twinLoadedFor == id) return;
        try
        {
            var record = _recorder.Store.LoadTwin(id);
            var row = record is null ? null : AnswerOf(id, record.Source, RealRows.Flight, RealRows.Route);
            _twin = record is null ? null : new(id, record, OffOf(row), row?.Attribution);
            _twinRetryAt = record is { Outcome: "cantTell" } && Passes(record.Why) ? DateTimeOffset.MinValue : null;
            _twinLoadedFor = id;
        }
        catch (StoreException) { }
    }

    /// <summary>A row this source answered: of the kind the one with a key has, or of the free one's.</summary>
    private RealRow? AnswerOf(string id, string source, string keyed, string free) =>
        RealRows.Of(_recorder.Store, id, source, RealRows.Free(source, free)) ?? RealRows.Of(_recorder.Store, id, source, keyed);

    private static DateTimeOffset? OffOf(RealRow? row) => row is { Kind: RealRows.Flight } ? RealRows.Read<RealFlightSummary>(row)?.TakeOff : null;

    /// <summary>
    /// A lookup, once the booking is made (tonight's plan picked) and none was made for this route and day, here or in an
    /// earlier run. Records that it asked.
    /// </summary>
    public TwinTicket? TakeWantedTwin(DateTimeOffset now)
    {
        if (_flight is not { Status: FlightStatus.Open } flight || Plan is not { } plan || plan.StateOf(AskId.MakePlan) != "seen"
            || plan.Picked is not { } picked || (picked.Times.EstOut ?? picked.Times.SchedOut) is not { } off
            || string.IsNullOrWhiteSpace(picked.Origin.Icao) || string.IsNullOrWhiteSpace(picked.Destination.Icao))
            return null;
        EnsureTwin(flight.Id);
        if (_twinLoadedFor != flight.Id) return null;
        var route = picked.Origin.Icao + "-" + picked.Destination.Icao;
        var day = DateOnly.FromDateTime(off.UtcDateTime);
        if (_twinAsking == (flight.Id, route, day) || now < _twinNotBefore) return null;
        var retry = false;
        if (_twin is { } held && held.FlightId == flight.Id && held.Record.Route == route && held.Record.PlannedDay == day)
        {
            if (_twinRetryAt is not { } at || now < at || held.Record.Outcome != "cantTell" || !Passes(held.Record.Why)
                || (held.Record.RetryUsed && held.Record.Why is "rateLimited" or "unreachable"))
                return null;
            retry = true;
        }
        _twinAsking = (flight.Id, route, day);
        _twinRetryAt = null;
        var spent = retry && _twin!.Record.Why is "rateLimited" or "unreachable";
        return new(flight.Id, _generation, new TwinAsk(flight.Id, picked.Origin.Icao, picked.Destination.Icao, off, picked.Callsign,
            picked.Origin.Lat, picked.Origin.Lon, spent));
    }

    /// <summary>The answer of a lookup. One for another flight is dropped; one for an earlier state is read back from the store.</summary>
    public void TwinArrived(TwinTicket ticket, TwinFound found, DateTimeOffset now)
    {
        _twinAsking = null;
        if (found.NotInUse)
        {
            // What was held stays as it was, its one retry too.
            _twinNotBefore = now + TwinRetryAfter;
            if (_twin is { Record: { Outcome: "cantTell" } } held && Passes(held.Record.Why)) _twinRetryAt = _twinNotBefore;
            return;
        }
        if (ticket.FlightId != _flight?.Id) return;
        if (ticket.Generation != _generation || _flight.Status != FlightStatus.Open)
        {
            _log?.Invoke("A real-flight answer for an earlier state of the flight was dropped.");
            // The finder already stored it: the next look reads it instead of asking again.
            _twinLoadedFor = null;
            return;
        }
        _twin = new(ticket.FlightId, found.Record, found.OffAt, found.Attribution);
        _twinLoadedFor = ticket.FlightId;
        _twinRetryAt = found.Record.Outcome == "cantTell" && Passes(found.Record.Why) && !(found.Record.RetryUsed && found.Record.Why is "rateLimited" or "unreachable")
            ? now + TwinRetryAfter : null;
    }

    /// <summary>The flight's id once, when it is on stand with a found twin whose full summary may be due.</summary>
    public string? TakeWantedFull()
    {
        if (_flight is not { Status: FlightStatus.Completed } flight || _fullNudged == flight.Id || EndJudge.NotAsPlanned(flight.State.End) is not null) return null;
        EnsureTwin(flight.Id);
        if (_twinLoadedFor != flight.Id) return null;
        if (_twin is not { Record: { Outcome: "found", FullFetched: false } } || _twin.FlightId != flight.Id) return null;
        _fullNudged = flight.Id;
        return flight.Id;
    }

    /// <summary>A key or a ceiling changed: a lookup that failed for want of one is asked again.</summary>
    public void TwinAgain()
    {
        _twinNotBefore = null;
        if (_twin is { Record: { Outcome: "cantTell", Why: "ceiling" or "badKey" or "noKey" or "noCredits" or "settingsUnread" } })
            (_twin, _twinRetryAt) = (null, null);
    }

    /// <summary>Work on the store for side services; a closed store is an answer, never an exception on the channel.</summary>
    public RealRead<T> UseStore<T>(Func<IFlightStore, T> work, DateTimeOffset now)
    {
        try { return new RealRead<T>.Got(work(_recorder.Store), now); }
        catch (StoreException) { return new RealRead<T>.NoAnswer(RealReason.StoreUnavailable); }
    }

    /// <summary>Answers were cleared in the store: the one held here is read again.</summary>
    public void RealCleared()
    {
        if (_twin is { Record: { Outcome: "found" } }) _twinLoadedFor = null;
    }

    /// <summary>The flight file built anew once. Null: not now, a flight is under way. False: it could not be, and is as it was.</summary>
    public bool? RebuildStore()
    {
        if (!NothingRecorded) return null;
        try { return _recorder.Store.RebuildOnce(); }
        catch (StoreException) { return false; }
    }

    /// <summary>The real flight of the planned route. Null also for a flight that did not end as planned: there is nothing to hold it against.</summary>
    private TwinRecord? TwinToCompare(StoredFlight flight) => EndJudge.NotAsPlanned(EndJudge.Told(flight)) is null ? _recorder.Store.LoadTwin(flight.Id) : null;

    private TwinView? TwinOf(string flightId)
    {
        EnsureTwin(flightId);
        if (_twin is not { } t || t.FlightId != flightId) return null;
        var r = t.Record;
        return new(r.Source, r.Outcome, r.Why, r.Number, r.Type, r.Day, r.PlannedDay, t.OffAt, r.Outcome == "route" && r.Day is not null, t.Attribution);
    }

    /// <summary>The flown facts a comparison is made against, from the stored rows.</summary>
    public (CommandResult Result, FlownFacts? Facts) CompareFacts(string id)
    {
        try
        {
            var store = _recorder.Store;
            if (store.Load(id) is not { } flight) return (CommandResult.NoFlight, null);
            if (!EndJudge.InLogbook(flight)) return (CommandResult.NotCompleted, null);
            if (EndJudge.NotAsPlanned(EndJudge.Told(flight)) is not null) return (CommandResult.NoFlight, null);
            var rows = store.LoadTrack(id);
            var debrief = FlightDebrief.From(flight, rows);
            var f = debrief.Figures;
            var kept = PlanOf(flight, store.LoadPlan(id));
            // The comparison is stored for good, so it waits for the plan.
            if (kept.Unread) return (CommandResult.PlanUnread, null);
            var plan = kept.Plan;
            static double? Minutes(DateTimeOffset? a, DateTimeOffset? b) => a is { } x && b is { } y && y > x ? (y - x).TotalMinutes : null;
            return (CommandResult.Ok, new FlownFacts(Minutes(f.TakeOffAt, f.LandedAt), f.DistanceNm, Minutes(f.TakeOffAt, debrief.TopOfClimbAt),
                Minutes(debrief.TopOfDescentAt, f.LandedAt), plan?.OriginRunway, plan?.DestinationRunway, RunwayOf(MetricsOf(flight, rows, kept))));
        }
        catch (StoreException) { return (CommandResult.StoreUnavailable, null); }
    }

    private static double? RunwayOf(IReadOnlyList<Metric> metrics) => metrics.FirstOrDefault(m => m.Key == MetricKeys.LandingRunway)?.Value;

    /// <summary>The debrief's part on the real flight, from the twin record and the raw rows while they are kept.</summary>
    private RealDebriefView? RealOf(StoredFlight flight, IReadOnlyList<TrackRow> rows, KeptPlan kept, IReadOnlyList<Metric> metrics)
    {
        var (store, id) = (_recorder.Store, flight.Id);
        if (TwinToCompare(flight) is not { } twin || (twin.Outcome == "none" && twin.Comparison is null) || twin.Outcome == "cantTell") return null;
        var plan = kept.Plan;
        var lines = RealComparison.Shown(twin.Comparison?.Lines ?? [], RunwayOf(metrics), plan?.OriginRunway, plan?.DestinationRunway, kept.Unread);
        // Found is by the source with a key; a route, by the free one.
        var found = twin.Outcome == "found";
        var attribution = AnswerOf(id, twin.Source, RealRows.Flight, RealRows.Route)?.Attribution;
        RealFlightSummary? full = RealRows.Read<RealFlightSummary>(store.LoadReal(id, RealRows.Summary));
        RealTrackPoint[]? track = RealRows.Read<RealTrackPoint[]>(AnswerOf(id, twin.Source, RealRows.Track, RealRows.Trace));
        RealSummaryView? summary = full is null ? null : new(full.TakeOff, full.Landed, full.RunwayTakeOff, full.RunwayLanded,
            full.DistanceKm is { } km ? km / 1.852 : null,
            full.FlightTimeSeconds is { } s ? s / 60 : full is { TakeOff: { } a, Landed: { } b } ? (b - a).TotalMinutes : null);
        var offer = twin.Comparison is not null ? new CompareOffer("done", 0)
            : found ? new CompareOffer(store.LoadReal(id, RealRows.Flight) is not null ? "available" : "noTrack", 40)
            : new CompareOffer(store.LoadReal(id, RealRows.Free(twin.Source, RealRows.Live)) is not null ? "available" : "cantTell", 0);
        var profile = track is { Length: > 1 }
            ? new RealProfileView(DistanceProfile.Flown(rows), plan is null ? [] : DistanceProfile.Plan(plan), DistanceProfile.Real(track))
            : null;
        return new(twin.Source, twin.Outcome, twin.Number, twin.Type, twin.Day, summary, offer, lines, profile, attribution);
    }
}
