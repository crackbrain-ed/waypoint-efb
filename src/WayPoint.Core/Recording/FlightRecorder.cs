namespace WayPoint.Core.Recording;

/// <summary>Buffers one sample a second and saves every 5 s. A failed save keeps everything and is retried 5 s later.</summary>
public sealed class FlightRecorder(IFlightStore store, Action<string>? log = null)
{
    public const int MaxBufferedSamples = 3600;
    private static readonly TimeSpan SaveEvery = TimeSpan.FromSeconds(5);

    private sealed class Pending(StoredFlight flight)
    {
        public StoredFlight Flight = flight;
        public List<TrackRow> Samples = [];
        public List<StageRow> Stages = [];
        public List<EventRow> Events = [];
        public bool Dirty;
        public bool Saved;
        public bool Replace;
        public PlanRecord? SavedPlan;
        public NetworkRows SavedNetwork = NetworkRows.None;
        public IReadOnlyList<GapRow> SavedGaps = [];
        public IReadOnlyList<ServiceRow> SavedServices = [];
        public IReadOnlyList<AtcSpanRow> SavedAtc = [];
    }

    private readonly List<Pending> _queue = [];
    private readonly List<string> _discards = [];
    private DateTimeOffset _lastSave;
    private DateTimeOffset? _lastSample;

    public IFlightStore Store => store;
    public bool Failed { get; private set; }
    public DateTimeOffset? LastSavedAt { get; private set; }

    private Pending? Current => _queue.Count > 0 ? _queue[^1] : null;

    /// <summary>Takes over a flight. <paramref name="stored"/> says it is already in the file.</summary>
    public void Begin(StoredFlight flight, DateTimeOffset now, bool stored = false)
    {
        _queue.RemoveAll(p => !p.Dirty);
        _queue.Add(new Pending(flight) { Dirty = !stored, Saved = stored, SavedPlan = stored ? flight.Plan : null, SavedGaps = stored ? flight.Gaps : [], SavedServices = stored ? flight.Services : [], SavedAtc = stored ? flight.Atc : [] });
        _lastSave = now - TimeSpan.FromSeconds(1);
        _lastSample = null;
        LastSavedAt = flight.LastSavedAt;
    }

    /// <summary>
    /// The current flight is held anew under the same id: the old rows are deleted and the new ones written in one
    /// transaction. A failed save keeps the old rows and is retried.
    /// </summary>
    public void Renew(StoredFlight flight, DateTimeOffset now)
    {
        var saved = Current?.Saved ?? false;
        Release();
        _queue.Add(new Pending(flight) { Dirty = true, Saved = saved, Replace = true });
        _lastSave = now - TimeSpan.FromSeconds(1);
        _lastSample = null;
        LastSavedAt = flight.LastSavedAt;
    }

    /// <summary>The flight's own columns changed.</summary>
    public void Touch()
    {
        if (Current is { } p) p.Dirty = true;
    }

    /// <summary>The first flight with anything the file does not have yet.</summary>
    public StoredFlight? NotSaved => _queue.Find(p => p.Dirty)?.Flight;

    /// <summary>Samples of the current flight still in memory.</summary>
    public IReadOnlyList<TrackRow> Unsaved => Current?.Samples ?? [];
    /// <summary>Its events still in memory.</summary>
    public IReadOnlyList<EventRow> UnsavedEvents => Current?.Events ?? [];

    /// <returns>The row buffered, or null when the sample was dropped.</returns>
    public TrackRow? AddSample(DateTimeOffset at, bool paused, int segment, Sim.SimSample sample)
    {
        if (Current is not { } p || (_lastSample is { } last && at >= last && at - last < TimeSpan.FromMilliseconds(500))) return null;
        _lastSample = at;
        var row = new TrackRow(p.Flight.NextSampleSeq++, at, paused, segment, sample);
        p.Samples.Add(row);
        p.Dirty = true;
        var over = _queue.Sum(q => q.Samples.Count) - MaxBufferedSamples;
        if (over <= 0) return row;
        var oldest = _queue.First(q => q.Samples.Count > 0);
        oldest.Samples.RemoveRange(0, Math.Min(over, oldest.Samples.Count));
        log?.Invoke("The save buffer is full; the oldest samples were dropped.");
        return row;
    }

    public void AddStage(Stages.StageChange change, DateTimeOffset noticedAt, int segment)
    {
        if (Current is not { } p) return;
        var row = new StageRow(p.Flight.NextStageSeq++, change.Stage, change.At, change.Basis, noticedAt, segment);
        p.Flight.Stages.Add(row);
        p.Stages.Add(row);
        p.Dirty = true;
    }

