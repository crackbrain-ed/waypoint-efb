using WayPoint.Core.Insights;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Session;

/// <summary>
/// The debrief of a completed flight: its rows and stages, and the scores and notes worked out from stored metrics.
/// </summary>
public sealed partial class FlightSession
{
    private const int ApproachPoints = 120;
    private const double ApproachGapSeconds = 10;

    public (CommandResult Result, DebriefView? Debrief) Debrief(string id, DateTimeOffset now)
    {
        try
        {
            var store = _recorder.Store;
            if (store.Load(id) is not { } flight) return (CommandResult.NoFlight, null);
            if (flight.Status != FlightStatus.Completed) return (CommandResult.NotCompleted, null);
            var rows = store.LoadTrack(id);
            var record = store.LoadPlan(id);
            var kept = PlanOf(flight, record);
            var plan = kept.Plan;
            var metrics = MetricsOf(flight, rows, kept);
            var draft = ScoreDraft.Current;
            var muted = FocusGoals.Muted(store.LoadCoaching(), now);

            var all = store.LoadEarlier(id);
            var type = AircraftOf.Type(flight, plan);
            var onType = all.Where(e => AircraftOf.SameType(e, type, flight.AircraftTitle)).ToList();
            var history = History(onType.Take(draft.LookBackFlights - 1).ToList(), draft);

            var gates = FlightScores.Gates(metrics, draft);
            // Under the type the logbook has it, and from the metric: a landing has the same word and score on both.
            var completed = store.LoadCompleted(flight.Source);
            var listed = completed.FirstOrDefault(f => f.Id == id);
            var group = listed is null ? type : AircraftOf.Group(listed, AircraftOf.Codes(completed), type);
            var counts = ScoreContext.Counts(flight.StartedAt, store.LoadSince(FlightStore.Since1016));
            var (landing, flown) = FlightScores.From(metrics, new(onType.Count, Scenarios.Of(flight.Start), plan is not null, group, kept.Unread,
                counts, counts && IsBesideScenery(flight, metrics)), draft);
            var debrief = FlightDebrief.From(flight, rows);
            var times = DebriefPlanOf(plan);
            var figures = debrief.Figures;
            var words = FlightWords.From(metrics, gates, (figures.OffBlocksAt - times?.Times.OffBlocks)?.TotalMinutes,
                (figures.OnBlocksAt - figures.OffBlocksAt)?.TotalMinutes,
                times?.Durations.BlockMin, FlightWords.TrackAtTouchdown(rows, figures.Touchdown?.At), draft);
            var g = metrics.FirstOrDefault(m => m.Key == "landing.g");
            return (CommandResult.Ok, debrief with
            {
                Figures = figures with
                {
                    Touchdown = figures.Touchdown?.Judged(g?.Value, group, g?.Reason),
                },
                Plan = times,
                Words = words,
                Summary = FlightWords.Summary(words, times is not null, store.LoadBriefing(id), rows, id => _programs.Find(id)?.Name),
                Method = draft.Name,
                Metrics = metrics.ToDictionary(m => m.Key, m => new MetricView(m.Value, m.Unit, m.Confidence, m.Reason)),
                Landing = landing,
                Flight = flown,
                Gates = gates,
                Notes = CoachNotes.From(metrics, gates, history, draft, muted),
                Band = new(draft.BandFromFpm, draft.BandToFpm),
                Limits = new(draft.PitchMinDeg, draft.PitchMaxDeg, draft.BankMaxDeg, Touchdown.GoodTo, draft.LevelAsPlannedFt, draft.NeedleShare, draft.SpeedChangeKt,
                    new(draft.AimingNoneFromFt, draft.AimingFullFromFt, draft.AimingFullToFt, draft.AimingNoneToFt, draft.CentrelineFullFt,
                        draft.CentrelineNoneFt, RunwayMatch.AboutAlongFt, RunwayMatch.AboutAcrossFt)),
                Type = new(type, onType.Count + 1),
                First = all.Count == 0 ? FirstOf(flight, rows, plan) : null,
                Approach = ApproachOf(debrief.Figures, rows),
                Real = RealOf(id, rows, kept, metrics),
            });
        }
        catch (StoreException)
        {
            return (CommandResult.StoreUnavailable, null);
        }
    }

    /// <summary>
    /// As the logbook has it once it is read, for the score is one on both: by all landings of the file on that runway end. None is worked
    /// out for it.
    /// </summary>
    private bool IsBesideScenery(StoredFlight flight, IReadOnlyList<Metric> metrics)
    {
        var others = LandingsLike(flight, metrics);
        if (others.Count == 0 || ReadForBook(flight.Id, metrics) is not { } own || Places.EndOf(new(own)) is not { } airport) return false;
        return RunwayMatch.SceneryIsBeside([own.Metric(MetricKeys.LandingCentreline)!.Value,
            .. others.Where(o => FromBook(o.FlightId) is { } other && Places.EndOf(new(other)) == airport).Select(o => o.CentrelineFt)]);
    }

    /// <summary>The other landings on runways of the same name, at whatever airport. None when they can't say that the scenery is beside: most flights end there.</summary>
    private IReadOnlyList<LandingOff> LandingsLike(StoredFlight flight, IReadOnlyList<Metric> metrics)
    {
        double? Of(string key) => metrics.FirstOrDefault(m => m.Key == key)?.Value;
        if (flight.Source != _source || Of(MetricKeys.LandingRunway) is not { } runway || Of(MetricKeys.LandingCentreline) is not { } off || !RunwayMatch.SceneryMayBeBeside([off])) return [];
        var others = _recorder.Store.LoadLandings(_source, runway).Where(l => l.FlightId != flight.Id && !_unreadableFlights.Contains(l.FlightId)
            && MetricMethods.Stands(l.Method.Runway, MetricKeys.LandingRunway) && MetricMethods.Stands(l.Method.Centreline, MetricKeys.LandingCentreline)).ToList();
        return RunwayMatch.SceneryIsBeside([off, .. others.Select(o => o.CentrelineFt).Where(o => RunwayMatch.SceneryMayBeBeside([off, o]))]) ? others : [];
    }

    /// <summary>
    /// Reads up to <paramref name="max"/> of the flights a debrief compares its landing with, as <see cref="FillBook"/> does. Read: at least one
    /// came. More: there are others, or a plan is still being read.
    /// </summary>
    public (bool Read, bool More) FillLandings(string id, int max)
    {
        try
        {
            if (_recorder.Store.Load(id) is not { Status: FlightStatus.Completed } flight) return (false, false);
            var lacked = LandingsLike(flight, Kept(_recorder.Store.LoadMetrics(id)).Metrics).Select(l => l.FlightId).Where(BookLacks).ToList();
            var read = false;
            foreach (var other in lacked.Take(max))
            {
                bool? waits = false;
                if (ReadForBook(other, ref waits) is not { } came) continue;
                InBook(came);
                read = true;
            }
            return (read, lacked.Any(BookLacks));
        }
        // The debrief says so itself.
        catch (StoreException) { return (false, false); }
    }

    /// <summary>Works out and stores a flight's metrics as it completes. Recording goes on whatever happens.</summary>
    private void Measure(StoredFlight flight, DateTimeOffset now)
    {
        try
        {
            // The values are kept once: what was told has to be there before them.
            KeepToldAtLanding(now);
            var rows = _recorder.Store.LoadTrack(flight.Id);
            MetricsOf(flight, rows, PlanOf(flight, _recorder.Store.LoadPlan(flight.Id)));
            if (!_recorder.Failed) _recorder.Store.SaveApproach(flight.Id, ApproachRecordOf(flight, rows));
        }
        catch (Exception e)
        {
            _log?.Invoke($"The flight's metrics could not be worked out: {e.Message}");
        }
    }

    /// <summary>The stored metrics if they are of this method, else worked out again and stored.</summary>
    private IReadOnlyList<Metric> MetricsOf(StoredFlight flight, IReadOnlyList<TrackRow>? rows = null, KeptPlan? kept = null)
    {
        var store = _recorder.Store;
        var (held, current) = Kept(store.LoadMetrics(flight.Id));
        if (current) return held;
        rows ??= store.LoadTrack(flight.Id);
        var plan = kept ?? PlanOf(flight, store.LoadPlan(flight.Id));
        var metrics = FlightMetrics.From(flight, rows, store.LoadEvents(flight.Id), plan.Plan, plan.Unread, Runways, store.LoadBriefing(flight.Id));
        // Not the flight's numbers yet: they are worked out at the look that finds the plan read.
        if (plan.Unread) return metrics;
        // While saving fails the file may not hold the whole flight yet: nothing worked out from it is kept.
        if (_recorder.Failed) return metrics;
        try { store.SaveMetrics(flight.Id, metrics); }
        catch (StoreException e) { _log?.Invoke($"The flight's metrics could not be saved: {e.Message}"); }
        return metrics;
    }

    /// <summary>
    /// The earlier flights as they are kept: a page waits for none to be worked out. While one of them has no value yet, nothing is told
    /// of any, for a run that ends at it would be half a run.
    /// </summary>
    private IReadOnlyList<HistoryEntry> History(IReadOnlyList<EarlierFlight> earlier, ScoreDraft draft)
    {
        var entries = earlier.Select(e => History(e.Id, draft)).ToList();
        return entries.Contains(null) ? entries.Select(_ => new HistoryEntry(null, null, null)).ToList() : entries!;
    }