    public void AddEvent(DateTimeOffset at, EventKind kind, int segment, string? detail = null)
    {
        if (Current is not { } p) return;
        p.Events.Add(new EventRow(p.Flight.NextEventSeq++, at, kind, detail, segment));
        p.Dirty = true;
    }

    public void SaveIfDue(DateTimeOffset now)
    {
        // A clock that went back (a replay started earlier) must not stop the saves.
        if (now < _lastSave || now - _lastSave >= SaveEvery) Flush(now);
    }

    /// <summary>Saves everything buffered. With <paramref name="stamp"/> false the last saved time is kept.</summary>
    public bool Flush(DateTimeOffset now, bool stamp = true)
    {
        foreach (var id in _discards.ToList())
        {
            try { store.Discard(id); }
            catch (StoreException)
            {
                Failed = true;
                _lastSave = now;
                return false;
            }
            _discards.Remove(id);
        }
        while (_queue.FirstOrDefault(q => q.Dirty) is { } p)
        {
            var before = p.Flight.LastSavedAt;
            if (stamp) p.Flight.LastSavedAt = now;
            try
            {
                var plan = p.Flight.Plan;
                var gaps = p.Flight.Gaps;
                var services = p.Flight.Services;
                var atc = p.Flight.Atc;
                var network = new NetworkRows(p.Flight.External, p.Flight.Checks, p.Flight.Asks);
                var changed = !ReferenceEquals(network.External, p.SavedNetwork.External)
                    || !ReferenceEquals(network.Checks, p.SavedNetwork.Checks) || !ReferenceEquals(network.Asks, p.SavedNetwork.Asks);
                store.Save(new FlightBatch(p.Flight, p.Samples, p.Stages, p.Events)
                {
                    Plan = ReferenceEquals(plan, p.SavedPlan) ? null : plan, Network = changed ? network : null, Replace = p.Replace,
                    Gaps = ReferenceEquals(gaps, p.SavedGaps) ? null : gaps, Services = ReferenceEquals(services, p.SavedServices) ? null : services,
                    Atc = ReferenceEquals(atc, p.SavedAtc) ? null : atc,
                });
                (p.SavedPlan, p.SavedNetwork, p.SavedGaps, p.SavedServices, p.SavedAtc) = (plan, network, gaps, services, atc);
            }
            catch (StoreException e)
            {
                p.Flight.LastSavedAt = before;
                if (!Failed) log?.Invoke($"Saving the flight failed: {e.Message}");
                Failed = true;
                _lastSave = now;
                return false;
            }
            p.Samples = [];
            p.Stages = [];
            p.Events = [];
            (p.Dirty, p.Saved, p.Replace) = (false, true, false);
            if (p == Current) LastSavedAt = p.Flight.LastSavedAt;
        }
        Failed = false;
        _lastSave = now;
        return true;
    }

    /// <summary>Drops the current flight, from the buffer and from the file.</summary>
    public void Discard()
    {
        if (Current is not { } p) return;
        _queue.Remove(p);
        if (!p.Saved) return;
        try { store.Discard(p.Flight.Id); }
        catch (StoreException e)
        {
            _discards.Add(p.Flight.Id);
            Failed = true;
            log?.Invoke($"Discarding an unused flight failed: {e.Message}");
        }
    }

    /// <summary>
    /// Drops the current flight for a cancel: the file first, memory only when that worked. A flight that counts as
    /// never saved is deleted too: one held anew with its rows unread has rows in the file under its id.
    /// </summary>
    /// <param name="cancelled">What to remember of it, in the same transaction.</param>
    public bool TryDiscard(CancelledFlight? cancelled = null)
    {
        if (Current is not { } p) return true;
        try
        {
            if (cancelled is null) store.Discard(p.Flight.Id);
            else store.Cancel(p.Flight.Id, cancelled);
        }
        catch (StoreException e)
        {
            log?.Invoke($"Cancelling the flight failed: {e.Message}");
            return false;
        }
        _queue.Remove(p);
        _discards.RemoveAll(id => id == p.Flight.Id);
        return true;
    }

    /// <summary>The store has written the current flight by another route than <see cref="Flush"/>.</summary>
    public void Stored(DateTimeOffset at) => LastSavedAt = at;

    /// <summary>
    /// Forgets the current flight: the store has been told what happens to it, or the caller takes over
    /// the rows returned here, which were not saved yet.
    /// </summary>
    public FlightBatch? Release()
    {
        if (Current is not { } p) return null;
        _queue.Remove(p);
        return new(p.Flight, p.Samples, p.Stages, p.Events);
    }
}