    /// <summary>Null: what a run goes by is still to be worked out.</summary>
    private HistoryEntry? History(string id, ScoreDraft draft)
    {
        try
        {
            if (_unreadableFlights.Contains(id)) return new(null, null, null);
            // The book may hold what the file does not: a flight whose plan can't be read is worked out for this run alone.
            var held = _book.TryGetValue(id, out var read) && read is { NotWorkedOut: false } ? read.Metrics : [];
            var (metrics, _) = Kept(held.Count > 0 ? held : _recorder.Store.LoadMetrics(id));
            if (new LogbookFlight { Id = id, At = default, FirstSampleAt = default, Metrics = metrics, NotWorkedOut = metrics.Count == 0 }.WaitsFor(MetricKeys.Score)) return null;
            var gates = FlightScores.Gates(metrics, draft);
            double? Of(string key) => metrics.FirstOrDefault(m => m.Key == key)?.Value;
            var rate = Of("landing.rate");
            return new(gates[0].Stable, gates.Any(g => g.Stable is null) ? null : gates.All(g => g.Stable == true),
                rate is { } r ? r >= draft.BandFromFpm && r <= draft.BandToFpm && Touchdown.IsSoftOrGood(Of("landing.g")) != false : null);
        }
        // One old flight that can't be read ends a streak; it doesn't take tonight's debrief with it.
        catch (StoreException)
        {
            return new(null, null, null);
        }
    }

    /// <summary>
    /// The plan kept with a flight. The one held was read already, so its planner isn't asked. Nothing here waits once the sim's
    /// samples come in.
    /// </summary>
    private KeptPlan PlanOf(StoredFlight flight, PlanRecord? record)
    {
        if (record is null) return KeptPlan.None;
        if (_plan is not { Picked: { } picked, Record: { } own } held || held.FlightId != flight.Id || own.RawJson != record.RawJson)
            return _keptPlans.Look(flight.Id, record.RawJson, ReaderOf(Scenarios.Of(flight.Start)));
        _keptPlans.Keep(flight.Id, record.RawJson, picked);
        return KeptPlan.Of(picked);
    }

    private FirstFlightView FirstOf(StoredFlight flight, IReadOnlyList<TrackRow> rows, PlanSummary? plan)
    {
        var (lat, lon) = (flight.State.Detector.Latitude, flight.State.Detector.Longitude);
        // A flight split off at Resume has an empty detector.
        if (lat is null || lon is null)
        {
            var last = rows.LastOrDefault(r => r.Sample is { Latitude: not null, Longitude: not null })?.Sample;
            (lat, lon) = (last?.Latitude, last?.Longitude);
        }
        var there = plan?.Destination is { Lat: { } dLat, Lon: { } dLon } destination && lat is { } y && lon is { } x
            && Geo.DistanceNm(y, x, dLat, dLon) <= ArrivedNm ? destination.Icao : null;
        return new(there, AircraftOf.Registration(flight, plan), _recorder.Store.LoadNetwork(flight.Id).External.Any(Core.Network.NetworkFlow.IsConnection));
    }

    /// <summary>The final approach as recorded, thinned for drawing; the gates' samples are kept.</summary>
    private static ApproachView ApproachOf(FiguresView figures, IReadOnlyList<TrackRow> rows)
    {
        if (figures.Touchdown is not { } touchdown)
            return new([], null, figures.LandedAt is null ? Reasons.NoTouchdown : Reasons.TouchdownUnseen);
        if (FinalApproach.From(rows, touchdown.At) is not { } final || final.Points.Count == 0)
            return new([], touchdown.RateFpm, Reasons.NotRecorded);

        var points = final.Points;
        // The whole flight says whether a handle is driven, not the gates, which a fault may have taken.
        var flaps = FlightMetrics.Undriven(rows, s => s.FlapsIndex);
        var gear = FlightMetrics.Undriven(rows, s => s.GearDown);
        var keep = new SortedSet<int> { 0, points.Count - 1 };
        foreach (var feet in FlightMetrics.Gates)
            if (final.Crossing(feet) is { } crossing) keep.Add(crossing);
        // Room is left for the marks of gaps.
        var every = Math.Max(1, (int)Math.Ceiling(points.Count / (double)(ApproachPoints - 20)));
        for (var i = 0; i < points.Count; i += every) keep.Add(i);

        List<ApproachPoint> drawn = [];
        var previous = 0;
        foreach (var i in keep)
        {
            for (var k = previous + 1; k <= i; k++)
                if ((points[k].Row.At - points[k - 1].Row.At).TotalSeconds > ApproachGapSeconds && drawn.Count < ApproachPoints - 1)
                    drawn.Add(new((points[k].DistanceNm + points[k - 1].DistanceNm) / 2, null, null, null, null, null));
            previous = i;
            var s = points[i].Row.Sample;
            drawn.Add(new(points[i].DistanceNm, points[i].HeightFt, s.IndicatedSpeedKt, -s.VerticalSpeedFpm,
                flaps is null ? s.FlapsIndex : null, gear is null ? s.GearDown : null));
        }
        return new(drawn, touchdown.RateFpm, null) { FlapsReason = flaps, GearReason = gear };
    }
}
